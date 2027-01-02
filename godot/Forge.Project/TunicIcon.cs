namespace OcarinaForge.Project;

/// <summary>
/// A picture of a tunic for the Equipment page, drawn from numbers in the colour of its cloth: a simple one of Forge's own drawing, which
/// stands as the game's do and is as large. Nothing of the game's picture is in it.
/// </summary>
public static class TunicIcon
{
    public static int Side => GearIcon.Side(GearKind.Tunic);

    /// <summary>The right half of each outline, in parts of the picture's side from its middle and from its top. The left half is the same.</summary>
    static readonly (double X, double Y)[]
        Body = [(0, 0.20), (0.085, 0.105), (0.215, 0.15), (0.205, 0.30), (0.172, 0.42), (0.165, 0.53), (0.205, 0.68), (0.268, 0.875), (0.14, 0.905), (0, 0.915)],
        Sleeve = [(0.15, 0.13), (0.235, 0.155), (0.30, 0.22), (0.375, 0.40), (0.262, 0.455), (0.17, 0.32)],
        Back = [(0, 0.085), (0.085, 0.105), (0.03, 0.235), (0, 0.25)];

    /// <summary>The folds of the skirt: from where under the belt to where at the hem, and how deep.</summary>
    static readonly (double Top, double Foot, double Deep)[] Folds = [(0.045, 0.06, 0.24), (0.105, 0.15, 0.3), (0.15, 0.225, 0.2)];

    const double Rim = 0.0095, BeltTop = 0.50, BeltFoot = 0.565;

    /// <summary>The picture, as RGBA.</summary>
    public static byte[] Rgba((byte R, byte G, byte B) cloth) => PngImage.Shrunk(Drawn(cloth, out int side), side, side, Side, Side);

    /// <summary>The picture and its shadow as PNGs, as the item's icon is kept (<see cref="GearIcon.Keep"/>).</summary>
    public static (byte[] Icon, byte[] Shadow) Made((byte R, byte G, byte B) cloth) => GearIcon.Made(Drawn(cloth, out int side), side, Side)!.Value;

    static byte[] Drawn((byte R, byte G, byte B) cloth, out int side)
    {
        int wide = side = Side * GearIcon.Times;
        var rgba = new byte[wide * wide * 4];
        (double R, double G, double B) colour = (cloth.R, cloth.G, cloth.B);
        // (a border that is told apart on light cloth too)
        bool light = 0.3 * colour.R + 0.59 * colour.G + 0.11 * colour.B > 150;
        var border = light ? Times(colour, 0.5) : Between(colour, (240, 222, 170), 0.6);
        Parallel.For(0, wide, row =>
        {
            double y = (row + 0.5) / wide;
            for (int column = 0; column < wide; column++)
            {
                double x = (column + 0.5) / wide - 0.5, off = Math.Abs(x);
                if (At(x, off, y) is not { } seen) continue;
                int at = (row * wide + column) * 4;
                (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) = (Lit(seen.R), Lit(seen.G), Lit(seen.B), 255);
            }
        });
        return rgba;

        (double R, double G, double B)? At(double x, double off, double y)
        {
            // From the front to the back: the body, the sleeves, and the inside of its back in the neck.
            if (Inside(Body, off, y))
            {
                double edge = Edge(Body, off, y);
                if (edge < Rim) return Times(colour, 0.3);
                double half = y < BeltTop ? 0.21 - 0.045 * y / BeltTop : 0.165 + 0.1 * (y - BeltTop) / 0.4, across = x / half;
                double shade = 1.1 - 0.34 * across * across - 0.1 * across;
                if (y is > BeltTop and < BeltFoot)
                {
                    bool rim = Math.Min(y - BeltTop, BeltFoot - y) < 0.006, buckle = off < 0.042, hole = off < 0.024 && y is > BeltTop + 0.018 and < BeltFoot - 0.018;
                    return Times(buckle && !hole ? (222, 178, 74) : (112, 70, 40), rim || hole ? 0.55 * shade : shade);
                }
                // (a border along the neck and the hem)
                double neck = Away(off, y, Body[0], Body[1]), hem = Math.Min(Away(off, y, Body[7], Body[8]), Away(off, y, Body[8], Body[9]));
                if (neck < 0.034 || hem < 0.04) return Times(neck is > 0.029 and < 0.034 || hem is > 0.035 and < 0.04 ? Times(border, 0.5) : border, shade);
                if (y >= BeltFoot)
                    foreach (var (top, foot, deep) in Folds)
                    {
                        double down = (y - BeltFoot) / (0.9 - BeltFoot), away = Math.Abs(off - (top + (foot - top) * down)), width = 0.012 + 0.016 * down;
                        if (away < width) shade *= 1 - deep * (1 - away / width);
                    }
                // (its own shadow under the belt)
                if (y >= BeltFoot && y < BeltFoot + 0.03) shade *= 0.72 + 0.28 * (y - BeltFoot) / 0.03;
                return Times(colour, shade);
            }
            if (Inside(Sleeve, off, y))
            {
                if (Edge(Sleeve, off, y) < Rim) return Times(colour, 0.3);
                double cuff = Away(off, y, Sleeve[3], Sleeve[4]);
                double shade = (x > 0 ? 0.78 : 0.96) - 0.9 * Math.Max(0, 0.05 - Away(off, y, Body[2], Body[3])) / 0.15;
                return Times(cuff is > 0.033 and < 0.038 ? Times(border, 0.5) : cuff < 0.033 ? border : colour, shade);
            }
            return Inside(Back, off, y) ? Times(colour, Edge(Back, off, y) < Rim && off > 0.02 ? 0.25 : 0.45) : null;
        }

        static (double, double, double) Times((double R, double G, double B) of, double by) => (of.R * by, of.G * by, of.B * by);
        static (double, double, double) Between((double R, double G, double B) from, (double R, double G, double B) to, double part) =>
            (from.R + (to.R - from.R) * part, from.G + (to.G - from.G) * part, from.B + (to.B - from.B) * part);
        static byte Lit(double value) => (byte)Math.Clamp((int)Math.Floor(value + 0.5), 0, 255);
    }

    static bool Inside((double X, double Y)[] shape, double x, double y)
    {
        bool inside = false;
        for (int at = 0, before = shape.Length - 1; at < shape.Length; before = at++)
            if (shape[at].Y > y != shape[before].Y > y && x < (shape[before].X - shape[at].X) * (y - shape[at].Y) / (shape[before].Y - shape[at].Y) + shape[at].X) inside = !inside;
        return inside;
    }

    /// <summary>How far a place is from an outline, whose two halves meet in the middle without one.</summary>
    static double Edge((double X, double Y)[] shape, double x, double y)
    {
        double least = double.MaxValue;
        for (int at = 0, before = shape.Length - 1; at < shape.Length; before = at++)
            if (shape[at].X > 0 || shape[before].X > 0) least = Math.Min(least, Away(x, y, shape[before], shape[at]));
        return least;
    }

    static double Away(double x, double y, (double X, double Y) from, (double X, double Y) to)
    {
        var (wide, high) = (to.X - from.X, to.Y - from.Y);
        double along = Math.Clamp(((x - from.X) * wide + (y - from.Y) * high) / (wide * wide + high * high), 0, 1);
        var (right, down) = (x - from.X - along * wide, y - from.Y - along * high);
        return Math.Sqrt(right * right + down * down);
    }
}
