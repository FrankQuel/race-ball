# Guía para una futura integración de base de datos en RACE BALL

## Encargo y alcance

Planifica una persistencia remota para RACE BALL, proyecto C# de Unity `6000.6.8f1`. Conserva Single Player offline, carreras privadas de dos o tres pilotos y Global Ranking de tres pilotos en cuatro pistas. Base de referencia `main`, commit `d6d3ab6` de [FrankQuel/race-ball](https://github.com/FrankQuel/race-ball/tree/main). Todo desarrollo remoto descrito a continuación es una propuesta. En la tarea actual entrega únicamente análisis y diseño. La creación de servicios, tablas, migraciones, credenciales y cambios a mecánicas o archivos del juego requiere una etapa futura autorizada.

## 1. Persistencia y autoridad actuales

Las rutas siguientes parten de `Assets/_RaceBall/Scripts/`.

| Archivo y puntos de entrada | Comportamiento |
|---|---|
| `UI/TitleScreenFlow.cs` y `Settings/SettingsView.cs` | `Confirm` y `Apply` actualizan perfil y ajustes mediante `RaceSave` |
| `Persistence/RaceSave.cs` | `PlayerData` v1 conserva GUID, nombre, descripción, creación, equipamiento, máscara de pistas completadas, récords, intentos, resultados personales y créditos recibidos. `Preferences` contiene volumen, silencio, resolución, modo de pantalla, calidad, efectos, sincronización, límite de cuadros y teclas |
| `RaceSave.SetProfile`, `EnsureIdentity`, `Equip` e `IsUnlocked` | ID local estable al editar nombre o descripción, validación del perfil y las reglas de desbloqueo |
| `Gameplay/TrackRace.cs` | `StartDriving` genera identificador individual. `Finish` llama `CompleteTrack` tras validar puertas. `OnDestroy` puede llamar `RecordAbandoned` para un intento iniciado y sin llegada. `IndividualRaceResult` registra piloto, intento, índice de pista, milisegundos, modo, fecha UTC y finalización |
| `Persistence/RaceRepositories.cs` | `RaceRepositories.Profile` y `Competition` seleccionan proveedor. `ValidateProvider` admite vacío o `local`. `IPlayerProfileRepository` expone `Load(validate)`, `SaveAsync` y `Flush`. `LocalProfileRepository` encola escrituras, busca respaldo `.bak` y escribe por reemplazo mediante `AtomicJson` con `.tmp` |
| `ICompetitiveRepository` y `Ranking/AuthorityStore.cs` | `Authenticate(token,name,out issued)`, `Find`, `Board` y `Commit(official,includeBots)`. Cuentas, claves de resultados y el historial se guardan juntos. La escritura competitiva actual es síncrona y restaura memoria si falla |
| `Networking/OnlineGame.cs` | `StartDedicated` y `UseSimulator` crean su repositorio. `Approve` (aprobación de conexión de Netcode) autentica y `ServerRequest` valida el uso de skins 5–8 contra la autoridad. `SaveResults` registra la proyección oficial. `SendCredits` publica los contadores con `CreditRpc`, y el cliente usa `RaceSave.ApplyAuthorityProgress` |
| `Networking/RaceAuthority.cs` y `Networking/NetworkTrack.cs` | `Finish`, `Complete` y `Gate` cierran resultados cuando la autoridad comprueba vueltas, tiempos, puertas y condición terminal. El torneo se persiste al cerrar su cuarta ronda |
| `OfficialResult.Capture` en `Persistence/RaceRepositories.cs` | Proyecta identificador, modo, sesión, pista, fecha UTC, validación y pilotos con ID, skin, parciales, total, puesto, puntos y estado |
| `Ranking/RaceStandings.cs` y `AuthorityStore.Board` | `Score` y `Points` determinan posiciones y premios. `Board` recupera hasta 30 entradas de la autoridad |
| `Services/RaceEnvironment.cs` y `Services/SessionProtocol.cs` | Selección de entorno y protocolo 8 (Netcode for GameObjects). `RaceRoom` y `RaceMember` contienen estado temporal. `RankingRow` es la proyección histórica |

| Proceso | Archivos actuales |
|---|---|
| Cliente PRODUCTION | `raceball-profile-v1.json` en `Application.persistentDataPath`. Ruta Windows actual `%USERPROFILE%\AppData\LocalLow\DefaultCompany\Race Ball\` |
| DEVELOPMENT | `raceball-development-v1.json`, `ranking-development.json` y `session-development.key` en ese directorio |
| Dedicado PRODUCTION | `RACE_BALL_SERVER_DATA/raceball-authority.json` con `.bak`. Contiene `accounts`, `results` e `history` |
| Cliente en línea | `raceball-<sufijo>.key`, derivado del endpoint y de la huella del certificado del servidor. Se envía en la carga de aprobación de conexión de Netcode. El proceso de autoridad asigna GUID y un token aleatorio de 32 bytes, cuyo digest SHA-256 conserva en su archivo |

El GUID de perfil y el GUID de autoridad son independientes. Los nombres pueden repetirse y cambiar. La sesión actual usa una credencial de portador ligada a esa autoridad. La recuperación voluntaria y el acceso desde varios dispositivos son ampliaciones. Los perfiles actuales guardan con JSON. EditorPrefs solo interviene en la preferencia del entorno del Editor. Los métodos `RecordVerifiedOnlineParticipation` y `RecordVerifiedRankingResult` existen en `RaceSave`. La ruta de red vigente utiliza el RPC `CreditRpc` y `ApplyAuthorityProgress`. La autoridad consulta sus propios registros, independientemente de los contadores de una copia local editable.

### Alojamiento actual y continuidad de datos

La autoridad se ejecuta en la laptop y guarda sus cuentas, resultados y ranking bajo `%LOCALAPPDATA%/RaceBallServer/data/`. Los accesos LAN y Tailscale (UDP directo a la IP de Tailscale del anfitrión) desembocan en ese mismo dedicado. Ambos consultan la misma clasificación. El servidor queda fuera de servicio cuando la laptop se apaga, entra en suspensión o pierde conexión. Después de reiniciar, el operador vuelve a iniciar el dedicado con el lanzador local. [Operar el servidor](server-host/README.md#encender-todo-en-este-orden)

Para mantener el multijugador disponible con la laptop apagada, traslada el proceso dedicado y su almacenamiento a un anfitrión que siga en línea. Una futura base de datos remota puede centralizar perfiles y resultados. La simulación, las salas y la validación de resultados siguen requiriendo una autoridad ejecutándose. Al cambiar de dirección o huella, verifica la continuidad de identidad. La versión actual indexa la credencial del cliente por ambos valores y puede crear otra identidad si se usa una dirección nueva.

### Reglas que deben conservarse

- `RaceRoom.sessionId` identifica la sala, `RaceRoom.id` la ejecución y `RaceId` añade `/heat` para cada ronda. El guardado identifica el resultado con `online/<id>` o `rank/<id>`. Una revancha conserva la sala cuando corresponde y crea un ID de ejecución distinto.
- Sala privada de dos o tres. Global Ranking requiere tres pilotos al iniciar y orden `0–3`, Neon Skyway, Cyber City, Volcanic Tech Arena y Cosmic Circuit. `-2` indica pendiente en memoria y `-1` indica DNF. Persiste únicamente estados resueltos.
- `RaceStandings.Score` ordena por más rondas válidas, menor suma de tiempos válidos, más victorias de ronda y mejor tiempo en una ronda. Si coinciden los cuatro criterios, se comparte puesto. Los puestos 1, 2 y 3 acreditan 100, 60 y 30 puntos a quienes terminaron las cuatro rondas. DNF cuenta como torneo disputado y cero puntos.
- `AuthorityStore.Board` ordena por puntos descendentes, victorias descendentes, mejor total ascendente con cero al final e ID como orden estable. Distingue dicho orden histórico de los empates de una carrera.
- La propiedad de una skin no altera la física de la carrera. La aplicación del visual reutiliza los prefabs del catálogo Unity.

## 2. Alternativas investigadas y recomendación

Referencias y ofertas consultadas el 6 de diciembre de 2026. Revisa región, versión, pausas, restauración, tarifas y cuotas antes de contratar. El servidor de juego y la API también requieren operación.

| Alternativa | Ajuste, condiciones y costo | Fuentes |
|---|---|---|
| PostgreSQL | Modelo relacional con PK, FK, UNIQUE, transacciones e índices. Npgsql da acceso desde C# en el backend. Puede autoalojarse, con costos de infraestructura y copias, o usarse gestionado | [Restricciones](https://www.postgresql.org/docs/current/ddl-constraints.html) · [Aislamiento](https://www.postgresql.org/docs/current/transaction-iso.html) · [Npgsql](https://www.npgsql.org/doc/basic-usage.html) |
| MySQL con InnoDB | Viable para SQL relacional, transacciones y C# mediante Connector/NET. Evalúa dialecto, bloqueos, orden de nulos y mantenimiento. La edición Community puede autoalojarse | [InnoDB](https://dev.mysql.com/doc/refman/8.4/en/innodb-introduction.html) · [Connector/NET](https://dev.mysql.com/doc/connector-net/en/) |
| MariaDB | Alternativa relacional, con transacciones e índices. Útil si la infraestructura y experiencia ya están disponibles. Valida conector, dialecto, backup y costos propios o del proveedor | [Transacciones](https://mariadb.com/docs/server/reference/sql-statements/transactions) |
| MongoDB Atlas | Documentos cómodos para historial, con driver C#, índices y transacciones multidocumento. Las relaciones y agregados idempotentes requieren más lógica de aplicación. Atlas M0 anuncia 512 MB y recursos compartidos | [Precios](https://www.mongodb.com/pricing) · [Transacciones](https://www.mongodb.com/docs/manual/core/transactions/) |
| SQLite | SQL embebido, transacciones y operación simple para una caché local. La concurrencia de escritura y el acceso compartido entre servidores hacen necesario otro servicio para la autoridad global | [Cuándo usar SQLite](https://www.sqlite.org/whentouse.html) |
| Supabase | PostgreSQL, Auth y API gestionados. Free anuncia 500 MB de base por proyecto, pausa tras una semana de inactividad y copias automáticas fuera de Free. RLS protege por fila, en complemento al backend autorizado | [Precios](https://supabase.com/pricing) · [RLS](https://supabase.com/docs/guides/database/postgres/row-level-security) |
| Firebase con Cloud Firestore | Documentos, transacciones, autenticación gestionada y SDK Unity. Requiere diseñar índices y agregados con duplicación controlada. Cuota gratuita consultada de 1 GiB, 50 000 lecturas y 20 000 escrituras diarias. El costo depende de operaciones, tráfico y copias | [SDK Unity](https://firebase.google.com/docs/unity/setup) · [Cuotas](https://firebase.google.com/docs/firestore/quotas) · [Transacciones](https://firebase.google.com/docs/firestore/manage-data/transactions) |
| Neon | PostgreSQL gestionado. Free anuncia 1 GB por proyecto y 100 CU-h mensuales por proyecto, con escala a cero e interrupción si se supera la cuota aplicable. Evalúa latencia al reactivar y uso conjunto con la API | [Precios](https://neon.com/pricing) |

**Propuesta:** PostgreSQL detrás de una API C# con Npgsql. El resultado, los puntos y la recompensa requieren una confirmación transaccional. Las relaciones entre jugador, pistas, carreras y torneos se benefician de FK e índices. Las consultas históricas requieren orden y paginación reproducibles. Supabase es una opción de piloto si el operador quiere Auth gestionado. Neon o PostgreSQL autogestionado también permiten mantener la API propia. Valida latencia, recuperación y precio con carga representativa antes de seleccionar alojamiento. Mantén la red del juego para la simulación (hoy Netcode for GameObjects sobre UDP con DTLS; antes TCP/TLS propio) y HTTPS para datos.

## 3. Arquitectura y entornos propuestos

```mermaid
flowchart LR
  C["Cliente Unity"] --> L["Perfil y Single Player JSON"]
  C -->|Netcode UDP DTLS| A["Autoridad Unity dedicada"]
  A --> J["Repositorio actual de autoridad JSON"]
  C -.->|HTTPS, perfil y lecturas| B["API autorizada propuesta"]
  A -.->|Resultados oficiales autenticados| B
  B -.-> P["PostgreSQL propuesto"]
```

Conserva `IPlayerProfileRepository` e `ICompetitiveRepository` como puntos de partida, junto con `LocalProfileRepository` y `AuthorityStore`. Los proveedores remotos son una propuesta. Adapta la composición en `RaceRepositories` por proceso y configuración. `Authenticate` usa `out` y el contrato competitivo es síncrono. Introduce una frontera de aplicación con operaciones asíncronas cancelables o separa las lecturas en caché de las operaciones de red. El bucle de física y la UI deben poder operar sin sincronizar llamadas a HTTP/SQL en `Update` o `FixedUpdate`. Al cerrar la carrera captura una proyección inmutable y usa el ID existente para persistencia. Confirma créditos tras guardado duradero. Si se introduce un estado de publicación pendiente, revisa versionado de `SessionProtocol.cs`.

| Entorno | Proveedor | Estado y política |
|---|---|---|
| DEVELOPMENT | `local` | Vigente. Simulación y JSON separados |
| PRODUCTION | `local` | Vigente. Netcode for GameObjects (UDP + DTLS) real, persistencia de la autoridad en JSON y Single Player local |
| DEVELOPMENT | `remote` | Futuro. Credenciales, cuentas y esquema de pruebas aislados. Solo datos de prueba |
| PRODUCTION | `remote` | Futuro. Autoridad real y resultados centralizados, con Single Player disponible localmente |

`RACE_BALL_ENV` y `RACE_BALL_STORAGE` deben seguir siendo independientes. Aplica validación de endpoint, entorno y permisos al iniciar. El cliente Unity nunca recibe una cadena de conexión privilegiada. Mantén volumen, resolución y controles locales por defecto. Sincroniza solo preferencias portables acordadas.

## 4. Modelo relacional conceptual

Convenciones para PostgreSQL. PK implica campo obligatorio e índice. Los campos son obligatorios excepto los marcados `?`. FK hacia la clave indicada por su nombre. Fechas `timestamptz` en UTC, milisegundos `integer` no negativos, contadores `bigint DEFAULT 0` no negativos y ausencia de tiempo `NULL` acompañada de estado. Las reglas de cardinalidad del torneo se verifican dentro de la transacción que lo finaliza.

| Tabla y propósito | Campos, claves y valores iniciales | Restricciones, índices y uso |
|---|---|---|
| `players`, identidad | `player_id uuid` PK, `created_at timestamptz DEFAULT now()`, `state text DEFAULT 'active'` | Busca por PK. Estados limitados. ID permanece después de renombrar |
| `player_identities`, vínculo autenticado | `issuer text` + `subject text` PK, `player_id uuid` FK, `linked_at timestamptz DEFAULT now()` | Índice por jugador. UNIQUE por jugador/emisor si adopta una cuenta por emisor |
| `player_profiles`, perfil y skin | `player_id uuid` PK/FK, `display_name varchar(20)`, `description varchar(120) DEFAULT ''`, `equipped_skin_id smallint DEFAULT 0` FK, `version bigint DEFAULT 1`, `updated_at timestamptz DEFAULT now()` | Índice por nombre normalizado e ID para búsqueda. Verifica propiedad al equipar |
| `player_settings`, ajustes portables | `player_id uuid` PK/FK, `schema_version smallint DEFAULT 1`, `settings jsonb DEFAULT '{}'`, `version bigint DEFAULT 1` | Formato y tipos validados. Lee por PK. Los valores dependientes del dispositivo permanecen locales |
| `skins`, catálogo | `skin_id smallint` PK 0–8, `code text UNIQUE`, `name text`, `rule_version smallint DEFAULT 1` | Siembra desde `RaceCatalog.asset`. El cliente usa el ID para recuperar el visual |
| `player_skins`, propiedad | `player_id uuid` + `skin_id smallint` PK/FK, `unlocked_at timestamptz DEFAULT now()`, `reason text`, `source_id text?` | Upsert único por piloto y skin. Se puede validar el equipamiento con FK compuesta tras asignar skin 0 |
| `tracks`, catálogo | `track_id smallint` PK 0–3, `scene_key text UNIQUE`, `title text`, `ruleset smallint DEFAULT 1` | Rotación estable basada en catálogo. Lee por PK |
| `player_track_progress`, personal | `player_id uuid` + `track_id smallint` PK/FK, `attempts bigint DEFAULT 0`, `finished bigint DEFAULT 0`, `best_ms integer?`, `source_trust text` | Actualiza el mínimo de los tiempos válidos. Índice pista/tiempo si se expone consulta personal por pista |
| `tournaments`, Global Ranking | `tournament_id uuid` PK, `session_id uuid`, `authority_id uuid`, `ruleset smallint`, `started_at timestamptz?`, `finished_at timestamptz?`, `status text DEFAULT 'open'`, `official_key text? UNIQUE` | Índice sesión/fecha y autoridad. La revancha crea una fila nueva |
| `races`, carrera individual, privada o ronda | `race_pk uuid` PK, `race_key text UNIQUE`, `session_id uuid?`, `tournament_id uuid?` FK, `heat smallint?`, `mode text`, `track_id smallint` FK, `started_at timestamptz?`, `finished_at timestamptz?`, `status text DEFAULT 'open'` | `UNIQUE(tournament_id,heat)`. Heat 0–3 en torneo. Obliga sesión para online nuevo. Índices por pista/fecha y torneo/ronda |
| `race_participants` | `race_pk uuid` + `player_id uuid` PK/FK, `slot smallint`, `skin_id smallint` FK, `name_snapshot varchar(20)` | `UNIQUE(race_pk,slot)`, slots 0–2. Índice por jugador para historial |
| `race_results` | `race_pk uuid` + `player_id uuid` PK/FK a participantes, `status text`, `time_ms integer?`, `place smallint?`, `trust text`, `recorded_at timestamptz` | Tiempo válido al terminar, NULL en DNF. Posición opcional en individual e histórico parcial. Índice jugador/fecha. Distingue dato personal del autorizado |
| `tournament_participants` | `tournament_id uuid` + `player_id uuid` PK/FK, `status text`, `total_ms integer?`, `place smallint?`, `points integer DEFAULT 0` | DNF con 0 puntos y NULL como puesto oficial. Permite puestos iguales por empate. Índice jugador/torneo |
| `tournament_track_results`, vista de parciales | Une `races`, `race_results` y participantes para proyectar torneo, ronda, piloto, pista, tiempo y condición | Clave lógica torneo/ronda/piloto. Si se materializa, usa índice único en dicha clave y política explícita de refresco |
| `result_receipts`, idempotencia | `authority_id uuid` + `result_key text` PK, `payload_hash bytea`, `committed_at timestamptz DEFAULT now()`, `schema_version smallint` | Misma clave y hash devuelven el mismo recibo. Hash distinto produce conflicto. Aísla el espacio de claves por entorno |
| `player_statistics`, proyección | `player_id uuid` PK/FK, `tournaments`, `completed`, `wins`, `seconds`, `thirds`, `points`, `online_finished`, `best_total_ms integer?`, `version bigint DEFAULT 1` | Índice `(points DESC,wins DESC,best_total_ms ASC NULLS LAST,player_id ASC)`. Actualiza una vez por recibo |
| `leaderboard_entries`, vista histórica | Proyecta perfil público, puntos, puestos, victorias, disputados, completados y mejor total de jugadores con torneos | Aprovecha el índice anterior para paginar por cursor, buscar pilotos y consultar posición individual |

`RaceSave.PlayerData` alimenta preferencias, hábitos y progreso personal. `OfficialResult.drivers` alimenta participantes, rondas y final. `RankingRow.best == 0` se transforma en ausencia de mejor marca. Para fechas históricas desconocidas conserva NULL. Mantén fuera del almacenamiento permanente posiciones, rotaciones, controles, obstáculos, cuenta regresiva, cupos, votos y archivos de arte. Versiona el catálogo y las reglas al cambiar el esquema.

### Escritura oficial idempotente

1. Autentica a la autoridad. Valida la versión, el ID, el roster, la rotación y la condición terminal. Solo emiten resultados quienes controlan física, puertas y reloj.
2. Calcula el hash de una representación canónica. Adquiere el recibo por restricción única de autoridad y clave. Un duplicado idéntico recibe el recibo previo y un contenido discordante produce conflicto auditado.
3. En una transacción registra el resultado, las rondas, los créditos, estadísticas y desbloqueos. Usa operaciones atómicas o bloqueos por jugador y orden consistente. Si se adopta aislamiento serializable, reintenta fallos de serialización con límite. Confirma el recibo y créditos tras el commit.
4. Una respuesta perdida reutiliza la misma clave. La revancha utiliza la nueva ID de ejecución. Para el torneo guarda los cuatro parciales y las posiciones según `RaceStandings`. Documenta la versión del orden histórico para búsquedas y cursores.

## 5. Identidad, personalización y confianza

Vincula `issuer/subject` autenticado con un GUID remoto. Para asociar historial de autoridad anterior, demuestra posesión de esa cuenta o credencial mediante un procedimiento aprobado. Registra GUID local como alias, no como prueba de autenticación. Gestiona alta, inicio, recuperación y edición por identidad, incluso al cambiar de equipo. Resuelve alias vinculados a otra cuenta mediante una decisión autorizada. Usa versioneado, `ETag` u otro control optimista para conflictos. Un nombre igual no implica identidad igual.

| IDs reales | Regla y evidencia |
|---|---|
| `0 Default` | Disponible desde el inicio |
| `1 Neon Skyway`, `2 Cyber City`, `3 Volcanic Tech Arena`, `4 Cosmic Circuit` | Llegada individual válida por pista. El modo local debe mantenerlas. Una sincronización futura conserva la procedencia personal o aporta un mecanismo especial de validación para equiparlas donde se exija autoridad |
| `5 Online Multiplayer` | `onlineEntries > 0`. El servidor incrementa por completar una carrera privada verificada |
| `6 Global Ranking` | `rankingEntries > 0`, derivado de `RankingRow.completed`. En el código exige torneo completado, aunque el catálogo diga participar |
| `7 Ranking Champion`, `8 Triple Champion` | Primera victoria y tercera victoria. Notifica al cruzar el umbral y conserva la skin equipada hasta que el usuario decida |

Valida la propiedad remota al equipar. Guarda solo IDs y procedencia. Conserva récords personales sincronizados diferenciados de resultados y recompensas competitivas validados por el dedicado.

## 6. API y seguridad propuestas

Todas las rutas siguen siendo conceptuales. Usa HTTPS y autorización por sujeto para perfil e historial y por identidad de servicio separada para resultados. Los tamaños, versiones y cursores deben validarse.

| Operación | Entrada y salida | Permisos, validación y fallos |
|---|---|---|
| `POST /v1/profiles` | Nombre, descripción, alias opcional. Devuelve ID y versión | Cuenta autenticada, idempotencia por sujeto. 400 datos inválidos, 409 vínculo |
| `GET /v1/me/profile` y `PATCH /v1/me/profile` | Devuelve perfil. Update por `If-Match` | Titular, campos y tamaños válidos. 401, 404 o 412 |
| `POST /v1/me/legacy-link` | Alias y prueba de posesión. Devuelve vínculo | Titular y prueba válida. 409 alias asociado a otro individuo |
| `GET /v1/me/progress`, `GET /v1/me/stats`, `GET /v1/skins` | Récords, progreso, estadísticas, catálogo y equipamiento | Titular para datos personales, permiso general de lectura de catálogo. 401 o 404 |
| `PUT /v1/me/equipped-skin` y `PATCH /v1/me/settings` | ID de skin o preferencias permitidas y versión. Devuelve estado persistido | Titular y propiedad o esquema de ajustes válido. 403 skin bloqueada, 412 conflicto |
| `POST /v1/me/individual-results` | Pista, intento, tiempo y condición. Devuelve recibo personal | Titular, formato y unicidad por piloto/intento. 409 contenido discordante. Carece de efecto competitivo |
| `POST /v1/authority/race-results` | Sesión, carrera, pista, pilotos, tiempos, estados y clave idempotente | Cuenta de autoridad. Devuelve recibo. 403 permiso, 409 conflicto, 422 resultado inválido, 503 servicio temporal |
| `POST /v1/authority/tournament-results` | Torneo, tres pilotos, cuatro rondas, fecha terminal y versión de reglas | Cuenta de autoridad. Devuelve recibo y créditos transaccionales. Valida orden, DNF, duplicados y puntuación |
| `GET /v1/me/history` y `GET /v1/leaderboard` | Cursor, límite, búsqueda o rango individual. Devuelve filas y siguiente cursor | Titular para historial, visibilidad definida para la tabla. 400 cursor inválido, 429 límite, 503 datos no disponibles |

Usa consultas parametrizadas, restricciones SQL, roles de mínimo privilegio, cifrado de comunicaciones, plazos, cancelación y rotación de credenciales. Aísla claves privilegiadas del cliente y de Git. Si usas Supabase, añade RLS para lecturas y propiedad y reserva las mutaciones competitivas al backend. Registra auditoría sin tokens, entradas sensibles ni secretos. Versiona eventos. Aplica una política de privacidad a nombres y retención. El servidor valida llegadas y créditos con independencia de las declaraciones del cliente.

## 7. Migración y modo offline

1. Cierra la instancia escritora y toma respaldos verificados del JSON y `.bak` de cada entorno. Protege `.key` y los digests de cuentas. Registra procedencia y asigna IDs de autoridades estables.
2. Diseña ensayo sin escritura con versión del formato, validación de GUID, máscara, índices, tiempos, comparación de conteos, deduplicación y tratamiento explícito de conflictos. Mantén compatibilidad con el perfil v1 y su proveedor local.
3. Importa perfil, preferencias aceptadas, intentos, récords y progreso personal con su origen. Vincula cuentas mediante verificación, no por nombre. Fusiona mejores tiempos personales por mínimo válido cuando corresponda y conserva versiones de perfil.
4. Importa historial oficial únicamente desde backups autorizados de producción. Algunas versiones conservan contadores y claves en `results` con `history` parcial. Conserva un saldo histórico auditado y las claves para impedir nuevas acreditaciones. No inventes rondas ausentes. Reconcílialo con las proyecciones antes del corte. Excluye simulador y bots, incluso si sus resultados dicen `validated`.
5. Prepara corte, ventana de migración, respaldo y rollback. En operación offline, conserva Single Player y permite sincronizar operaciones personales pendientes con IDs estables. Marca cualquier caché de clasificación con fecha y resuelve conflicto o reautenticación al volver.
6. Si el almacenamiento remoto falla al cerrar una carrera competitiva, una cola durable de autoridad puede conservar el evento y reintentar idempotentemente. La UI muestra pendiente o indisponible según lo que el servicio pueda garantizar. Publica créditos solo tras recibo. Mantén `PRODUCTION + local` como configuración autónoma.

## 8. Plan y criterios de aceptación de la futura etapa

Implementa en este orden. Fija el comportamiento actual mediante pruebas. Confirma motor, alojamiento, costos, recuperación y entornos separados. Diseña el esquema y la autenticación. Construye API y adaptadores de contratos. Integra perfil, preferencias, equipamiento y progreso. Incorpora resultados, torneos, recompensas y ranking. Ensaya migración y fallos. Prueba dos y tres equipos con la autoridad real y actualiza README cuando los endpoints y pasos definitivos existan.

Los puntos de extensión reales son `RaceRepositories.cs`, `RaceSave.cs`, `AuthorityStore.cs` y `OnlineGame.cs`. Actualiza `SessionProtocol.cs` si la publicación de créditos requiere contrato nuevo. Ajusta `SettingsView.cs` y `OnlineMenuView.cs` solo para estados de datos nuevos. Preserva la física de `MarbleController.cs`, puertas de `TrackGate.cs`, simulación de `NetworkTrack.cs` y reglas de `RaceAuthority.cs` y `RaceStandings.cs`. Usa las suites `PhaseFiveVerification.CheckAuthority` y `PhaseThreeVerification.Run` bajo `Assets/_RaceBall/Editor/`.

| Prueba | Criterio |
|---|---|
| Identidad | Creación, recuperación y otro equipo devuelven el mismo ID remoto. Renombrar o editar descripción preserva identidad. Un alias ambiguo genera resolución explícita |
| Perfil y progreso | Ajustes elegidos, mejor tiempo, skin y desbloqueos reaparecen. Las skins bloqueadas se rechazan. Cambios concurrentes se detectan |
| Carrera y torneo | Dos y tres clientes reales concuerdan. Cuatro pistas en orden, tiempos válidos y DNF, desempates, podio y puntos 100/60/30 correctos. Revancha con nuevo ID |
| Idempotencia | Reintentos concurrentes del mismo resultado incrementan una vez. Payload divergente genera conflicto. Fallo de transacción revierte puntos y recompensas juntos |
| Clasificación | Orden equivalente a `AuthorityStore.Board`, paginación reproducible por cursor, búsqueda y posición individual. Recomprueba empates y ausencia de mejor tiempo |
| Seguridad | Un cliente ordinario carece de permiso para editar victorias o enviar resultados oficiales. Credenciales de prueba quedan fuera de producción. Prueba expiración y revocación |
| Migración y fallos | Repetir migración conserva IDs y totales. Un corte remoto mantiene Single Player. Reintentos de autoridad recuperan el recibo sin duplicar historial |
| Regresión local y remota | Prueba con y sin base de datos, ambos entornos, reinicio del host y partida real entre equipos. Sigue funcionando `local` con el JSON v1 |
