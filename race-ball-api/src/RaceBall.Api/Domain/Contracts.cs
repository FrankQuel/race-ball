namespace RaceBall.Api.Domain;

// JSON contracts. Property names serialize in camelCase and match the Unity
// [Serializable] fields of OfficialResult, RaceSave.IndividualRaceResult and RankingRow.

public sealed class OfficialResultDto
{
    public string Id { get; set; } = "";
    public string SessionId { get; set; } = "";
    public int Track { get; set; }
    public bool Ranked { get; set; }
    public bool Validated { get; set; }
    public string RecordedUtc { get; set; } = "";
    public OfficialDriverDto[] Drivers { get; set; } = [];
}

public sealed class OfficialDriverDto
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Skin { get; set; }
    public int Place { get; set; }
    public int TotalMilliseconds { get; set; }
    public int Points { get; set; }
    public int[] Splits { get; set; } = [];
    public bool Completed { get; set; }
    public bool Bot { get; set; }
}

/// <summary>Progress the authority publishes to a driver, the same values as the "credit" message.</summary>
public sealed record CreditDto(string Id, long Online, long Ranked, long Wins);

public sealed record ResultReceipt(string ResultKey, bool Replayed, DateTimeOffset CommittedAt, CreditDto[] Credits);

public sealed class AuthorityPlayerRequest
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
}

public sealed record AuthorityPlayerResponse(string Id, Guid PlayerId);

public sealed class CreateProfileRequest
{
    public string Token { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Description { get; set; } = "";
    public string LocalAlias { get; set; } = "";
}

public sealed record ProfileResponse(Guid PlayerId, string DisplayName, string Description, int EquippedSkinId,
    long Version, int[] OwnedSkins);

public sealed class ProfilePatch
{
    public string? DisplayName { get; set; }
    public string? Description { get; set; }
}

public sealed class EquipRequest
{
    public int SkinId { get; set; }
    public long Version { get; set; }
}

public sealed class LegacyLinkRequest
{
    public string LocalAlias { get; set; } = "";
}

public sealed class SettingsPatch
{
    public System.Text.Json.JsonElement Settings { get; set; }
    public long Version { get; set; }
}

public sealed record SettingsResponse(int SchemaVersion, System.Text.Json.JsonElement Settings, long Version);

public sealed class IndividualResultRequest
{
    public string RaceId { get; set; } = "";
    public int Track { get; set; }
    public int Milliseconds { get; set; }
    public bool Completed { get; set; }
    public string RecordedUtc { get; set; } = "";
}

public sealed record IndividualReceipt(string RaceId, bool Replayed, long Attempts, long Finished, int? BestMs);

public sealed record TrackProgressDto(int Track, string Title, long Attempts, long Finished, int? BestMs);

public sealed record ProgressResponse(TrackProgressDto[] Tracks, int[] OwnedSkins, int EquippedSkinId);

public sealed record StatsResponse(long Tournaments, long Completed, long Wins, long Seconds, long Thirds, long Points,
    long OnlineFinished, int? BestTotalMs);

public sealed record SkinDto(int SkinId, string Code, string Name, int RuleVersion);

public sealed record HistoryEntry(Guid RacePk, string Mode, int Track, int? Heat, string Status, int? TimeMs, int? Place,
    string Trust, DateTime RecordedAt);

public sealed record Page<T>(T[] Items, string? NextCursor);

/// <summary>Leaderboard row with the RankingRow field names. Id is the caller's own authority account id when the
/// player belongs to the calling authority, otherwise the remote player id.</summary>
public sealed record LeaderboardRow(string Id, Guid PlayerId, string Name, long Tournaments, long Completed, long Wins,
    long Seconds, long Thirds, int Best, long Points, long Online, long Position);
