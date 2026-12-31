using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Import.Tests;

/// <summary>The author's sounds as the game's: the 4-bit samples, the file, and the copy of its header in the archives.</summary>
[Trait("Area", "Audio")]
public sealed class StreamFileTests
{
    static OwnSound Tones(int rate, int samples, int? loop, params double[] hertz) =>
        new([.. hertz.Select(tone => Enumerable.Range(0, samples).Select(i => (float)SyntheticSounds.Wave(i, tone, rate: rate)).ToArray())], rate, loop);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AFileSoundsLikeWhatItIsMadeOf(int channels)
    {
        // Two tones and some noise, which is what costs the most.
        var random = new Random(7);
        var made = Enumerable.Range(0, channels).Select(c => SyntheticSounds.Tone(48000, 300 + 170 * c, 0.4)
            .Zip(SyntheticSounds.Tone(48000, 2900, 0.1), (one, two) => (short)(one + two + random.Next(-60, 60))).ToArray()).ToArray();
        byte[] file = StreamFile.Make(made, null);
        var header = StreamFile.Read(file);
        Assert.Equal((1, channels, 48000, 48000, (int?)null, (string?)null), (header.Kind, header.Channels, header.Rate, header.Samples, header.LoopStart, header.NotReplaced));
        // The game's files begin their samples at these places, and end with the last of them.
        Assert.Equal(channels == 1 ? 0x80 : 0xC0, BitConverter.ToInt32(file, 0x10 + 0x30));
        Assert.Equal(48000 / 14 * 8 + 1 + (48000 % 14 + 1) / 2, DspAdpcm.Size(48000));
        var played = SyntheticSounds.Played(file);
        for (int c = 0; c < channels; c++) Assert.InRange(SyntheticSounds.Decibels(made[c], played[c]), 40, double.PositiveInfinity);
    }

    [Fact]
    public void SilenceAndTheLoudestSoundsAreMadeToo()
    {
        Assert.All(SyntheticSounds.Played(StreamFile.Make([new short[1000]], null))[0], sample => Assert.Equal(0, sample));
        // (a square wave as loud as can be, which no two factors tell)
        var square = Enumerable.Range(0, 5000).Select(i => i / 50 % 2 == 0 ? short.MaxValue : short.MinValue).ToArray();
        Assert.InRange(SyntheticSounds.Decibels(square, SyntheticSounds.Played(StreamFile.Make([square], null))[0]), 15, double.PositiveInfinity);
    }

    [Fact]
    public void ALoopGoesOnWithWhatThePlayerHadThere()
    {
        var made = SyntheticSounds.Tone(14 * 700, 440);
        byte[] file = StreamFile.Make([made], 14 * 200);
        var played = SyntheticSounds.Played(file)[0];
        Assert.Equal(14 * 200, StreamFile.Read(file).LoopStart);
        Assert.Equal((played[14 * 200 - 1], played[14 * 200 - 2]), (BitConverter.ToInt16(file, 0x10 + 0x46), BitConverter.ToInt16(file, 0x10 + 0x48)));
        Assert.Equal(file[0x80 + 200 * 8], file[0x10 + 0x44]);
        Assert.Throws<ArgumentException>(() => StreamFile.Make([made], 15));
    }

    [Fact]
    public void ASoundIsFitToTheGames()
    {
        // 44.1 kHz and a loop in the middle: the same tones at 48 kHz, with a little silence before them.
        var (channels, loop) = Tones(44100, 44100, 10000, 440, 660).Fit(2);
        int before = loop!.Value - (int)Math.Round(10000 * 48000 / 44100.0);
        Assert.Equal(0, loop.Value % 14);
        Assert.InRange(before, 0, 13);
        Assert.Equal(48000 + before, channels[0].Length);
        for (int c = 0; c < 2; c++)
            Assert.InRange(SyntheticSounds.Decibels(SyntheticSounds.Tone(47000, 440 + 220 * c)[500..], channels[c][(before + 500)..(before + 47000)]), 70, double.PositiveInfinity);

        // One channel to both sides, and two to one.
        var both = Tones(48000, 20000, null, 440).Fit(2);
        Assert.Equal(both.Channels[0], both.Channels[1]);
        Assert.Null(both.Loop);
        var one = Tones(48000, 20000, null, 440, 440).Fit(1).Channels;
        Assert.InRange(SyntheticSounds.Decibels(both.Channels[0], Assert.Single(one)), 80, double.PositiveInfinity);

        // A short one is made as long as what the game keeps at hand: with silence, or by going round more often.
        Assert.Equal(OwnSound.Least, Tones(48000, 5000, null, 440).Fit(1).Channels[0].Length);
        var (round, back) = Tones(48000, 5000, 2000, 440).Fit(1);
        Assert.InRange(round[0].Length, OwnSound.Least, OwnSound.Least + 3000);
        Assert.Equal(round[0][back!.Value..(back.Value + 2000)], round[0][(back.Value + 3000)..(back.Value + 5000)]);
        Assert.Throws<ImportException>(() => new OwnSound([[]], 48000).Fit(1));
    }

    [Fact]
    public void TheArchiveKnowsTheNewSoundAndNothingElseChanges()
    {
        byte[] first = SyntheticSounds.Stream(hertz: 200), second = SyntheticSounds.Stream(hertz: 330), third = SyntheticSounds.Stream(channels: 1, loops: false);
        byte[] archive = SyntheticSounds.Archive(("Song_A", first, 0), ("Song_B", second, 14336), ("Song_C", third, 0));
        var before = (byte[])archive.Clone();
        Assert.Equal([("Song_A", 0, StreamFile.Read(first).Crc), ("Song_B", 14336, StreamFile.Read(second).Crc), ("Song_C", 0, StreamFile.Read(third).Crc)],
            new SoundArchive(archive).Entries.Select(entry => (entry.Name, entry.Held, entry.Crc)));

        var (samples, loop) = Tones(44100, 60000, 3000, 500, 800).Fit(2);
        byte[] mine = StreamFile.Make(samples, loop);
        var entries = new SoundArchive(archive).Entries;
        // By the old header it is static, which is what is heard when the archive is left as it is.
        Assert.InRange(SyntheticSounds.Decibels(samples[0][..19200], SyntheticSounds.Played(SyntheticSounds.ByArchive(mine, archive, "Song_A"))[0]), double.NegativeInfinity, 5);
        SoundArchive.Put(archive, entries[0], mine);
        SoundArchive.Put(archive, entries[1], mine);

        Assert.Equal(archive.Length, before.Length);
        foreach (string name in new[] { "Song_A", "Song_B" })
        {
            var played = SyntheticSounds.Played(SyntheticSounds.ByArchive(mine, archive, name));
            var own = SyntheticSounds.Played(mine);
            for (int c = 0; c < 2; c++)
            {
                Assert.Equal(own[c], played[c]);
                Assert.InRange(SyntheticSounds.Decibels(samples[c], played[c]), 35, double.PositiveInfinity);
            }
        }
        // How many samples it holds and where stay, and what it holds is the new sound's start.
        Assert.Equal([0, 14336, 0], new SoundArchive(archive).Entries.Select(entry => entry.Held));
        int at = entries[1].At, place = BitConverter.ToInt32(archive, at + 0x10 + 0x4C + 0x34);
        Assert.Equal(BitConverter.ToInt32(before, at + 0x10 + 0x4C + 0x34), place);
        Assert.Equal(mine.AsSpan(BitConverter.ToInt32(mine, 0x10 + 0x4C + 0x30), DspAdpcm.Size(14336)).ToArray(), archive.AsSpan(at + place, DspAdpcm.Size(14336)).ToArray());
        Assert.Equal(before[entries[2].At..], archive[entries[2].At..]);

        Assert.Throws<ImportException>(() => SoundArchive.Put(archive, entries[2], mine));
        Assert.Throws<ImportException>(() => SoundArchive.Put(archive, entries[1], StreamFile.Make([new short[100], new short[100]], null)));
        Assert.Throws<ImportException>(() => new SoundArchive(mine));
        Assert.Throws<ImportException>(() => new SoundArchive(archive[..0x20]));
    }

    [Fact]
    public void WhatIsNotReplacedSaysWhy()
    {
        byte[] file = SyntheticSounds.Stream();
        file[0x0E] = 4;
        Assert.Contains("4 channels", StreamFile.Read(file).NotReplaced);
        file[0x0E] = 2;
        file[0x10] = 2;
        Assert.Contains("Opus", StreamFile.Read(file).NotReplaced);
    }
}
