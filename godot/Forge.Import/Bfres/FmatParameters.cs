namespace OcarinaForge.Import;

/// <summary>The settings and numbers of one version-10 material (docs/formats/materials-and-textures.md, "Tints"), by name hash.</summary>
sealed class FmatParameters
{
    readonly byte[] _data;
    readonly int _parameters, _count, _values;
    readonly Dictionary<ulong, string> _options;

    FmatParameters(byte[] data, int material, int info, int shader)
    {
        _data = data;
        _options = Options(data, info, shader);
        _parameters = Pointer(data, shader + 0x20);
        _values = Pointer(data, material + 0x58);
        _count = _parameters == 0 || _values == 0 ? 0 : Bin.U16(data, shader + 0x4A);
    }

    /// <summary>Null when the material has no shader block. Throws when the file is too short for what it points to.</summary>
    public static FmatParameters? Open(byte[] data, int material)
    {
        int info = Pointer(data, material + 0x10);
        if (info == 0) return null;
        int shader = Pointer(data, info);
        return shader == 0 ? null : new FmatParameters(data, material, info, shader);
    }

    /// <summary>What this material sets, or nothing when it leaves it at its default.</summary>
    public string Option(ulong name) => _options.GetValueOrDefault(name) ?? "";

    /// <summary>A parameter's numbers, when it is of this type and they are all usable.</summary>
    public double[]? Numbers(ulong name, int type)
    {
        for (int i = 0; i < _count; i++)
        {
            int entry = _parameters + i * 24;
            if (Bin.U64(_data, entry + 8) != name) continue;
            if (Bin.U16(_data, entry + 18) != type) return null;
            int at = _values + Bin.U16(_data, entry + 16);
            var values = new double[type switch { 12 => 1, 15 => 4, 30 => 6, _ => 0 }];
            for (int item = 0; item < values.Length; item++) values[item] = Bin.F32(_data, at + item * 4);
            return values.All(value => double.IsFinite(value) && Math.Abs(value) < 1e4) ? values : null;
        }
        return null;
    }

    /// <summary>A whole-number parameter.</summary>
    public int? Number(ulong name)
    {
        const int whole = 4;
        for (int i = 0; i < _count; i++)
        {
            int entry = _parameters + i * 24;
            if (Bin.U64(_data, entry + 8) == name)
                return Bin.U16(_data, entry + 18) == whole ? Bin.I32(_data, _values + Bin.U16(_data, entry + 16)) : null;
        }
        return null;
    }

    static Dictionary<ulong, string> Options(byte[] data, int info, int shader)
    {
        var options = new Dictionary<ulong, string>();
        int names = Pointer(data, shader + 0x40), values = Pointer(data, info + 0x30), indices = Pointer(data, info + 0x38);
        int count = Bin.U16(data, info + 0x48);
        if (names == 0 || values == 0) return options;
        // On/off settings come first and are bits elsewhere. The rest are strings.
        int switches = Bin.U16(data, info + 0x46);
        int known = (int)Bin.U32(data, names + 4);
        // A material that sets every option there is, in order, has no index list.
        if (indices == 0 && count != known) return options;
        for (int i = switches; i < count; i++)
        {
            int option = indices == 0 ? i : Bin.U16(data, indices + i * 2);
            if (option >= known) continue;
            options[Key(data, names, option)] = Bin.LengthString(data, Pointer(data, values + (i - switches) * 8));
        }
        return options;
    }

    static ulong Key(byte[] data, int dictionary, int index) => Bin.U64(data, dictionary + 8 + 16 * (index + 1) + 8);

    static int Pointer(byte[] data, int at)
    {
        ulong value = Bin.U64(data, at);
        return value < (ulong)data.Length ? (int)value : 0;
    }
}
