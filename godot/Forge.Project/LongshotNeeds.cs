using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// What a mod asks of the Longshot that runs it, read from the files it holds. Its manifest says so, and an older Longshot then
/// keeps the mod off and names what it lacks, where it would else refuse some of the files and run the rest.
/// </summary>
/// <param name="Features">What Longshot calls the features the mod cannot run without (<c>requires</c>), in order.</param>
/// <param name="Release">The first release with what no feature names (<c>longshot >=</c> in <c>dependencies</c>), or null.</param>
/// <param name="Nightly">The first nightly with it (<c>minNightly</c>), or 0.</param>
public sealed partial record LongshotNeeds(IReadOnlyList<string> Features, Version? Release, int Nightly)
{
    /// <summary>An item of the mod's own that Link's bag takes and the save keeps (MagicBeanDev/Longshot#4574, nightly-1923).</summary>
    public const string KeptItems = "content.patch.flagItem";

    /// <summary>An actor of the game's with another one's sounds. No release has it yet (types of nightly-2083).</summary>
    public const string ActorSounds = "content.changeActor.sounds";

    /// <summary>What a mod with none of the below asks for.</summary>
    public static readonly LongshotNeeds None = new([], null, 0);

    /// <summary>The oldest Longshot that has all the API the scripts Forge writes use, and what its own actors and objects are made with (types of nightly-1759, 2026-12-30).</summary>
    static readonly (Version, int) Scripts = (new(4, 3, 0), 1759);

    /// <summary>A path's <c>add</c> that copies another of the file (#4098, 2026-12-18).</summary>
    static readonly (Version, int) CopyingAdd = (new(4, 3, 0), 1696);

    /// <summary>A day's other days, its home and its bed (nightly-1696, 2026-12-18). <c>path</c>, <c>place</c> and a plain <c>schedule</c> are in release 4.0.0 already.</summary>
    static readonly (Version, int) Schedules = (new(4, 3, 0), 1696);

    /// <summary>An animation file made of the game's clips (nightly-2000). No release has it yet.</summary>
    const string MadeClips = "content.animationFile";

    /// <summary>Asset patches (#3774), and one of a file that <c>alias</c> copies (#4099, 2026-12-18).</summary>
    static readonly (Version, int) AssetPatch = (new(4, 2, 0), 1444), Copies = (new(4, 2, 0), 1668);

    /// <summary>The params of a flow's event that name a flag, and so can name one of the mod's by its id.</summary>
    [GeneratedRegex("^(GameDataName|ChoiceExcludeGameData[1-5])$")]
    private static partial Regex FlagParameter();

    [GeneratedRegex("""import\s*\{([^}]*)\}\s*from\s*"longshot/content"\s*;""")]
    private static partial Regex ContentImport();

    /// <summary>A line of <see cref="ActorChanges"/> with sounds, which it writes last. Beside a content module of the author's, each is in an <c>add</c>.</summary>
    [GeneratedRegex("""^(?:add\(\(\) => )?changeActor\(\{.*[ ]sounds: (?:"[^"]*"|\{[^{}]*\}) \}\)\)?;\r?$""", RegexOptions.Multiline)]
    private static partial Regex SoundsLike();

    [GeneratedRegex(@"^\s*longshot\s*(?:(<=|>=|=|<|>)\s*([0-9]+(?:\.[0-9]+){0,2})\s*)?$")]
    private static partial Regex Dependency();

    /// <summary>What a mod of these files needs.</summary>
    /// <param name="requires">The features that parts of the mod ask for by themselves (<see cref="ModManifest.Requires"/>).</param>
    public static LongshotNeeds Of(IEnumerable<(string Path, byte[] Data)> files, IEnumerable<string>? requires = null)
    {
        var features = new SortedSet<string>(requires ?? [], StringComparer.Ordinal);
        Version? release = null;
        int nightly = 0;
        foreach (var (path, data) in files)
            if (path.StartsWith("patches/", StringComparison.Ordinal) && path.EndsWith(".json", StringComparison.Ordinal)) Patch(data);
            else if (path.StartsWith("romfs/", StringComparison.Ordinal) && path.EndsWith(".lspatch", StringComparison.Ordinal))
            {
                Since(AssetPatch);
                if (data.Length >= 12 && data.AsSpan().StartsWith("LSPATCH\0"u8) && BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8)) == 2)
                    features.Add("content.patch.assetSources");
            }
            else if (GeneratedScripts.Has(path) || path == OwnItemPage.ScriptPath || path == OwnItemUseScript.ScriptPath || path == OwnItemCards.ScriptPath || path == GroundPickups.ScriptPath) Since(Scripts);
            else if (path is ModOverlay.ContentModule or ModOverlay.OtherContentModule)
            {
                if (SoundsLike().IsMatch(Encoding.UTF8.GetString(data))) features.Add(ActorSounds);
                foreach (Match import in ContentImport().Matches(Encoding.UTF8.GetString(data)))
                    foreach (string name in import.Groups[1].Value.Split(',').Select(item => item.Split(" as ")[0].Trim()))
                        if (name is "actor" or "prop") Since(Scripts);
                        else if (name is "alias") Since(Copies);
                        else if (name is "schedule") Since(Schedules);
                        else if (name is "animationFile") features.Add(MadeClips);
            }
        return features.Count == 0 && release is null ? None : new([.. features], release, nightly);

        void Since((Version Release, int Nightly) first)
        {
            if (release is null || first.Release > release) release = first.Release;
            nightly = Math.Max(nightly, first.Nightly);
        }

        void Patch(byte[] data)
        {
            JsonDocument patch;
            try { patch = JsonDocument.Parse(data, new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }); }
            // (one the author wrote, which Longshot says what is wrong with)
            catch (JsonException) { return; }
            using (patch)
            {
                if (patch.RootElement.ValueKind != JsonValueKind.Object) return;
                if (patch.RootElement.TryGetProperty("from", out _)) features.Add("content.patch.from");
                foreach (var op in Ops("flags")) if (Is(op, "item")) features.Add(KeptItems);
                foreach (var op in Ops("ops")) if (Is(op, "add") && op.TryGetProperty("from", out _)) Since(CopyingAdd);
                foreach (var op in Ops("flow"))
                {
                    if (op.TryGetProperty("create", out _) || op.TryGetProperty("instance", out _)) features.Add("content.patch.flowActor");
                    if (Is(op, "switch") || Is(op, "subflow") || Is(op, "entry") || Is(op, "actor")) features.Add("content.patch.flowCalls");
                    if (Is(op, "case")) features.Add("content.patch.flowCase");
                    foreach (string key in new[] { "params", "set" })
                        if (op.TryGetProperty(key, out var values) && values.ValueKind == JsonValueKind.Object)
                            foreach (var value in values.EnumerateObject())
                                if (value.Value.ValueKind == JsonValueKind.Array) features.Add("content.patch.vector");
                                else if (FlagParameter().IsMatch(value.Name) && value.Value.ValueKind == JsonValueKind.String && value.Value.GetString()!.Contains(':'))
                                    features.Add("content.patch.flowCalls");
                }

                IEnumerable<JsonElement> Ops(string kind) => patch.RootElement.TryGetProperty(kind, out var list) && list.ValueKind == JsonValueKind.Array
                    ? list.EnumerateArray().Where(op => op.ValueKind == JsonValueKind.Object) : [];
            }
        }

        static bool Is(JsonElement op, string kind) => op.TryGetProperty("op", out var name) && name.ValueKind == JsonValueKind.String && name.ValueEquals(kind);
    }

    /// <summary>What <c>dependencies</c> says for <see cref="Release"/>.</summary>
    public string? Depends => Release is null ? null : $"longshot >= {Release}";

    /// <summary>Whether an entry of <c>dependencies</c> is about Longshot itself: a mod can have one of these.</summary>
    public static bool OfLongshot(string dependency) => Dependency().IsMatch(dependency);

    /// <summary>Whether an entry about Longshot keeps the mod off every release that is older than <see cref="Release"/>.</summary>
    public bool KeptBy(string dependency) => Release is null || Dependency().Match(dependency) is { Success: true } said
        && said.Groups[1].Value is ">=" or ">" or "=" && Version.Parse(said.Groups[2].Value.Contains('.') ? said.Groups[2].Value : said.Groups[2].Value + ".0") is var least
        && new Version(least.Major, least.Minor, Math.Max(least.Build, 0)) >= Release;

    /// <summary>The needs in words, for the author.</summary>
    public string Words => string.Join(", and ", new[]
    {
        Release is null ? "" : $"Longshot {Release} or later (of the nightlies, nightly-{Nightly} or later)",
        Features.Count == 0 ? "" : $"one that has {string.Join(", ", Features)}",
    }.Where(text => text.Length > 0));
}
