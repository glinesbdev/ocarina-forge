using Xunit;
using OcarinaForge.Import;

namespace OcarinaForge.Import.Tests;

public class CameraFileTests
{
    static readonly float[] Values = [0.1f, 1000, 1.5f, 0.7f, 1, 2, 3, 0.1f, 0.2f, 0, 0];

    static byte[] File(bool holds = false) => SyntheticCamera.Write(holds,
        new SyntheticCamera.Shot("C01-0", 120, false, Values,
        [
            new(CameraChannel.X, 16, [new(0, 1, 0), new(60, 5, 0.1f), new(120, 9, 0)]),
            new(CameraChannel.LookY, 8, [new(0, -1, 0), new(120, 1, 0)]),
            new(CameraChannel.Z, 32, [new(0, 3, 0.5f), new(30.5f, 4, 0)]),
        ]),
        new SyntheticCamera.Shot("C02-0", 50, true, Values, []),
        // (enough keys for a patch to find them in the game's file)
        new SyntheticCamera.Shot("C03-0", 200, false, Values, [new(CameraChannel.Y, 16, [.. Enumerable.Range(0, 100).Select(i => new CurveKey(2 * i, MathF.Sin(i * 0.7f), MathF.Cos(i * 1.3f) * 0.1f))])]));

    [Fact]
    public void AShotIsItsValuesAndItsCurves()
    {
        var shots = CameraFile.Read(File());
        Assert.Equal(["C01-0", "C02-0", "C03-0"], shots.Select(shot => shot.Name));
        Assert.Equal([120, 50, 200], shots.Select(shot => shot.Frames));
        Assert.Equal([false, true, false], shots.Select(shot => shot.Aims));
        Assert.Equal(0.7f, Assert.Single(shots[0].Of(CameraChannel.Angle)).Value);
        Assert.Equal([0, 60, 120], shots[0].Of(CameraChannel.X).Select(key => key.Frame));
        Assert.Equal(5, shots[0].At(CameraChannel.X, 60), 3);
        // Half way between the first two keys, whose slopes are 0 and 0.1 a frame: 3 less an eighth of 60 frames of it.
        Assert.Equal(3 - 0.1 * 60 / 8, shots[0].At(CameraChannel.X, 30), 3);
        Assert.Equal(4, shots[0].At(CameraChannel.Z, 99), 3);
        Assert.Equal(2, shots[0].At(CameraChannel.Y, 99), 3);
    }

    [Fact]
    public void AChangedKeyIsWrittenWhereItWas()
    {
        byte[] file = File();
        var keys = CameraFile.Read(file)[2].Of(CameraChannel.Y).ToList();
        keys[40] = keys[40] with { Value = 0.25f };
        byte[] made = Written(file, ("C03-0", CameraChannel.Y), keys);
        Assert.Equal(file.Length, made.Length);
        Assert.InRange(file.Zip(made).Count(pair => pair.First != pair.Second), 1, 2);
        var read = CameraFile.Read(made)[2].Of(CameraChannel.Y);
        Assert.Equal(0.25, read[40].Value, 4);
        Assert.Equal(keys.Where((_, i) => i != 40), read.Where((_, i) => i != 40));
    }

    [Fact]
    public void AnAddedKeyLeavesTheOthersTheGamesBytes()
    {
        byte[] file = File();
        var keys = CameraFile.Read(file)[2].Of(CameraChannel.Y).ToList();
        keys.Insert(41, new CurveKey(81, 0.5f, 0));
        byte[] made = Written(file, ("C03-0", CameraChannel.Y), keys);
        var read = CameraFile.Read(made)[2].Of(CameraChannel.Y);
        Assert.Equal(101, read.Count);
        Assert.Equal(keys.Where((_, i) => i != 41), read.Where((_, i) => i != 41));
        // The mod's patch has the new key, the few bytes about it and the pointers, not the hundred keys of the game.
        byte[] patch = LsPatch.Make(file, made);
        Assert.Equal(made, LsPatch.Apply(file, patch));
        Assert.True(patch.Length < 420, $"{patch.Length} bytes");
    }

    [Theory]
    [InlineData(CameraChannel.X, 40f)] // beyond what its 16 bits reach
    [InlineData(CameraChannel.LookY, 0.5001f)] // finer than its 8 bits are
    [InlineData(CameraChannel.Z, -7f)]
    [InlineData(CameraChannel.Angle, 0.4f)] // it had no curve
    public void AKeyTheGamesCurveHasNoRoomForIsKeptToo(CameraChannel channel, float value)
    {
        byte[] file = File();
        List<CurveKey> keys = [new(0, value, 0.01f), new(47.5f, 0.3f, 0), new(119, value, -0.01f)];
        var read = CameraFile.Read(Written(file, ("C01-0", channel), keys))[0];
        var least = CameraFile.Least(channel, aims: false);
        foreach (var (key, now) in keys.Zip(read.Of(channel)))
        {
            Assert.Equal(key.Frame, now.Frame, 0.02);
            Assert.Equal(key.Value, now.Value, least);
        }
        Assert.Equal(3, read.Of(channel).Count);
    }

    [Fact]
    public void WhatHoldsStillIsOneValue()
    {
        byte[] file = File();
        byte[] made = Written(file, ("C02-0", CameraChannel.Angle), [new(0, 0.3f, 0)]);
        Assert.Equal(file.Length, made.Length);
        Assert.Equal(0.3f, Assert.Single(CameraFile.Read(made)[1].Of(CameraChannel.Angle)).Value);
        // One that had a curve keeps one, that does not move.
        var still = CameraFile.Read(Written(file, ("C01-0", CameraChannel.X), [new(0, 2.5f, 0)]))[0];
        Assert.All([0.0, 33, 120], frame => Assert.Equal(2.5, still.At(CameraChannel.X, frame), 0.001));
    }

    [Fact]
    public void AShotWithoutCurvesGetsThem()
    {
        byte[] file = File();
        byte[] made = CameraFile.Write(file, new Dictionary<(string, CameraChannel), IReadOnlyList<CurveKey>>
        {
            [("C02-0", CameraChannel.X)] = [new(0, 1, 0), new(50, 2, 0)], [("C02-0", CameraChannel.Lean)] = [new(0, 0, 0), new(50, 1, 0)],
        });
        Known(made);
        var shots = CameraFile.Read(made);
        Assert.Equal(1.5, shots[1].At(CameraChannel.X, 25), 3);
        Assert.Equal(0.5, shots[1].At(CameraChannel.Lean, 25), 3);
        Assert.Equal(CameraFile.Read(file)[0].Keys, shots[0].Keys);
    }

    [Fact]
    public void AFileItHoldsStaysWhereItIs()
    {
        byte[] file = File(holds: true);
        int held = BitConverter.ToInt32(file, 0xB8);
        byte[] made = Written(file, ("C02-0", CameraChannel.Angle), [new(0, 0.5f, 0), new(50, 1, 0)]);
        Assert.Equal(held, BitConverter.ToInt32(made, 0xB8));
        Assert.Equal(1, CameraFile.Read(made)[1].At(CameraChannel.Angle, 50), 4);
        Assert.Empty(CameraFile.Read(SyntheticCamera.Write(holds: true)));
    }

    [Fact]
    public void ACornerIsTwoKeysOnOneFrame()
    {
        CurveKey[] keys = [new(0, 0, 0), new(20, 1, 0.1f), new(20, 1, -0.2f), new(40, 0, 0)];
        byte[] file = SyntheticCamera.Write(new SyntheticCamera.Shot("C01-0", 40, false, Values, [new(CameraChannel.X, 16, keys)]));
        var read = CameraFile.Read(file)[0].Of(CameraChannel.X).ToList();
        Assert.Equal([0, 20, 20, 40], read.Select(key => key.Frame));
        Assert.Equal(1, CameraShot.At(read, 20), 3);
        read[3] = read[3] with { Value = 0.5f };
        byte[] made = Written(file, ("C01-0", CameraChannel.X), read);
        Assert.Equal(file.Length, made.Length);
        Assert.Equal(read.Take(3), CameraFile.Read(made)[0].Of(CameraChannel.X).Take(3));
    }

    [Fact]
    public void ALongShotsFramesFit()
    {
        byte[] file = File();
        var read = CameraFile.Read(Written(file, ("C02-0", CameraChannel.X), [new(0, 1, 0), new(5000, 2, 0)]))[1];
        Assert.Equal(5000, read.Of(CameraChannel.X)[1].Frame);
    }

    [Fact]
    public void WhatIsNoCameraFileIsRefused()
    {
        Assert.Throws<ImportException>(() => CameraFile.Read(new byte[400]));
        Assert.Throws<ImportException>(() => Written(File(), ("C09-0", CameraChannel.X), [new(0, 1, 0)]));
        Assert.Throws<ImportException>(() => Written(File(), ("C01-0", CameraChannel.X), [new(0, float.NaN, 0)]));
    }

    static byte[] Written(byte[] file, (string, CameraChannel) of, IReadOnlyList<CurveKey> keys)
    {
        byte[] made = CameraFile.Write(file, new Dictionary<(string, CameraChannel), IReadOnlyList<CurveKey>> { [of] = keys });
        Known(made);
        return made;
    }

    /// <summary>The game moves the pointers its relocation table names, so it has to name every one that is used.</summary>
    static void Known(byte[] file)
    {
        long I64(int at) => BitConverter.ToInt64(file, at);
        int I32(int at) => BitConverter.ToInt32(file, at);
        int table = I32(0x18), sections = I32(table + 8);
        Assert.Equal(file.Length, I32(0x1C));
        Assert.Equal(table, I32(table + 4));
        int entries = table + 16 + 24 * sections, count = 0, end = 0;
        for (int i = 0; i < sections; i++)
        {
            int section = table + 16 + 24 * i;
            Assert.Equal(count, I32(section + 16));
            count += I32(section + 20);
            end = Math.Max(end, I32(section + 8) + I32(section + 12));
        }
        Assert.Equal(file.Length, entries + 8 * count);
        Assert.InRange(end, table - 7, table);
        var known = new HashSet<int>();
        for (int i = 0; i < count; i++)
        {
            int entry = entries + 8 * i, structs = BitConverter.ToUInt16(file, entry + 4);
            for (int s = 0; s < structs; s++)
                for (int o = 0; o < file[entry + 6]; o++) known.Add(I32(entry) + 8 * (s * (file[entry + 6] + file[entry + 7]) + o));
        }
        if (I64(0xB8) != 0) Assert.Contains(0xB8, known);
        for (int scene = 0xF0; file[scene] == 'F' && file[scene + 1] == 'S'; scene += 0x60)
        {
            int camera = (int)I64(scene + 0x18), curves = (int)I64(camera + 0x10);
            List<int> used = [scene + 8, scene + 0x18, camera + 8, camera + 0x18];
            if (curves != 0) used.Add(camera + 0x10);
            for (int c = 0; c < file[camera + 0x3A]; c++) used.AddRange([curves + 48 * c, curves + 48 * c + 8]);
            Assert.All(used, at => Assert.Contains(at, known));
        }
    }
}
