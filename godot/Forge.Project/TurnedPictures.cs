using System.Globalization;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>How a picture is turned, in degrees and to the right.</summary>
/// <param name="Angles">How far, at moments as far from each other, and steady between two. One for a picture that does not turn as it comes.</param>
/// <param name="Reach">How far from the middle of its node the picture goes, in px. What is clear of it does not count.</param>
/// <param name="Places">Where its middle is at each of these from where the node's is, x and y in px. Null for one that turns about its middle.</param>
/// <param name="Duration">How long it takes from the first to the last, in seconds.</param>
public sealed record ScreenTurn(float[] Angles, float Reach, float[]? Places = null, double Duration = 0, double Delay = 0);

/// <summary>
/// Pictures that are turned. Longshot turns none of a mod's own, but it shows a part of one. So all the turns of a picture are drawn
/// here, side by side in one that goes in the mod, and the script shows one after the other.
/// </summary>
/// <param name="Turns">How many are drawn, and how many of them are in a row.</param>
/// <param name="Side">How many dots each is across and down, with a clear one at each side.</param>
/// <param name="Shows">How large each is on the screen, in Longshot's px. A whole number, so that none is between two dots of a screen.</param>
/// <param name="First">The angle of the first, and how far the next is turned from it.</param>
/// <param name="Shown">Which of them is there, moment by moment.</param>
/// <param name="Places">Where the middle is at each moment, or null.</param>
public sealed record TurnedPicture(int Turns, int Across, int Side, int Shows, double First, double Step, int[] Shown, float[]? Places)
{
    /// <summary>The most moments in a second, and of one movement.</summary>
    const int Moments = 60, MostMoments = 600;

    /// <summary>The most and the least dots on one of Longshot's px, of which a 4K screen has two.</summary>
    const double Finest = 2, Coarsest = 0.5;

    public int Down => (Turns + Across - 1) / Across;
    public (int Width, int Height) Size => (Across * Side, Down * Side);

    /// <summary>How many dots of it are on one of Longshot's px.</summary>
    double Dots => (double)Side / Shows;

    /// <summary>How a node's picture is drawn, or null for one that is not turned.</summary>
    /// <param name="room">The bytes it may take in the game, four a dot (<see cref="OwnScreens.RoomToTurn"/>).</param>
    public static TurnedPicture? Of(ScreenNode node, int room = OwnScreens.PictureBytes)
    {
        if (node is not { Turn: { Angles.Length: > 0, Reach: > 0 } turn, Picture.Own: true }) return null;
        double least = turn.Angles.Min(), range = Math.Min(turn.Angles.Max() - least, 360), reach = turn.Reach * ScreenScript.Scale;
        if (turn.Angles.Length == 1 || turn.Duration <= 0 || range <= 0 && turn.Places is null) return Made(1, [turn.Angles[^1]], turn.Places?[^2..]);

        int moments = Math.Clamp((int)Math.Ceiling(turn.Duration * Moments), 2, MostMoments);
        float At(float[] of, int moment, int step = 1, int offset = 0)
        {
            double at = (double)moment / (moments - 1) * (of.Length / step - 1);
            int before = Math.Min((int)at, of.Length / step - 1), after = Math.Min(before + 1, of.Length / step - 1);
            return (float)double.Lerp(of[before * step + offset], of[after * step + offset], at - before);
        }
        float[] angles = [.. Enumerable.Range(0, moments).Select(moment => At(turn.Angles, moment))];
        float[]? places = turn.Places is { } given ? [.. Enumerable.Range(0, moments * 2).Select(i => At(given, i / 2, 2, i % 2))] : null;

        // As many as its edge goes px, for one that moves by no more than that each time. Fewer when they would be coarse, and coarse when they would be few.
        int wanted = range <= 0 ? 1 : Math.Clamp((int)Math.Ceiling(range / 180 * Math.PI * reach) + 1, 2, moments);
        int turns = Most(1, (wanted + 1) / 2, wanted);
        if (Fit(turns, reach, room).Dots < Coarsest) turns = Most(Coarsest, Math.Min(2, wanted), turns);
        return Made(turns, angles, places);

        int Most(double dots, int from, int to)
        {
            while (to > from && Fit(to, reach, room).Dots < dots) to--;
            return to;
        }

        TurnedPicture Made(int turns, float[] angles, float[]? places)
        {
            var (across, side, dots) = Fit(turns, reach, room);
            // (all the way round, the last is beside the first)
            double step = turns == 1 ? 0 : range >= 360 ? 360.0 / turns : range / (turns - 1);
            int[] shown = [.. angles.Select(angle => step == 0 ? 0 : (int)Math.Round((angle - least) / step) % turns)];
            return new TurnedPicture(turns, across, side, Math.Max(1, (int)Math.Ceiling(side / dots)), turns == 1 ? angles[^1] : least, step, shown, places?.All(place => Math.Abs(place) < 0.05f) == true ? null : places);
        }
    }

    /// <summary>The largest so many can be.</summary>
    static (int Across, int Side, double Dots) Fit(int turns, double reach, int room)
    {
        int least = 3, most = Math.Min((int)Math.Ceiling(reach * 2 * Finest) + 2, OwnScreens.LongestPicture), across = Row(turns, least);
        for (int side = most; least < side; side = (least + most + 1) / 2)
            if (Row(turns, side) is > 0 and var row) (least, across) = (side, row);
            else most = side - 1;
        return (Math.Max(across, 1), least, (least - 2) / (reach * 2));

        // How many in a row, for as little as possible in all. 0 when there is no room.
        int Row(int turns, int side)
        {
            int best = 0;
            long area = long.MaxValue;
            for (int row = 1, longest = OwnScreens.LongestPicture / side; row <= Math.Min(turns, longest); row++)
                if ((turns + row - 1) / row is var down && down <= longest && (long)row * down * side * side * 4 is var takes && takes <= room && takes < area) (best, area) = (row, takes);
            return best;
        }
    }

    /// <summary>Where it is in the mod: a name of its own for each way it is drawn.</summary>
    public string File(ScreenNode node) => OwnScreens.PictureFile(node.Picture!.Path,
        string.Create(CultureInfo.InvariantCulture, $"{node.Picture.Mode} {node.Size[0]:0.##} {node.Size[1]:0.##} {Turns} {Side} {Shows} {First:0.###} {Step:0.####}"));

    /// <summary>Where a picture is on its node, in px: left, top, width and height, and the part of the picture that is there.</summary>
    static (double[] On, double[] Part) Lies(int width, int height, float[] size, int mode)
    {
        double across = size[0], down = size[1];
        double[] all = [0, 0, width, height];
        double times = mode == 6 ? Math.Max(across / width, down / height) : Math.Min(across / width, down / height);
        return mode switch
        {
            2 => ([0, 0, width, height], all),
            3 => ([(across - width) / 2, (down - height) / 2, width, height], all),
            4 or 5 => ([(across - width * times) / 2, (down - height * times) / 2, width * times, height * times], all),
            6 when times > 0 => ([0, 0, across, down], [(width - across / times) / 2, (height - down / times) / 2, across / times, down / times]),
            _ => ([0, 0, across, down], all),
        };
    }

    /// <summary>How far a picture goes from the middle of a node, in px (<see cref="ScreenTurn.Reach"/>). 0 when nothing of it is seen.</summary>
    /// <param name="mode">As <see cref="ScreenPicture.Mode"/>.</param>
    public static float ReachOf(byte[] rgba, int width, int height, float[] size, int mode)
    {
        var (on, part) = Lies(width, height, size, mode);
        double far = 0;
        for (int y = Math.Max(0, (int)part[1]); y < Math.Min(height, Math.Ceiling(part[1] + part[3])); y++)
            for (int x = Math.Max(0, (int)part[0]); x < Math.Min(width, Math.Ceiling(part[0] + part[2])); x++)
            {
                if (rgba[(y * width + x) * 4 + 3] == 0) continue;
                double Off(int at, int axis) => new[] { at, at + 1 }.Max(edge => Math.Abs(on[axis] + (Math.Clamp(edge, part[axis], part[axis] + part[axis + 2]) - part[axis]) / part[axis + 2] * on[axis + 2] - size[axis] / 2));
                far = Math.Max(far, double.Hypot(Off(x, 0), Off(y, 1)));
            }
        return (float)far;
    }

    /// <summary>All the turns of a picture, in one.</summary>
    public byte[] Draw(byte[] rgba, int width, int height, ScreenNode node)
    {
        var (on, part) = Lies(width, height, node.Size, node.Picture!.Mode);
        // (a large picture is brought near the size it has here first, since only the four dots round a place are looked at)
        int smaller = Math.Clamp((int)Math.Ceiling(width * on[2] / part[2] * ScreenScript.Scale * Dots), 1, width), lower = Math.Clamp((int)Math.Ceiling(height * on[3] / part[3] * ScreenScript.Scale * Dots), 1, height);
        if (smaller < width || lower < height)
        {
            rgba = PngImage.Shrunk(rgba, width, height, smaller, lower);
            part = [part[0] * smaller / width, part[1] * lower / height, part[2] * smaller / width, part[3] * lower / height];
            (width, height) = (smaller, lower);
        }
        var (wide, high) = Size;
        var drawn = new byte[wide * high * 4];
        double middleX = node.Size[0] / 2.0, middleY = node.Size[1] / 2.0, dot = 1 / (Dots * ScreenScript.Scale);
        var sum = new double[4];
        for (int turn = 0; turn < Turns; turn++)
        {
            var (sin, cos) = Math.SinCos((First + turn * Step) / 180 * Math.PI);
            for (int row = 1; row < Side - 1; row++)
                for (int column = 1; column < Side - 1; column++)
                {
                    double x = (column + 0.5 - Side / 2.0) * dot, y = (row + 0.5 - Side / 2.0) * dot;
                    // (back to where it was before the turn)
                    double fromX = part[0] + (middleX + x * cos + y * sin - on[0]) / on[2] * part[2] - 0.5, fromY = part[1] + (middleY - x * sin + y * cos - on[1]) / on[3] * part[3] - 0.5;
                    int left = (int)Math.Floor(fromX), top = (int)Math.Floor(fromY);
                    Array.Clear(sum);
                    for (int i = 0; i < 4; i++)
                    {
                        int px = left + i % 2, py = top + i / 2;
                        // (of one that covers its node, what hangs over is cut off)
                        if (px < Math.Floor(part[0]) || py < Math.Floor(part[1]) || px >= Math.Ceiling(part[0] + part[2]) || py >= Math.Ceiling(part[1] + part[3]) || px < 0 || py < 0 || px >= width || py >= height) continue;
                        int from = (py * width + px) * 4;
                        double much = (i % 2 == 0 ? 1 - (fromX - left) : fromX - left) * (i / 2 == 0 ? 1 - (fromY - top) : fromY - top) * rgba[from + 3];
                        for (int c = 0; c < 3; c++) sum[c] += much * rgba[from + c];
                        sum[3] += much;
                    }
                    if (sum[3] <= 0) continue;
                    int at = ((turn / Across * Side + row) * wide + turn % Across * Side + column) * 4;
                    for (int c = 0; c < 3; c++) drawn[at + c] = (byte)Math.Round(sum[c] / sum[3]);
                    drawn[at + 3] = (byte)Math.Round(sum[3]);
                }
        }
        return PngImage.Encode(drawn, wide, high);
    }
}
