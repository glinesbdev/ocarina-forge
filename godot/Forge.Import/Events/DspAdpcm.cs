namespace OcarinaForge.Import;

/// <summary>One channel of a sound in the 4-bit kind the game's sound files have.</summary>
/// <param name="Factors">Eight pairs of factors, in 2048ths: how much of the sample before, and of the one before that, the next is told from.</param>
/// <param name="Data">Frames of 8 bytes for 14 samples; the last is cut off behind its last sample.</param>
/// <param name="LoopFrame">The first byte of the frame the loop starts at (the sound's first when it has none).</param>
/// <param name="LoopOne">The sample before the loop's start, as a player makes it from the frames; 0 without a loop.</param>
/// <param name="LoopTwo">The one before that.</param>
public sealed record DspChannel(short[] Factors, byte[] Data, byte LoopFrame, short LoopOne, short LoopTwo);

/// <summary>
/// Makes the 4-bit sound (DSP ADPCM) the game's music is kept in, from the layout alone (<c>docs/formats/sounds.md</c>).
/// <see cref="SoundWave.Decode"/> is the way back.
/// <para>
/// Each sample is told from the two before it by one of eight pairs of factors, and what is left is kept in 4 bits times a
/// power of two that 14 samples share. So the work is to find eight pairs that suit the whole sound, and for each 14
/// samples the pair and the power that come closest.
/// </para>
/// </summary>
public static class DspAdpcm
{
    public const int FrameBytes = 8, FrameSamples = 14;
    const int Pairs = 8, One = 2048, MostScale = 12;

    /// <summary>How many frames the factors are looked for in: enough for any sound, and as quick for a long one.</summary>
    const int Looked = 16384;

    /// <summary>The bytes a channel of so many samples takes.</summary>
    public static int Size(int samples) => samples / FrameSamples * FrameBytes + (samples % FrameSamples is > 0 and int left ? 1 + (left + 1) / 2 : 0);

    /// <param name="loop">The sample a loop goes back to, at the start of a frame, or null.</param>
    public static DspChannel Encode(short[] samples, int? loop, CancellationToken stop = default)
    {
        if (loop is { } start && (start < 0 || start >= samples.Length || start % FrameSamples != 0))
            throw new ArgumentException("A loop starts at a whole frame of the sound.", nameof(loop));
        short[] factors = Factors(samples, stop);
        int size = Size(samples.Length), frames = (samples.Length + FrameSamples - 1) / FrameSamples;
        var data = new byte[frames * FrameBytes];
        int one = 0, two = 0;
        short loopOne = 0, loopTwo = 0;
        Span<int> tried = stackalloc int[FrameSamples], best = stackalloc int[FrameSamples];
        for (int frame = 0; frame < frames; frame++)
        {
            if ((frame & 1023) == 0) stop.ThrowIfCancellationRequested();
            int at = frame * FrameSamples, count = Math.Min(FrameSamples, samples.Length - at);
            if (at == loop) (loopOne, loopTwo) = ((short)one, (short)two);
            var wanted = samples.AsSpan(at, count);
            long least = long.MaxValue;
            int pair = 0, scale = 0, nextOne = 0, nextTwo = 0;
            for (int p = 0; p < Pairs && least > 0; p++)
            {
                int first = factors[2 * p], second = factors[2 * p + 1];
                for (int s = FirstScale(wanted, first, second, one, two); s <= MostScale; s++)
                {
                    long off = Try(wanted, first, second, s, one, two, least, tried, out int endOne, out int endTwo, out bool cut);
                    if (off < least)
                    {
                        (least, pair, scale, nextOne, nextTwo) = (off, p, s, endOne, endTwo);
                        tried.CopyTo(best);
                    }
                    // A larger power only helps a frame whose steps did not fit in 4 bits.
                    if (!cut) break;
                }
            }
            int to = frame * FrameBytes;
            data[to] = (byte)(pair << 4 | scale);
            for (int i = 0; i < count; i++) data[to + 1 + i / 2] |= (byte)((best[i] & 15) << (i % 2 == 0 ? 4 : 0));
            (one, two) = (nextOne, nextTwo);
        }
        return new DspChannel(factors, data[..size], data.Length > 0 ? data[(loop ?? 0) / FrameSamples * FrameBytes] : (byte)0, loopOne, loopTwo);
    }

    /// <summary>The smallest power of two whose 4 bits may reach what is left of a frame's samples, told from the samples themselves.</summary>
    static int FirstScale(ReadOnlySpan<short> wanted, int first, int second, int one, int two)
    {
        int most = 0;
        foreach (short value in wanted)
        {
            int left = value - (first * one + second * two >> 11);
            // (4 bits go to 7, and to -8)
            most = Math.Max(most, left < 0 ? -left * 7 / 8 : left);
            (two, one) = (one, value);
        }
        int scale = 0;
        while (scale < MostScale && 7 << scale < most) scale++;
        // One less may still come closer, as the steps are finer and each sample makes up for the one before.
        return Math.Max(0, scale - 1);
    }

    /// <summary>Makes one frame, and returns how far it is off (the squares together). Gives up past <paramref name="least"/>.</summary>
    static long Try(ReadOnlySpan<short> wanted, int first, int second, int scale, int one, int two, long least, Span<int> steps, out int endOne, out int endTwo, out bool cut)
    {
        long off = 0;
        int unit = One << scale;
        cut = false;
        for (int i = 0; i < wanted.Length; i++)
        {
            int told = first * one + second * two;
            // (the player adds 1024 and drops 11 bits, which rounds)
            int left = wanted[i] * One - told;
            int step = (left >= 0 ? left + unit / 2 : left - unit / 2) / unit;
            if (step is > 7 or < -8) { cut = true; step = Math.Clamp(step, -8, 7); }
            int value = Math.Clamp(step * unit + told + One / 2 >> 11, short.MinValue, short.MaxValue);
            steps[i] = step;
            long wrong = wanted[i] - value;
            off += wrong * wrong;
            if (off >= least) { (endOne, endTwo) = (0, 0); return long.MaxValue; }
            (two, one) = (one, value);
        }
        (endOne, endTwo) = (one, two);
        return off;
    }

    /// <summary>What a frame's samples have to do with those before them: all the best factors follow from.</summary>
    readonly record struct Sums(double Own, double WithOne, double WithTwo, double OneOne, double OneTwo, double TwoTwo)
    {
        /// <summary>How much is left of the frame when it is told by these factors.</summary>
        public double Left(double first, double second) =>
            Own - 2 * (first * WithOne + second * WithTwo) + first * first * OneOne + 2 * first * second * OneTwo + second * second * TwoTwo;

        public Sums Plus(Sums other, double weight) => new(Own + weight * other.Own, WithOne + weight * other.WithOne, WithTwo + weight * other.WithTwo,
            OneOne + weight * other.OneOne, OneTwo + weight * other.OneTwo, TwoTwo + weight * other.TwoTwo);

        /// <summary>The two factors that leave the least.</summary>
        public (double First, double Second) Best()
        {
            double even = OneOne * TwoTwo - OneTwo * OneTwo;
            if (even > 1e-9 * OneOne * TwoTwo) return ((WithOne * TwoTwo - WithTwo * OneTwo) / even, (WithTwo * OneOne - WithOne * OneTwo) / even);
            return OneOne > 0 ? (WithOne / OneOne, 0) : (0, 0);
        }
    }

    /// <summary>
    /// The eight pairs: frames that are best told by like factors go together, and each group's pair is the one that
    /// leaves the least of it. It begins with one group, which is split in two three times.
    /// </summary>
    static short[] Factors(short[] samples, CancellationToken stop)
    {
        int frames = samples.Length / FrameSamples, step = Math.Max(1, frames / Looked);
        var sums = new List<Sums>();
        for (int frame = 0; frame < frames; frame += step)
        {
            double own = 0, withOne = 0, withTwo = 0, oneOne = 0, oneTwo = 0, twoTwo = 0;
            int at = frame * FrameSamples;
            for (int i = at; i < at + FrameSamples; i++)
            {
                double now = samples[i], one = i > 0 ? samples[i - 1] : 0, two = i > 1 ? samples[i - 2] : 0;
                own += now * now; withOne += now * one; withTwo += now * two;
                oneOne += one * one; oneTwo += one * two; twoTwo += two * two;
            }
            if (own > 0) sums.Add(new Sums(own, withOne, withTwo, oneOne, oneTwo, twoTwo));
        }
        var made = new short[2 * Pairs];
        if (sums.Count == 0) return made;
        // A loud frame is no more than a quiet one: what counts is how much of each is left.
        var weights = sums.Select(sum => { var (first, second) = sum.Best(); return 1 / (Math.Max(0, sum.Left(first, second)) + FrameSamples + sum.Own * 1e-6); }).ToArray();
        var groups = new (double First, double Second)[Pairs];
        var all = new Sums();
        for (int i = 0; i < weights.Length; i++) all = all.Plus(sums[i], weights[i]);
        groups[0] = all.Best();
        var held = new Sums[Pairs];
        var count = new int[Pairs];
        for (int used = 2; used <= Pairs; used *= 2)
        {
            for (int g = used / 2 - 1; g >= 0; g--)
                (groups[2 * g], groups[2 * g + 1]) = ((groups[g].First * 0.98, groups[g].Second * 0.98 - 0.02), (groups[g].First * 1.01, groups[g].Second * 1.01 + 0.02));
            for (int round = 0; round < (used == Pairs ? 24 : 8); round++)
            {
                stop.ThrowIfCancellationRequested();
                Array.Clear(held);
                Array.Clear(count);
                for (int i = 0; i < weights.Length; i++)
                {
                    int nearest = 0;
                    double least = double.MaxValue;
                    for (int g = 0; g < used; g++)
                        if (sums[i].Left(groups[g].First, groups[g].Second) is var left && left < least) (least, nearest) = (left, g);
                    held[nearest] = held[nearest].Plus(sums[i], weights[i]);
                    count[nearest]++;
                }
                for (int g = 0; g < used; g++) if (count[g] > 0) groups[g] = held[g].Best();
            }
        }
        for (int g = 0; g < Pairs; g++)
        {
            // (a pair past these limits would run away with what it is told from: no sound is told by one)
            made[2 * g] = (short)Math.Round(Math.Clamp(groups[g].First, -2, 2) * One);
            made[2 * g + 1] = (short)Math.Round(Math.Clamp(groups[g].Second, -1, 1) * One);
        }
        return made;
    }
}
