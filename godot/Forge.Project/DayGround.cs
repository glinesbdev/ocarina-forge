using System.Globalization;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What the walking ground says of a day: something to look at, never a reason to leave it out.</summary>
/// <param name="Other">The other day it is in, counted from 0, or -1 for the usual one.</param>
/// <param name="Part">The part, counted from 0 as the author has them.</param>
/// <param name="Ground">Where the place would lie on the ground, when that is what it needs.</param>
/// <param name="Serious">The character will not get there, as far as the ground tells. Else it is only worth a look.</param>
public sealed record DayHint(string Text, int Other, int Part, float[]? Ground = null, bool Serious = true);

/// <summary>Holds a day's places and ways against the ground the game's characters find their way on (<see cref="MapNavigation"/>).</summary>
/// <remarks>
/// What stands on the ground is not in it. In the brothers' house of Kokiri Forest it runs on over the fire pit, at which a character
/// stuck (a game run, 2026-12-31), and through Reed's doorway, a hand wide in it, another one walked. So only another character
/// close to a place is named besides.
/// </remarks>
public static class DayGround
{
    /// <summary>From here on a place is said to be off the ground, in metres across and in height. The ground is a little coarser than what is seen.</summary>
    const double Beside = 0.3, Height = 0.6;

    /// <summary>Two characters this close push each other, in metres.</summary>
    const double Close = 0.7;

    /// <param name="stands">Where the character is placed in the map, from which it sets off when a day has only one part.</param>
    /// <param name="others">The other characters of the map, where they are placed.</param>
    public static IReadOnlyList<DayHint> Look(MapNavigation ground, CharacterDay day, float[] stands, IReadOnlyList<(string Name, float[] At)> others)
    {
        var hints = new List<DayHint>();
        var said = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (other, parts) in day.Others.Select((item, at) => (at, item.Parts)).Prepend((-1, day.Parts)))
        {
            var order = CharacterDay.InOrder(parts);
            for (int at = 0; at < order.Count; at++)
            {
                var (index, part) = order[at];
                if (End(part) is not { } end) continue;
                void Say(string text, float[]? put = null, bool serious = true)
                {
                    // (one place is often visited twice)
                    if (said.Add(text)) hints.Add(new(text, other, index, put, serious));
                }
                if (part.Does != DayDoes.Walks)
                    foreach (var (name, spot) in others.Where(item => Far(item.At, end.At) < Close).Take(1))
                        Say($"{end.Name} is {Metres(Far(spot, end.At))} from where {name} stands. Two characters that close push each other.", serious: false);
                if (ground.At(Spot(end.At)) is not { } there)
                {
                    if (!part.AtOnce) Say($"{end.Name} is on no ground that characters walk on, so nobody gets there.");
                    continue;
                }
                if (part.Does == DayDoes.Walks)
                {
                    if (Leaves(ground, part.Rail!) is { } off) Say($"{part.Rail!.Name} leaves the ground that characters walk on, by {Metres(off.Far)} at its point {off.Point + 1}.");
                }
                // (one that skips the walk may be up on a bed, a chair or a roof)
                else if (part.AtOnce) continue;
                else if (there.Off > Beside) Say($"{end.Name} is {Metres(there.Off)} beside the ground that characters walk on, so one stops short of it.", Numbers(there.Ground));
                else if (Math.Abs(there.Below) > Height)
                    Say($"{end.Name} is {Metres(Math.Abs(there.Below))} {(there.Below > 0 ? "above" : "below")} the ground.", Numbers(there.Ground));
                var from = order.Count > 1 ? End(order[(at + order.Count - 1) % order.Count].Part) : ("where it is placed", stands);
                if (from is not { } start || ground.At(Spot(start.At)) is not { } first) continue;
                string way = $"from {start.Name} to {end.Name}";
                if (ground.Between(first, there) is not { } found) Say($"No way leads {way} over the ground that characters walk on. (They take no ladder and no jump.)");
                else if (found.Room < MapNavigation.Person)
                    Say(string.Create(CultureInfo.InvariantCulture, $"The way {way} is narrow at ({found.Narrowest.X:0.#}, {found.Narrowest.Z:0.#}). Characters have got through such a place, and also stuck at one: look at it in the game."), serious: false);
            }
        }
        return hints;
    }

    /// <summary>Where a part takes the character: its place, or the beginning of its rail.</summary>
    static (string Name, float[] At)? End(DayPart part) => part.Does == DayDoes.Walks
        ? part.Rail is { Points.Count: > 0 } rail ? (rail.Name, rail.Points[0].Position) : null
        : part.Spot is { } spot ? (spot.Name, spot.Position) : null;

    static (int Point, double Far)? Leaves(MapNavigation ground, DayRail rail)
    {
        var far = rail.Points.Select((point, at) => (at, Far: ground.At(Spot(point.Position)) is { } there ? Math.Abs(there.Below) > Height ? Math.Max(there.Off, Math.Abs(there.Below)) : there.Off : 4)).MaxBy(item => item.Far);
        return far.Far > Height ? far : null;
    }

    static Vec3 Spot(float[] at) => new(at[0], at[1], at[2]);
    static float[] Numbers(Vec3 at) => [(float)at.X, (float)at.Y, (float)at.Z];
    static double Far(float[] a, float[] b) => Math.Sqrt(a.Zip(b).Sum(pair => (pair.First - pair.Second) * (double)(pair.First - pair.Second)));
    static string Metres(double far) => string.Create(CultureInfo.InvariantCulture, $"{far:0.0} m");
}
