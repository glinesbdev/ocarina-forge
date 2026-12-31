namespace OcarinaForge.Import;

/// <summary>A sound of the author's as samples, from -1 to 1, before it is made into one of the game's (<see cref="StreamFile"/>).</summary>
/// <param name="Channels">One or more, as long as each other.</param>
/// <param name="LoopStart">The sample it goes back to at its end, or null when it ends there.</param>
public sealed record OwnSound(IReadOnlyList<float[]> Channels, int Rate, int? LoopStart = null)
{
    public int Samples => Channels.Count == 0 ? 0 : Channels[0].Length;
    public double Seconds => (double)Samples / Rate;

    /// <summary>
    /// The samples the game's archives hold of some short pieces, to begin at once (<see cref="SoundArchive"/>). A piece
    /// of the author's is never shorter.
    /// </summary>
    public const int Least = 14336;

    /// <summary>
    /// The same sound as the game's are: its samples a second, so many channels, a loop that starts at a whole frame, and
    /// no shorter than <see cref="Least"/>.
    /// </summary>
    public (short[][] Channels, int? Loop) Fit(int channels, CancellationToken stop = default)
    {
        if (Samples == 0) throw new ImportException("The sound is empty.");
        var mixed = Mixed(channels);
        // Both ways round to the nearest sample: a loop is then at most half of one off, which is not to be heard.
        int At(int sample) => (int)Math.Round((double)sample * StreamFile.Rate / Rate);
        int length = Math.Max(1, At(Samples));
        int? loop = LoopStart is { } start ? Math.Min(At(start), length - 1) : null;
        // A loop starts at a whole frame, so a little silence goes before the sound.
        int before = loop is { } from ? (DspAdpcm.FrameSamples - from % DspAdpcm.FrameSamples) % DspAdpcm.FrameSamples : 0;
        int all = before + length, round = loop is { } back ? length - back : 0;
        // A short loop goes round more often, and a short sound ends in silence.
        while (all < Least) all = loop is null ? Least : all + round;
        var made = new short[channels][];
        Parallel.For(0, channels, c =>
        {
            float[] at48 = Rate == StreamFile.Rate ? mixed[c] : Resample(mixed[c], length, stop);
            var channel = made[c] = new short[all];
            for (int i = before; i < all; i++)
            {
                int at = i - before;
                if (at >= length)
                {
                    if (loop is null) break;
                    at = loop.Value + (at - length) % round;
                }
                channel[i] = (short)Math.Clamp(MathF.Round(at48[at] * 32767), short.MinValue, short.MaxValue);
            }
        });
        return (made, loop + before);
    }

    /// <summary>As many channels as are wanted: one goes to all, and more than are wanted are mixed.</summary>
    float[][] Mixed(int channels)
    {
        if (Channels.Count == channels) return [.. Channels];
        if (Channels.Count == 1) return [.. Enumerable.Repeat(Channels[0], channels)];
        if (channels > 1) return [.. Channels.Take(channels)];
        var one = new float[Samples];
        foreach (var channel in Channels) for (int i = 0; i < one.Length; i++) one[i] += channel[i] / Channels.Count;
        return [one];
    }

    /// <summary>How many samples on each side a new one is told from, at the rate of the lower of the two.</summary>
    const int Reach = 24;

    /// <summary>
    /// The channel at the game's samples a second: each new sample is the sum of those around its place, weighted by a
    /// sinc in a Blackman window. What the lower rate cannot hold is left out.
    /// </summary>
    float[] Resample(float[] samples, int length, CancellationToken stop)
    {
        // The new samples' places between two old ones come round again after so many, so their weights are made once.
        int common = Divisor(Rate, StreamFile.Rate), up = StreamFile.Rate / common, down = Rate / common;
        double keep = Math.Min(1, (double)StreamFile.Rate / Rate) * 0.97;
        int reach = (int)Math.Ceiling(Reach / keep), wide = 2 * reach;
        var weights = new float[up][];
        for (int part = 0; part < up; part++)
        {
            var row = weights[part] = new float[wide];
            double sum = 0;
            for (int i = 0; i < wide; i++)
            {
                double off = i - reach + 1 - (double)part / up, x = Math.PI * off * keep, turn = Math.PI * off / reach;
                double weight = Math.Abs(off) >= reach ? 0 : (Math.Abs(x) < 1e-9 ? 1 : Math.Sin(x) / x) * (0.42 + 0.5 * Math.Cos(turn) + 0.08 * Math.Cos(2 * turn));
                row[i] = (float)weight;
                sum += weight;
            }
            for (int i = 0; i < wide; i++) row[i] = (float)(row[i] / sum);
        }
        // Behind the end of a loop comes its start, so that nothing clicks there.
        float Beyond(int at) => at < 0 ? 0 : at < samples.Length ? samples[at]
            : LoopStart is { } loop ? samples[loop + (at - samples.Length) % (samples.Length - loop)] : 0;
        var made = new float[length];
        for (int i = 0; i < length; i++)
        {
            if ((i & 65535) == 0) stop.ThrowIfCancellationRequested();
            long place = (long)i * down;
            int first = (int)(place / up) - reach + 1;
            float[] row = weights[(int)(place % up)];
            if (first >= 0 && first + wide <= samples.Length)
            {
                var sum = System.Numerics.Vector<float>.Zero;
                int step = System.Numerics.Vector<float>.Count, w = 0;
                for (; w + step <= wide; w += step) sum += new System.Numerics.Vector<float>(row, w) * new System.Numerics.Vector<float>(samples, first + w);
                float value = System.Numerics.Vector.Sum(sum);
                for (; w < wide; w++) value += row[w] * samples[first + w];
                made[i] = value;
            }
            else
                for (int w = 0; w < wide; w++) made[i] += row[w] * Beyond(first + w);
        }
        return made;
    }

    static int Divisor(int one, int other) => other == 0 ? one : Divisor(other, one % other);
}
