using System.Globalization;

namespace OcarinaForge.Import;

/// <summary>The box around an actor's model, in model space (metres at a scale of one).</summary>
public sealed record ModelBox(double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ);

/// <summary>
/// Every actor's model box, from the game's actor table <c>RSDB/ActorInfo</c>. No model is read. An actor without a
/// box has no model.
/// </summary>
public static class ModelBoxes
{
    public static Dictionary<string, ModelBox> Read(DumpFolder dump)
    {
        // ActorInfo.Product.<version>.rstbl.byml, the highest version.
        string path = dump.Files("RSDB", "ActorInfo.Product.*.rstbl.byml*")
            .Select(file => (Path: file, Parts: System.IO.Path.GetFileName(file).Split('.')))
            .Where(file => int.TryParse(file.Parts[2], out _))
            .OrderBy(file => int.Parse(file.Parts[2], CultureInfo.InvariantCulture))
            .Select(file => file.Path).LastOrDefault()
            ?? throw new ImportException("the dump has no actor table (RSDB/ActorInfo)");
        if (dump.ReadByml(path) is not List<object?> rows)
            throw new ImportException($"{path} is not a table");
        var found = new Dictionary<string, ModelBox>(StringComparer.Ordinal);
        foreach (var row in rows.OfType<Dictionary<string, object?>>())
        {
            if (row.GetValueOrDefault("__RowId") is string actor
                && Corner(row, "ModelAabbMin") is { } min && Corner(row, "ModelAabbMax") is { } max)
                found[actor] = new ModelBox(min.X, min.Y, min.Z, max.X, max.Y, max.Z);
        }
        return found;
    }

    static (double X, double Y, double Z)? Corner(Dictionary<string, object?> row, string name)
    {
        if (row.GetValueOrDefault(name) is not Dictionary<string, object?> corner) return null;
        if (Number(corner, "X") is { } x && Number(corner, "Y") is { } y && Number(corner, "Z") is { } z)
            return (x, y, z);
        return null;
    }

    static double? Number(Dictionary<string, object?> corner, string axis) => corner.GetValueOrDefault(axis) switch
    {
        float number => number,
        double number => number,
        BymlF64 number => number.Value,
        int number => number,
        _ => null,
    };
}
