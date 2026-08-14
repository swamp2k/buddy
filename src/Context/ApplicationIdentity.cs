using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DesktopBuddy.Context;

public enum ApplicationMatchKind { None, Aumid, ProcessFileName, ProductName, Description, WindowClass, CompanyAndProduct }
public enum ApplicationCategory { Unknown, Desktop, System, Buddy, Browser, FocusedWork, Media, Game, Communication, Creative, Launcher }

public sealed record ForegroundApplicationSnapshot(
    DateTimeOffset Timestamp,
    nint WindowHandle = 0,
    int? ProcessId = null,
    int? SessionId = null,
    string? ProcessFileName = null,
    string? ApplicationUserModelId = null,
    string? ProductName = null,
    string? Description = null,
    string? WindowClass = null,
    string? CompanyName = null,
    bool IsFullscreen = false,
    bool IsBuddyProcess = false,
    bool IsDesktopShell = false,
    bool IsSystemSurface = false,
    string? ResolutionStatus = null,
    string? ResolutionError = null,
    string? ExecutablePath = null)
{
    public static ForegroundApplicationSnapshot Empty(DateTimeOffset? now = null) => new(now ?? DateTimeOffset.UtcNow);
    public ForegroundApplicationSnapshot Normalize() => this with
    {
        ProcessFileName = NormalizeExe(ProcessFileName),
        ApplicationUserModelId = Clean(ApplicationUserModelId), ProductName = Clean(ProductName),
        Description = Clean(Description), WindowClass = Clean(WindowClass), CompanyName = Clean(CompanyName)
    };
    public static string? NormalizeExe(string? value)
    {
        var clean = Clean(value); return clean is null ? null : (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? clean[..^4] : clean);
    }
    internal static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record ApplicationMatcher(
    string? ApplicationUserModelId = null, string? ProcessFileName = null, string? ProductName = null,
    string? Description = null, string? WindowClass = null, string? CompanyName = null)
{
    [JsonPropertyName("app_user_model_id")] public string? AppUserModelId => ApplicationUserModelId;
    [JsonPropertyName("process_name")] public string? ProcessName => ProcessFileName;
    [JsonPropertyName("product_name")] public string? ProductNameAlias => ProductName;
    [JsonPropertyName("file_description")] public string? FileDescription => Description;
    public ApplicationMatcher Normalize() => this with { ApplicationUserModelId = ForegroundApplicationSnapshot.Clean(ApplicationUserModelId), ProcessFileName = ForegroundApplicationSnapshot.NormalizeExe(ProcessFileName), ProductName = ForegroundApplicationSnapshot.Clean(ProductName), Description = ForegroundApplicationSnapshot.Clean(Description), WindowClass = ForegroundApplicationSnapshot.Clean(WindowClass), CompanyName = ForegroundApplicationSnapshot.Clean(CompanyName) };
}

public sealed record ApplicationProfile(
    string Id,
    string? DisplayName = null,
    ApplicationMatcher? Matcher = null,
    bool Generic = false,
    bool RequestAcknowledgement = false,
    string? AcknowledgementText = null,
    ApplicationCategory Category = ApplicationCategory.Unknown,
    IReadOnlyList<string>? Tags = null,
    string? ContextHint = null,
    float ContextWeight = 1f,
    string? ForegroundEnterEvent = null,
    string? ForegroundExitEvent = null,
    bool AcknowledgementEnabled = false,
    double AcknowledgementCooldownSeconds = 300,
    string? AcknowledgementBehaviour = null,
    IReadOnlyList<ApplicationMatcher>? Matchers = null)
{
    public ApplicationProfile Normalize() => this with { Id = Id.Trim(), DisplayName = ForegroundApplicationSnapshot.Clean(DisplayName), Matcher = Matcher?.Normalize(), Matchers = Matchers?.Select(x => x.Normalize()).ToArray(), Tags = Tags?.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), AcknowledgementEnabled = AcknowledgementEnabled || RequestAcknowledgement };
}

public sealed record ResolvedApplicationIdentity(
    string Id, string DisplayName, ApplicationMatchKind MatchKind, int MatchRank,
    ApplicationProfile? Profile, ForegroundApplicationSnapshot Snapshot, bool IsGeneric,
    ApplicationCategory Category = ApplicationCategory.Unknown, IReadOnlyList<string>? Tags = null,
    double Confidence = 0, string? DiagnosticReason = null)
{
    public string ProfileId => Id;
    public static ResolvedApplicationIdentity Unknown(ForegroundApplicationSnapshot snapshot) => new("unknown", "Unknown application", ApplicationMatchKind.None, 0, null, snapshot, true, ApplicationCategory.Unknown, Array.Empty<string>(), 0, "no matching profile");
}

public sealed record IdentitySemanticEvent(string IdentityId, string DisplayName, bool IsNewIdentity, bool AcknowledgementRequested, DateTimeOffset Timestamp, string? EnterEvent = null, string? ExitEvent = null, ApplicationCategory Category = ApplicationCategory.Unknown, IReadOnlyList<string>? Tags = null);

public sealed class ApplicationProfileRepository
{
    public IReadOnlyList<ApplicationProfile> Profiles { get; }
    public IReadOnlyList<string> Errors { get; }
    public int SchemaVersion { get; }
    public TimeSpan ForegroundHold { get; }
    public ApplicationProfileRepository(IEnumerable<ApplicationProfile> profiles, IEnumerable<string>? errors = null, int schemaVersion = 1, TimeSpan? foregroundHold = null) { Profiles = new ReadOnlyCollection<ApplicationProfile>(profiles.Select(x => x.Normalize()).Where(x => x.Id.Length > 0).GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase).Select(x => x.Last()).OrderBy(x => x.Id, StringComparer.OrdinalIgnoreCase).ToList()); Errors = errors?.ToArray() ?? Array.Empty<string>(); SchemaVersion = schemaVersion; ForegroundHold = foregroundHold ?? TimeSpan.FromSeconds(2); }

    public static ApplicationProfileRepository Load(Func<string, string?> reader, string builtInPath = "res://config/application-profiles.json", string userPath = "user://application-profiles.user.json")
    {
        var errors = new List<string>(); var builtIn = Parse(reader(builtInPath), errors, out var schema, out var hold); var user = Parse(reader(userPath), errors, out _, out _);
        var merged = builtIn.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var profile in user) merged[profile.Id] = profile;
        return new(merged.Values, errors, schema, hold);
    }
    public static ApplicationProfileRepository LoadFromGodot() => Load(path => { try { using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read); return f?.GetAsText(); } catch { return null; } });
    private static IReadOnlyList<ApplicationProfile> Parse(string? json, List<string> errors, out int schema, out TimeSpan hold)
    {
        schema = 1; hold = TimeSpan.FromSeconds(2); if (string.IsNullOrWhiteSpace(json)) return Array.Empty<ApplicationProfile>();
        try
        {
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            using var document = JsonDocument.Parse(json);
            var element = document.RootElement;
            if (element.ValueKind == JsonValueKind.Object) { if (element.TryGetProperty("schema_version", out var sv) && sv.TryGetInt32(out var n)) schema = n; if (element.TryGetProperty("foreground_hold_seconds", out var hs) && hs.TryGetDouble(out var sec)) hold = TimeSpan.FromSeconds(Math.Max(0, sec)); }
            if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty("profiles", out var profiles)) element = profiles;
            if (element.ValueKind == JsonValueKind.Array)
            {
                var raw = element.GetRawText().Replace("\"process_name\"", "\"processFileName\"").Replace("\"app_user_model_id\"", "\"applicationUserModelId\"").Replace("\"product_name\"", "\"productName\"").Replace("\"file_description\"", "\"description\"").Replace("\"window_class\"", "\"windowClass\"").Replace("\"company_name\"", "\"companyName\"").Replace("\"display_name\"", "\"displayName\"").Replace("\"context_hint\"", "\"contextHint\"").Replace("\"context_weight\"", "\"contextWeight\"").Replace("\"foreground_enter_event\"", "\"foregroundEnterEvent\"").Replace("\"foreground_exit_event\"", "\"foregroundExitEvent\"").Replace("\"acknowledgement_enabled\"", "\"acknowledgementEnabled\"").Replace("\"acknowledgement_cooldown_seconds\"", "\"acknowledgementCooldownSeconds\"").Replace("\"acknowledgement_behaviour\"", "\"acknowledgementBehaviour\"");
                options.Converters.Add(new JsonStringEnumConverter());
                using var profilesDocument = JsonDocument.Parse(raw);
                var valid = new List<ApplicationProfile>();
                foreach (var item in profilesDocument.RootElement.EnumerateArray())
                {
                    try
                    {
                        var profile = JsonSerializer.Deserialize<ApplicationProfile>(item.GetRawText(), options);
                        if (profile is null || string.IsNullOrWhiteSpace(profile.Id)) errors.Add("profile has no id"); else valid.Add(profile);
                    }
                    catch (JsonException ex) { errors.Add(ex.Message); }
                }
                return valid;
            }
            return
                new List<ApplicationProfile>();
        }
        catch (JsonException ex) { errors.Add(ex.Message); return Array.Empty<ApplicationProfile>(); }
    }
}

public static class ApplicationIdentityResolver
{
    public static ResolvedApplicationIdentity Resolve(ForegroundApplicationSnapshot input, IEnumerable<ApplicationProfile> profiles)
    {
        var snapshot = input.Normalize(); ApplicationProfile? best = null; ApplicationProfile? generic = null; ApplicationMatchKind bestKind = ApplicationMatchKind.None; int bestRank = 0;
        foreach (var candidate in profiles.Select(x => x.Normalize()).OrderBy(x => x.Id, StringComparer.OrdinalIgnoreCase))
        {
            if (candidate.Generic && generic is null) generic = candidate;
            var matchers = candidate.Matchers ?? Array.Empty<ApplicationMatcher>();
            if (candidate.Matcher is not null) matchers = matchers.Append(candidate.Matcher).ToArray();
            foreach (var matcher in matchers)
            {
                var (kind, rank) = Match(snapshot, matcher);
                if (rank > bestRank || rank == bestRank && best is not null && string.CompareOrdinal(candidate.Id, best.Id) < 0) { best = candidate; bestKind = kind; bestRank = rank; }
            }
        }
        best ??= generic;
        return best is null ? ResolvedApplicationIdentity.Unknown(snapshot) : new(best.Id, best.DisplayName ?? best.Id, bestKind, bestRank, best, snapshot, best.Generic, best.Category, best.Tags ?? Array.Empty<string>(), Math.Min(1, (bestRank / 100) / 6d), $"{bestKind}:{bestRank / 100}");
    }
    public static (ApplicationMatchKind Kind, int Rank) Match(ForegroundApplicationSnapshot snapshot, ApplicationMatcher matcher)
    {
        var m = matcher.Normalize();
        var fields = new[] { (m.ApplicationUserModelId, snapshot.ApplicationUserModelId, ApplicationMatchKind.Aumid, 6), (m.ProcessFileName, snapshot.ProcessFileName, ApplicationMatchKind.ProcessFileName, 5), (m.ProductName, snapshot.ProductName, ApplicationMatchKind.ProductName, 4), (m.Description, snapshot.Description, ApplicationMatchKind.Description, 3), (m.WindowClass, snapshot.WindowClass, ApplicationMatchKind.WindowClass, 2), (m.CompanyName, snapshot.CompanyName, ApplicationMatchKind.CompanyAndProduct, 1) };
        var configured = fields.Where(x => x.Item1 is not null).ToArray();
        if (configured.Length > 0 && configured.All(x => Eq(x.Item1, x.Item2))) { var hit = configured.OrderByDescending(x => x.Item4).First(); return (hit.Item3, hit.Item4 * 100 + configured.Length); }
        return (ApplicationMatchKind.None, 0);
    }
    private static bool Eq(string? a, string? b) => a is not null && b is not null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

public sealed class BoundedMetadataCache<TValue>
{
    private readonly int _capacity; private readonly Dictionary<string, TValue> _values = new(StringComparer.OrdinalIgnoreCase); private readonly Queue<string> _order = new(); private readonly object _gate = new();
    public BoundedMetadataCache(int capacity = 128) => _capacity = Math.Max(1, capacity);
    public bool TryGet(string? key, out TValue value) { var k = SafeKey(key); lock (_gate) { if (k is not null && _values.TryGetValue(k, out value!)) return true; value = default!; return false; } }
    public void Set(string? key, TValue value) { var k = SafeKey(key); if (k is null) return; lock (_gate) { if (!_values.ContainsKey(k)) _order.Enqueue(k); _values[k] = value; while (_values.Count > _capacity && _order.TryDequeue(out var old)) _values.Remove(old); } }
    public int Count { get { lock (_gate) return _values.Count; } }
    private static string? SafeKey(string? key) => string.IsNullOrWhiteSpace(key) ? null : key.Trim();
}

public sealed class ForegroundIdentityController
{
    private readonly IReadOnlyList<ApplicationProfile> _profiles; private readonly TimeSpan _ackCooldown; private readonly TimeSpan _hold; private readonly HashSet<string> _acknowledged = new(StringComparer.OrdinalIgnoreCase); private readonly Dictionary<string, DateTimeOffset> _lastAcknowledgement = new(StringComparer.OrdinalIgnoreCase); private string? _candidate; private DateTimeOffset _candidateSince;
    public ResolvedApplicationIdentity Current { get; private set; } = ResolvedApplicationIdentity.Unknown(ForegroundApplicationSnapshot.Empty());
    public string? CandidateProfileId => _candidate;
    public DateTimeOffset? CandidateSince => _candidate is null ? null : _candidateSince;
    public DateTimeOffset StableSince { get; private set; } = DateTimeOffset.MinValue;
    public TimeSpan RequiredHold => _hold;
    public event Action<IdentitySemanticEvent>? SemanticEvent;
    public ForegroundIdentityController(IEnumerable<ApplicationProfile> profiles, TimeSpan? acknowledgementCooldown = null, TimeSpan? stableHold = null) { _profiles = profiles.ToList(); _ackCooldown = acknowledgementCooldown ?? TimeSpan.FromMinutes(5); _hold = stableHold ?? TimeSpan.Zero; }
    public IdentitySemanticEvent Update(ForegroundApplicationSnapshot snapshot)
    {
        var priorProfile = Current.Profile; var resolved = ApplicationIdentityResolver.Resolve(snapshot, _profiles); if (_hold > TimeSpan.Zero && !string.Equals(Current.Id, resolved.Id, StringComparison.OrdinalIgnoreCase)) { if (!string.Equals(_candidate, resolved.Id, StringComparison.OrdinalIgnoreCase)) { _candidate = resolved.Id; _candidateSince = snapshot.Timestamp; } if (snapshot.Timestamp - _candidateSince < _hold) resolved = Current; else _candidate = null; } else { _candidate = null; } var changed = !string.Equals(Current.Id, resolved.Id, StringComparison.OrdinalIgnoreCase); if (changed) { Current = resolved; StableSince = snapshot.Timestamp; _acknowledged.Clear(); } else if (_candidate is null) Current = resolved;
        var now = snapshot.Timestamp; var cooldown = TimeSpan.FromSeconds(Current.Profile?.AcknowledgementCooldownSeconds ?? _ackCooldown.TotalSeconds); var acknowledgedAt = _lastAcknowledgement.GetValueOrDefault(Current.Id, DateTimeOffset.MinValue); var requested = changed && Current.Profile?.AcknowledgementEnabled == true && !_acknowledged.Contains(Current.Id) && now - acknowledgedAt >= cooldown;
        var suppress = Current.Category is ApplicationCategory.Buddy or ApplicationCategory.System || Current.Tags?.Contains("ignore-context", StringComparer.OrdinalIgnoreCase) == true || priorProfile?.Category is ApplicationCategory.Buddy or ApplicationCategory.System || priorProfile?.Tags?.Contains("ignore-context", StringComparer.OrdinalIgnoreCase) == true;
        var enter = Current.Profile?.ForegroundEnterEvent ?? (Current.Category == ApplicationCategory.Game ? Current.Tags?.Contains("roblox", StringComparer.OrdinalIgnoreCase) == true ? "roblox_entered" : "known_game_entered" : null);
        var exit = priorProfile?.ForegroundExitEvent ?? (priorProfile?.Category == ApplicationCategory.Game ? priorProfile.Tags?.Contains("roblox", StringComparer.OrdinalIgnoreCase) == true ? "roblox_exited" : "known_game_exited" : null);
        var evt = new IdentitySemanticEvent(Current.Id, Current.DisplayName, changed, requested, now, changed && !suppress ? enter : null, changed && !suppress ? exit : null, Current.Category, Current.Tags); SemanticEvent?.Invoke(evt); return evt;
    }
    public void Acknowledge(string identityId, DateTimeOffset now) { if (!string.IsNullOrWhiteSpace(identityId)) { var id = identityId.Trim(); _acknowledged.Add(id); _lastAcknowledgement[id] = now; } }
    public void BeginSession() { _acknowledged.Clear(); }
}

public static class ApplicationIdentityValidation
{
    public static int Validate()
    {
        var now=DateTimeOffset.UtcNow; var game=new ApplicationProfile("roblox-player","Roblox",Category:ApplicationCategory.Game,Tags:["game","roblox"],Matchers:[new(ProcessFileName:"RobloxPlayerBeta.exe")],AcknowledgementEnabled:true,AcknowledgementCooldownSeconds:1800); var generic=new ApplicationProfile("generic","Generic",new ApplicationMatcher(CompanyName:"Roblox Corporation",ProductName:"Roblox"),Category:ApplicationCategory.Game); var work=new ApplicationProfile("work","Work",new ApplicationMatcher(ProcessFileName:"devenv.exe"),Category:ApplicationCategory.FocusedWork); var aumid=new ApplicationProfile("aumid","Aumid",new ApplicationMatcher(ApplicationUserModelId:"vendor.app")); var profiles=new[] { game,generic,work,aumid };
        var roblox=new ForegroundApplicationSnapshot(now,ProcessFileName:"robloxplayerbeta.EXE",ProductName:"Roblox",CompanyName:"Roblox Corporation"); var resolved=ApplicationIdentityResolver.Resolve(roblox,profiles); Require(resolved.ProfileId=="roblox-player" && resolved.MatchKind==ApplicationMatchKind.ProcessFileName,"exact case-insensitive process match failed");
        Require(ApplicationIdentityResolver.Resolve(new(now,ProcessFileName:"RobloxPlayerBetaLauncher.exe"),profiles).ProfileId=="unknown","similarly named process matched Roblox");
        Require(ApplicationIdentityResolver.Resolve(roblox with { ApplicationUserModelId="vendor.app" },profiles).ProfileId=="aumid","AUMID did not outrank process match");
        var multi=new ApplicationProfile("multi","Multi",new ApplicationMatcher(ProcessFileName:"demo.exe",CompanyName:"Acme")); Require(ApplicationIdentityResolver.Resolve(new(now,ProcessFileName:"demo.exe",CompanyName:"Other"),[multi]).ProfileId=="unknown","multi-condition matcher accepted incomplete metadata");
        var tieA=new ApplicationProfile("a","A",new ApplicationMatcher(ProcessFileName:"x.exe")); var tieB=new ApplicationProfile("b","B",new ApplicationMatcher(ProcessFileName:"x.exe")); Require(ApplicationIdentityResolver.Resolve(new(now,ProcessFileName:"x.exe"),[tieB,tieA]).ProfileId=="a","matching tie was not deterministic");
        Require(ApplicationIdentityResolver.Resolve(new(now,ProcessFileName:"nothing.exe"),profiles).ProfileId=="unknown","unknown application was not preserved");
        var cache=new BoundedMetadataCache<string>(2); cache.Set("1","one");cache.Set("2","two");cache.Set("3","three");Require(cache.Count==2,"metadata cache was not bounded");
        var controller=new ForegroundIdentityController([game],stableHold:TimeSpan.FromSeconds(1)); Require(!controller.Update(roblox).IsNewIdentity,"identity became stable before hold"); var entered=controller.Update(roblox with { Timestamp=now.AddSeconds(1.1) }); Require(entered.IsNewIdentity && entered.AcknowledgementRequested,"stable game did not enter or request acknowledgement"); controller.Acknowledge("roblox-player",now.AddSeconds(1.1)); controller.Update(new(now.AddSeconds(2),ProcessFileName:"other.exe")); controller.Update(new(now.AddSeconds(3.2),ProcessFileName:"other.exe")); controller.Update(roblox with { Timestamp=now.AddSeconds(4.4) }); var returned=controller.Update(roblox with { Timestamp=now.AddSeconds(5.6) }); Require(returned.IsNewIdentity && !returned.AcknowledgementRequested,"acknowledgement cooldown was not respected");
        var uninterrupted=new ForegroundIdentityController([game],stableHold:TimeSpan.FromSeconds(1)); uninterrupted.Update(roblox); uninterrupted.Update(new(now.AddSeconds(.5),ProcessFileName:"other.exe")); Require(!uninterrupted.Update(roblox with { Timestamp=now.AddSeconds(1.1) }).IsNewIdentity,"interrupted game candidate incorrectly became stable"); Require(uninterrupted.Update(roblox with { Timestamp=now.AddSeconds(2.2) }).IsNewIdentity,"continuous game candidate did not become stable"); uninterrupted.Update(new(now.AddSeconds(2.4),ProcessFileName:"other.exe")); uninterrupted.Update(roblox with { Timestamp=now.AddSeconds(2.8) }); Require(uninterrupted.Current.ProfileId=="roblox-player","interrupted exit candidate incorrectly became stable");
        var repository=ApplicationProfileRepository.Load(path=>path.StartsWith("res:",StringComparison.Ordinal)?"{\"schema_version\":1,\"profiles\":[{\"id\":\"builtin\",\"category\":\"Game\",\"matchers\":[{\"process_name\":\"builtin.exe\"}]}]}":"{ broken"); Require(repository.Profiles.Count==1 && repository.Errors.Count>0,"malformed user profile disabled built-ins"); Require(ApplicationIdentityResolver.Resolve(new(now,ProcessFileName:"builtin.exe"),repository.Profiles).ProfileId=="builtin","profile schema matcher did not load");
        var builtIn=ApplicationProfileRepository.LoadFromGodot(); var builtInRoblox=ApplicationIdentityResolver.Resolve(new(now,ProcessFileName:"RobloxPlayerBeta.exe"),builtIn.Profiles); Require(builtInRoblox.ProfileId=="roblox-player" && builtInRoblox.Category==ApplicationCategory.Game,"built-in Roblox profile did not load"); Require(ApplicationIdentityResolver.Resolve(new(now,ProcessFileName:"DesktopBuddy.exe"),builtIn.Profiles).Category==ApplicationCategory.Buddy,"Buddy profile did not load"); Require(ApplicationIdentityResolver.Resolve(new(now,ProcessFileName:"explorer.exe"),builtIn.Profiles).Category==ApplicationCategory.Desktop,"desktop shell profile did not load");
        return 14;
    }
    private static void Require(bool condition,string message) { if(!condition) throw new InvalidOperationException(message); }
}
