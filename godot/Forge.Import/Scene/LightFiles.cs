namespace OcarinaForge.Import;

/// <summary>
/// Reads the game's light files: the world parameters, tables of the hours, palettes and lamps. Each may name a
/// <c>$parent</c> and hold only what differs from it, which is followed here. <c>docs/formats/lighting.md</c> has the files.
/// </summary>
/// <param name="over">What the author's project has in place of a file, by its path as <see cref="Where"/> gives it, or null for the
/// game's. It may have files the game does not.</param>
public sealed class LightFiles(DumpFolder dump, Func<string, Dictionary<string, object?>?>? over = null)
{
    /// <summary>The pack with the tables of the hours and the palettes.</summary>
    public const string PalettePack = "Pack/EnvPalette.pack.zs";

    public const string Parent = "$parent";

    const int Deepest = 16;

    readonly object _lock = new();
    readonly Dictionary<string, Dictionary<string, object?>?> _raw = new(StringComparer.Ordinal), _read = new(StringComparer.Ordinal);
    Dictionary<string, (string Pack, SarcArchive Files)>? _packed;

    public DumpFolder Dump => dump;

    /// <summary>The file a reference such as <c>Work/WorldMgr/WorldParam/X.game__wm__WorldParam.gyml</c> names, or empty.</summary>
    public static string FileOf(string? reference)
    {
        string path = (reference ?? "").TrimStart('?');
        if (path.StartsWith("Work/", StringComparison.Ordinal)) path = path["Work/".Length..];
        return path.EndsWith(".gyml", StringComparison.Ordinal) ? path[..^".gyml".Length] + ".bgyml" : path;
    }

    /// <summary>How the game's files name a file: the other way round from <see cref="FileOf"/>.</summary>
    public static string ReferenceTo(string path) =>
        "Work/" + (path.EndsWith(".bgyml", StringComparison.Ordinal) ? path[..^".bgyml".Length] + ".gyml" : path);

    /// <summary>A file's name without its folder and what comes after the first dot: <c>KokiriForest_Noon</c>.</summary>
    public static string NameOf(string? path)
    {
        string name = (path ?? "")[((path ?? "").LastIndexOf('/') + 1)..];
        int dot = name.IndexOf('.');
        return dot < 0 ? name : name[..dot];
    }

    /// <summary>
    /// Where a file is: its path when it is loose, or the pack's path and then its path there, as an edit of a data file names
    /// it. Null for one the game does not have.
    /// </summary>
    public string? Where(string path)
    {
        if (path.Length == 0) return null;
        if (dump.Exists(path)) return path;
        return Packed().TryGetValue(path, out var found) ? $"{found.Pack}/{path}" : null;
    }

    /// <summary>A file as it is, without what its parent has, or null when there is none. It is not to be changed.</summary>
    public Dictionary<string, object?>? Raw(string path)
    {
        lock (_lock)
        {
            if (_raw.TryGetValue(path, out var known)) return known;
            string? where = Where(path);
            return _raw[path] = over?.Invoke(where ?? path) ?? (where is null ? null : Load(path));
        }
    }

    /// <summary>A file with what its parents have, or null when there is none. It is not to be changed.</summary>
    public Dictionary<string, object?>? Read(string path)
    {
        lock (_lock) return _read.TryGetValue(path, out var known) ? known : _read[path] = Read(path, 0);
    }

    /// <summary>The bytes of a file, or null when the game has none.</summary>
    public byte[]? Bytes(string path) => dump.Exists(path) ? dump.Read(path)
        : Packed().TryGetValue(path, out var found) && found.Files.TryRead(path, out var data) ? data : null;

    /// <summary>The files of a kind there are, loose or packed, by their paths.</summary>
    public List<string> All(string folder, string ending) =>
        [.. dump.Files(folder, "*" + ending).Concat(Packed().Keys.Where(path => path.StartsWith(folder + "/", StringComparison.Ordinal) && path.EndsWith(ending, StringComparison.Ordinal)))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>
    /// What a file has with its parent's below it: a value of its own is in place of the parent's, and a group of values (a colour,
    /// a layer of mist) has the parent's for each it does not say.
    /// </summary>
    public static Dictionary<string, object?> Over(IReadOnlyDictionary<string, object?> parent, IReadOnlyDictionary<string, object?> own)
    {
        var all = new Dictionary<string, object?>(parent, StringComparer.Ordinal);
        foreach (var (key, value) in own)
            if (key != Parent)
                all[key] = value is Dictionary<string, object?> inner && all.GetValueOrDefault(key) is Dictionary<string, object?> below ? Over(below, inner) : value;
        return all;
    }

    Dictionary<string, object?>? Load(string path)
    {
        try { return Bytes(path) is { } data ? Byml.Load(data) as Dictionary<string, object?> : null; }
        catch (ImportException) { return null; }
    }

    // (a file that names itself as its parent, by way of others, has what was found until then)
    Dictionary<string, object?>? Read(string path, int depth)
    {
        if (Raw(path) is not { } own) return null;
        return Below(own, depth);
    }

    Dictionary<string, object?> Below(Dictionary<string, object?> own, int depth)
    {
        // (a group of values may name a parent of its own, as a layer of mist does)
        var full = own.ToDictionary(pair => pair.Key, pair => pair.Value is Dictionary<string, object?> inner && inner.ContainsKey(Parent) ? Below(inner, depth + 1) : pair.Value,
            StringComparer.Ordinal);
        var parent = own.GetValueOrDefault(Parent) is string named && depth < Deepest ? Read(FileOf(named), depth + 1) : null;
        return Over(parent ?? [], full);
    }

    /// <summary>
    /// The files of the packs that hold light: the palettes', and the one the game starts with, which has the world parameter
    /// of the open field.
    /// </summary>
    Dictionary<string, (string Pack, SarcArchive Files)> Packed()
    {
        lock (_lock)
        {
            if (_packed is not null) return _packed;
            var found = new Dictionary<string, (string, SarcArchive)>(StringComparer.Ordinal);
            foreach (string pack in dump.Files("Pack", "Bootup.*.pack.zs").Where(path => path.Count(c => c == '/') == 1).Order(StringComparer.Ordinal).Append(PalettePack))
            {
                if (!dump.Exists(pack)) continue;
                try
                {
                    var files = new SarcArchive(dump.Read(pack));
                    foreach (string name in files.Names)
                        if (name.StartsWith("WorldMgr/", StringComparison.Ordinal)) found.TryAdd(name, (pack, files));
                }
                catch (ImportException) { }
            }
            return _packed = found;
        }
    }
}

/// <summary>The values of a light file, by their path in it: <c>VolumeFogParams1/EmissionColor</c>.</summary>
public sealed class LightValues(IReadOnlyDictionary<string, object?> values)
{
    public static readonly LightValues None = new(new Dictionary<string, object?>());

    public IReadOnlyDictionary<string, object?> All => values;

    public object? Value(string path)
    {
        object? at = values;
        foreach (string part in path.Split('/')) at = (at as IReadOnlyDictionary<string, object?>)?.GetValueOrDefault(part);
        return at;
    }

    /// <summary>A number, whatever kind of number the file has, or null.</summary>
    public double? Number(string path) => AsNumber(Value(path));

    public double Number(string path, double otherwise) => Number(path) ?? otherwise;
    public bool Flag(string path, bool otherwise = false) => Value(path) as bool? ?? otherwise;
    public string Text(string path) => Value(path) as string ?? "";

    public LightColour? Colour(string path) => Value(path) is IReadOnlyDictionary<string, object?> map
        && AsNumber(map.GetValueOrDefault("R")) is { } r && AsNumber(map.GetValueOrDefault("G")) is { } g && AsNumber(map.GetValueOrDefault("B")) is { } b
            ? new LightColour(r, g, b, AsNumber(map.GetValueOrDefault("A")) ?? 1) : null;

    public static double? AsNumber(object? value) => value switch
    {
        float number => number,
        double number => number,
        int number => number,
        long number => number,
        uint number => number,
        ulong number => number,
        BymlU32 number => number.Value,
        BymlS64 number => number.Value,
        BymlU64 number => number.Value,
        BymlF64 number => number.Value,
        _ => null,
    };

    /// <summary>Values between two files': numbers and colours go over by <paramref name="part"/>, and what cannot is as the first until half way.</summary>
    public static LightValues Between(LightValues from, LightValues to, double part)
    {
        if (part <= 0) return from;
        return part >= 1 ? to : new LightValues(Mix(from.All, to.All, part));
    }

    static Dictionary<string, object?> Mix(IReadOnlyDictionary<string, object?> from, IReadOnlyDictionary<string, object?> to, double part)
    {
        var all = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (string key in from.Keys.Union(to.Keys))
        {
            object? a = from.GetValueOrDefault(key), b = to.GetValueOrDefault(key);
            if (a is null || b is null) all[key] = a ?? b;
            else if (a is IReadOnlyDictionary<string, object?> first && b is IReadOnlyDictionary<string, object?> second) all[key] = Mix(first, second, part);
            else if (a is not uint and not BymlU32 && AsNumber(a) is { } x && AsNumber(b) is { } y) all[key] = x + (y - x) * part;
            else all[key] = part < 0.5 ? a : b;
        }
        return all;
    }
}

/// <summary>A colour of the game's light files: linear, as light adds up, and not as a picture has it.</summary>
public readonly record struct LightColour(double R, double G, double B, double A = 1)
{
    public static readonly LightColour White = new(1, 1, 1);

    public static LightColour operator *(LightColour a, LightColour b) => new(a.R * b.R, a.G * b.G, a.B * b.B, a.A * b.A);
    public static LightColour operator *(LightColour a, double by) => new(a.R * by, a.G * by, a.B * by, a.A);
    public static LightColour operator +(LightColour a, LightColour b) => new(a.R + b.R, a.G + b.G, a.B + b.B, a.A);

    /// <summary>How bright it looks.</summary>
    public double Brightness => 0.2126 * R + 0.7152 * G + 0.0722 * B;

    /// <summary>As a screen or a picture has it, each part from 0 to 1. One that is brighter keeps its hue.</summary>
    public LightColour Screen()
    {
        double most = Math.Max(1, Math.Max(R, Math.Max(G, B)));
        return new(Curve(R / most), Curve(G / most), Curve(B / most), A);
        static double Curve(double value) => value <= 0.0031308 ? Math.Max(0, value) * 12.92 : 1.055 * Math.Pow(value, 1 / 2.4) - 0.055;
    }

    /// <summary>The other way round from <see cref="Screen"/>.</summary>
    public static LightColour FromScreen(double r, double g, double b, double a = 1)
    {
        return new(Line(r), Line(g), Line(b), a);
        static double Line(double value) => value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    /// <summary>
    /// The hue of a glowing body at a temperature in kelvin, white at 6500 and with the same brightness at each: orange below, blue
    /// above. By the curve of Kim and others for the colours of a black body.
    /// </summary>
    public static LightColour OfTemperature(double kelvin)
    {
        var (white, own) = (Body(6500), Body(Math.Clamp(kelvin, 1667, 25000)));
        var hue = new LightColour(Math.Max(0, own.R / white.R), Math.Max(0, own.G / white.G), Math.Max(0, own.B / white.B));
        return hue * (1 / hue.Brightness);

        static LightColour Body(double t)
        {
            double k = 1000 / t, x = t <= 4000 ? -0.2661239 * k * k * k - 0.2343589 * k * k + 0.8776956 * k + 0.179910
                : -3.0258469 * k * k * k + 2.1070379 * k * k + 0.2226347 * k + 0.240390;
            double y = t <= 2222 ? -1.1063814 * x * x * x - 1.34811020 * x * x + 2.18555832 * x - 0.20219683
                : t <= 4000 ? -0.9549476 * x * x * x - 1.37418593 * x * x + 2.09137015 * x - 0.16748867
                : 3.0817580 * x * x * x - 5.87338670 * x * x + 3.75112997 * x - 0.37001483;
            double bigX = x / y, bigZ = (1 - x - y) / y;
            return new(3.2404542 * bigX - 1.5371385 - 0.4985314 * bigZ, -0.9692660 * bigX + 1.8760108 + 0.0415560 * bigZ, 0.0556434 * bigX - 0.2040259 + 1.0572252 * bigZ);
        }
    }
}
