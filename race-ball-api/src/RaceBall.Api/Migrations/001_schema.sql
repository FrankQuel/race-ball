-- RACE BALL remote persistence, schema version 1.
-- Follows DATABASE_INTEGRATION_GUIDE.md section 4. Times are UTC timestamptz,
-- milliseconds are non-negative integers and a missing time is NULL plus a status.

CREATE TABLE authorities (
    authority_id uuid PRIMARY KEY,
    name         text        NOT NULL CHECK (length(name) BETWEEN 1 AND 60),
    token_hash   bytea       NOT NULL UNIQUE,
    created_at   timestamptz NOT NULL DEFAULT now(),
    revoked_at   timestamptz
);

CREATE TABLE players (
    player_id  uuid PRIMARY KEY,
    created_at timestamptz NOT NULL DEFAULT now(),
    state      text        NOT NULL DEFAULT 'active' CHECK (state IN ('active', 'disabled'))
);

-- Authenticated link between an issuer/subject and a remote player.
-- issuer 'raceball-device'           : subject = SHA-256 of the device bearer token.
-- issuer 'authority:<authority_id>'  : subject = account id issued by that dedicated authority.
CREATE TABLE player_identities (
    issuer    text        NOT NULL CHECK (length(issuer) BETWEEN 1 AND 80),
    subject   text        NOT NULL CHECK (length(subject) BETWEEN 1 AND 128),
    player_id uuid        NOT NULL REFERENCES players ON DELETE CASCADE,
    linked_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (issuer, subject),
    UNIQUE (player_id, issuer)
);
CREATE INDEX player_identities_player ON player_identities (player_id);

-- Local GUIDs recorded as aliases. An alias is never proof of authentication.
CREATE TABLE player_aliases (
    alias_kind text        NOT NULL CHECK (alias_kind IN ('local-profile')),
    alias      text        NOT NULL CHECK (alias ~ '^[0-9a-f]{32}$'),
    player_id  uuid        NOT NULL REFERENCES players ON DELETE CASCADE,
    linked_at  timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (alias_kind, alias)
);
CREATE INDEX player_aliases_player ON player_aliases (player_id);

CREATE TABLE skins (
    skin_id      smallint PRIMARY KEY CHECK (skin_id BETWEEN 0 AND 8),
    code         text     NOT NULL UNIQUE,
    name         text     NOT NULL,
    rule_version smallint NOT NULL DEFAULT 1
);

CREATE TABLE tracks (
    track_id  smallint PRIMARY KEY CHECK (track_id BETWEEN 0 AND 3),
    scene_key text     NOT NULL UNIQUE,
    title     text     NOT NULL,
    ruleset   smallint NOT NULL DEFAULT 1
);

CREATE TABLE player_skins (
    player_id   uuid        NOT NULL REFERENCES players ON DELETE CASCADE,
    skin_id     smallint    NOT NULL REFERENCES skins,
    unlocked_at timestamptz NOT NULL DEFAULT now(),
    reason      text        NOT NULL CHECK (reason IN ('default', 'personal', 'authority')),
    source_id   text,
    PRIMARY KEY (player_id, skin_id)
);

CREATE TABLE player_profiles (
    player_id        uuid         PRIMARY KEY REFERENCES players ON DELETE CASCADE,
    display_name     varchar(20)  NOT NULL CHECK (length(btrim(display_name)) BETWEEN 1 AND 20),
    description      varchar(120) NOT NULL DEFAULT '',
    equipped_skin_id smallint     NOT NULL DEFAULT 0 REFERENCES skins,
    version          bigint       NOT NULL DEFAULT 1 CHECK (version > 0),
    updated_at       timestamptz  NOT NULL DEFAULT now(),
    -- The equipped skin must be owned. Deferred so a profile and its skin 0 can be created together.
    CONSTRAINT player_profiles_owned_skin FOREIGN KEY (player_id, equipped_skin_id)
        REFERENCES player_skins (player_id, skin_id) DEFERRABLE INITIALLY DEFERRED
);
CREATE INDEX player_profiles_name ON player_profiles (lower(display_name), player_id);

CREATE TABLE player_settings (
    player_id      uuid     PRIMARY KEY REFERENCES players ON DELETE CASCADE,
    schema_version smallint NOT NULL DEFAULT 1,
    settings       jsonb    NOT NULL DEFAULT '{}' CHECK (jsonb_typeof(settings) = 'object'),
    version        bigint   NOT NULL DEFAULT 1 CHECK (version > 0)
);

CREATE TABLE player_track_progress (
    player_id    uuid     NOT NULL REFERENCES players ON DELETE CASCADE,
    track_id     smallint NOT NULL REFERENCES tracks,
    attempts     bigint   NOT NULL DEFAULT 0 CHECK (attempts >= 0),
    finished     bigint   NOT NULL DEFAULT 0 CHECK (finished >= 0 AND finished <= attempts),
    best_ms      integer  CHECK (best_ms > 0),
    source_trust text     NOT NULL DEFAULT 'personal' CHECK (source_trust IN ('personal', 'authority')),
    PRIMARY KEY (player_id, track_id)
);
CREATE INDEX player_track_progress_best ON player_track_progress (track_id, best_ms) WHERE best_ms IS NOT NULL;

CREATE TABLE tournaments (
    tournament_id uuid        PRIMARY KEY,
    session_id    uuid        NOT NULL,
    authority_id  uuid        NOT NULL REFERENCES authorities,
    ruleset       smallint    NOT NULL DEFAULT 1,
    started_at    timestamptz,
    finished_at   timestamptz,
    status        text        NOT NULL DEFAULT 'open' CHECK (status IN ('open', 'finished')),
    official_key  text        UNIQUE
);
CREATE INDEX tournaments_session ON tournaments (session_id, finished_at);
CREATE INDEX tournaments_authority ON tournaments (authority_id);

CREATE TABLE races (
    race_pk       uuid        PRIMARY KEY,
    race_key      text        NOT NULL UNIQUE,
    session_id    uuid,
    tournament_id uuid        REFERENCES tournaments,
    heat          smallint    CHECK (heat BETWEEN 0 AND 3),
    mode          text        NOT NULL CHECK (mode IN ('single', 'online', 'ranked')),
    track_id      smallint    NOT NULL REFERENCES tracks,
    started_at    timestamptz,
    finished_at   timestamptz,
    status        text        NOT NULL DEFAULT 'open' CHECK (status IN ('open', 'finished')),
    UNIQUE (tournament_id, heat),
    CHECK (mode = 'single' OR session_id IS NOT NULL),
    CHECK ((mode = 'ranked') = (tournament_id IS NOT NULL AND heat IS NOT NULL))
);
CREATE INDEX races_track_date ON races (track_id, finished_at);

CREATE TABLE race_participants (
    race_pk       uuid        NOT NULL REFERENCES races ON DELETE CASCADE,
    player_id     uuid        NOT NULL REFERENCES players,
    slot          smallint    NOT NULL CHECK (slot BETWEEN 0 AND 2),
    skin_id       smallint    NOT NULL REFERENCES skins,
    name_snapshot varchar(20) NOT NULL,
    PRIMARY KEY (race_pk, player_id),
    UNIQUE (race_pk, slot)
);
CREATE INDEX race_participants_player ON race_participants (player_id);

CREATE TABLE race_results (
    race_pk     uuid        NOT NULL,
    player_id   uuid        NOT NULL,
    status      text        NOT NULL CHECK (status IN ('finished', 'dnf')),
    time_ms     integer     CHECK (time_ms > 0),
    place       smallint    CHECK (place BETWEEN 1 AND 3),
    trust       text        NOT NULL CHECK (trust IN ('personal', 'authority')),
    recorded_at timestamptz NOT NULL,
    PRIMARY KEY (race_pk, player_id),
    FOREIGN KEY (race_pk, player_id) REFERENCES race_participants ON DELETE CASCADE,
    CHECK ((status = 'finished') = (time_ms IS NOT NULL))
);
CREATE INDEX race_results_player_date ON race_results (player_id, recorded_at DESC, race_pk);

CREATE TABLE tournament_participants (
    tournament_id uuid     NOT NULL REFERENCES tournaments ON DELETE CASCADE,
    player_id     uuid     NOT NULL REFERENCES players,
    status        text     NOT NULL CHECK (status IN ('completed', 'dnf')),
    total_ms      integer  CHECK (total_ms > 0),
    place         smallint CHECK (place BETWEEN 1 AND 3),
    points        integer  NOT NULL DEFAULT 0 CHECK (points IN (0, 30, 60, 100)),
    PRIMARY KEY (tournament_id, player_id),
    CHECK (status = 'completed' OR (place IS NULL AND points = 0 AND total_ms IS NULL))
);
CREATE INDEX tournament_participants_player ON tournament_participants (player_id, tournament_id);

-- Idempotency: one receipt per authority and result key. Same hash returns the stored receipt.
CREATE TABLE result_receipts (
    authority_id   uuid        NOT NULL REFERENCES authorities,
    result_key     text        NOT NULL CHECK (length(result_key) BETWEEN 1 AND 120),
    payload_hash   bytea       NOT NULL,
    committed_at   timestamptz NOT NULL DEFAULT now(),
    schema_version smallint    NOT NULL DEFAULT 1,
    response       jsonb       NOT NULL,
    PRIMARY KEY (authority_id, result_key)
);

-- Conflicting replays are audited without storing tokens or payload contents.
CREATE TABLE result_conflicts (
    conflict_id   bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    authority_id  uuid        NOT NULL,
    result_key    text        NOT NULL,
    stored_hash   bytea       NOT NULL,
    received_hash bytea       NOT NULL,
    detected_at   timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE player_statistics (
    player_id       uuid    PRIMARY KEY REFERENCES players ON DELETE CASCADE,
    tournaments     bigint  NOT NULL DEFAULT 0 CHECK (tournaments >= 0),
    completed       bigint  NOT NULL DEFAULT 0 CHECK (completed >= 0),
    wins            bigint  NOT NULL DEFAULT 0 CHECK (wins >= 0),
    seconds         bigint  NOT NULL DEFAULT 0 CHECK (seconds >= 0),
    thirds          bigint  NOT NULL DEFAULT 0 CHECK (thirds >= 0),
    points          bigint  NOT NULL DEFAULT 0 CHECK (points >= 0),
    online_finished bigint  NOT NULL DEFAULT 0 CHECK (online_finished >= 0),
    best_total_ms   integer CHECK (best_total_ms > 0),
    version         bigint  NOT NULL DEFAULT 1
);
-- Same order as AuthorityStore.Board: points, wins, best total (missing last, as int.MaxValue), id.
CREATE INDEX player_statistics_board
    ON player_statistics (points DESC, wins DESC, (COALESCE(best_total_ms, 2147483647)) ASC, player_id ASC)
    WHERE tournaments > 0;

CREATE VIEW tournament_track_results AS
SELECT r.tournament_id, r.heat, rr.player_id, r.track_id, rr.time_ms, rr.status
FROM races r
JOIN race_results rr ON rr.race_pk = r.race_pk
WHERE r.mode = 'ranked';

CREATE VIEW leaderboard_entries AS
SELECT s.player_id, p.display_name, s.points, s.wins, s.seconds, s.thirds,
       s.tournaments, s.completed, s.best_total_ms, s.online_finished
FROM player_statistics s
JOIN player_profiles p ON p.player_id = s.player_id
JOIN players pl ON pl.player_id = s.player_id AND pl.state = 'active'
WHERE s.tournaments > 0;

INSERT INTO skins (skin_id, code, name) VALUES
    (0, 'default', 'Default'),
    (1, 'neon-skyway', 'Neon Skyway'),
    (2, 'cyber-city', 'Cyber City'),
    (3, 'volcanic-tech-arena', 'Volcanic Tech Arena'),
    (4, 'cosmic-circuit', 'Cosmic Circuit'),
    (5, 'online-multiplayer', 'Online Multiplayer'),
    (6, 'global-ranking', 'Global Ranking'),
    (7, 'ranking-champion', 'Ranking Champion'),
    (8, 'triple-champion', 'Triple Champion');

INSERT INTO tracks (track_id, scene_key, title) VALUES
    (0, 'Track01', 'Neon Skyway'),
    (1, 'Track02', 'Cyber City'),
    (2, 'Track03', 'Volcanic Tech Arena'),
    (3, 'Track04', 'Cosmic Circuit');
