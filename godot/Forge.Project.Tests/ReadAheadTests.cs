using System.Diagnostics;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Maps")]
public sealed class ReadAheadTests
{
    const string Map = "res://maps/shared/Temple.tscn";
    const string Model = "res://models/Pot/Pot.tscn";
    const string Mesh = "res://models/Pot/meshes/Pot_lod0.res";
    const string Texture = "res://textures/Clay.res";

    [Fact]
    public void ReadsEachFileOnceAfterTheOnesItNeeds()
    {
        var files = new Files
        {
            Graph = { [Map] = [Model, Texture], [Model] = [Mesh], [Mesh] = [Texture] },
        };
        var read = new ReadAhead(files);

        read.Start(Map);
        Assert.Equal(MapRead.Done, files.Finish(read));

        Assert.Equal([Texture, Mesh, Model, Map], files.Requested);
        Assert.Equal(files.Requested.Order(), files.Held.Order());
        Assert.Equal(4, read.Count);
        Assert.True(read.Hold());
        read.Release();
        Assert.Empty(files.Held);
        Assert.Equal(0, read.Count);
    }

    /// <summary>No loading thread then has to wait for a file another one reads.</summary>
    [Fact]
    public void AsksForAFileOnlyOnceAllItNeedsIsRead()
    {
        var files = new Files
        {
            Graph = { [Map] = [Model], [Model] = [Mesh, Texture, Mesh], [Mesh] = [Texture] }, Reads = false,
        };
        var read = new ReadAhead(files);
        read.Start(Map);

        foreach (var (done, next) in new[] { ((string?)null, Texture), (Texture, Mesh), (Mesh, Model), (Model, Map) })
        {
            if (done is not null) files.Done.Add(done);
            Until(() => read.Poll(out _) == MapRead.Running && files.Requested.Contains(next));
            for (int i = 0; i < 3; i++) read.Poll(out _);
            Assert.Equal(next, files.Requested[^1]);
        }
        Assert.Equal([Texture, Mesh, Model, Map], files.Requested);
        files.Done.Add(Map);
        Assert.Equal(MapRead.Done, files.Finish(read));
    }

    [Fact]
    public void ReadsFilesThatNeedEachOther()
    {
        var files = new Files { Graph = { [Map] = [Model], [Model] = [Mesh], [Mesh] = [Model, Map] } };
        var read = new ReadAhead(files);

        read.Start(Map);
        Assert.Equal(MapRead.Done, files.Finish(read));

        Assert.Equal([Mesh, Model, Map], files.Requested);
    }

    [Fact]
    public void AsksForNoMoreThanItsShareAtOnce()
    {
        string[] leaves = Enumerable.Range(0, ReadAhead.AtOnce + 100).Select(i => $"res://textures/{i}.res").ToArray();
        var files = new Files { Graph = { [Map] = leaves }, Reads = false };
        var read = new ReadAhead(files);
        read.Start(Map);

        // Every file is listed, and nothing finishes.
        Until(() => read.Poll(out _) == MapRead.Running && files.Requested.Count == ReadAhead.AtOnce);
        Assert.Equal(MapRead.Running, read.Poll(out _));
        Assert.Equal(ReadAhead.AtOnce, files.Requested.Count);

        files.Done.UnionWith(leaves.Take(10));
        float progress = 0;
        Until(() => read.Poll(out progress) == MapRead.Running && progress > 0);
        Assert.Equal(ReadAhead.AtOnce + 10, files.Requested.Count);
        Assert.Equal(10f / (leaves.Length + 1), progress);

        files.Reads = true;
        Assert.Equal(MapRead.Done, files.Finish(read));
        Assert.Equal(leaves.Length + 1, files.Held.Count);
        Assert.Equal(ReadAhead.AtOnce, files.Most);
    }

    [Theory]
    [InlineData("request")]
    [InlineData("read")]
    [InlineData("take")]
    public void FailsWhenAFileCannotBeReadAndTakesWhatItAskedFor(string failing)
    {
        var files = new Files { Graph = { [Map] = [Mesh, Texture] } };
        if (failing == "request") files.Refused.Add(Texture);
        if (failing == "read") files.Broken.Add(Texture);
        if (failing == "take") files.Empty.Add(Texture);
        var read = new ReadAhead(files);

        read.Start(Map);
        Assert.Equal(MapRead.Failed, files.Finish(read));
        Assert.False(read.Hold());
        // A request that is never taken would keep its resources until Godot quits.
        Assert.Equal(files.Requested.Where(file => !files.Refused.Contains(file)).Order(), files.Taken.Order());
        read.Release();
        Assert.Empty(files.Held);
    }

    [Fact]
    public void FailsWhenTheFilesCannotBeListed()
    {
        var files = new Files { Needing = _ => throw new InvalidOperationException("unreadable") };
        var read = new ReadAhead(files);
        read.Start(Map);
        Assert.Equal(MapRead.Failed, files.Finish(read));
        Assert.False(read.Hold());
        Assert.Empty(files.Requested);
    }

    [Fact]
    public void HoldingStopsAskingAndTakesWhatIsOnItsWay()
    {
        var files = new Files { Graph = { [Map] = [Mesh, Texture] }, Reads = false };
        var read = new ReadAhead(files);
        read.Start(Map);
        Until(() => read.Poll(out _) == MapRead.Running && files.Requested.Count == 2);
        files.Done.Add(Mesh);

        Assert.True(read.Hold());

        // The map itself waited for both, and is left to the editor.
        Assert.Equal([Mesh, Texture], files.Held.Order());
        Assert.Equal(2, files.Requested.Count);
        read.Release();
        Assert.Empty(files.Held);
    }

    [Fact]
    public async Task LettingGoWaitsForTheListingAndReadsNothingMore()
    {
        using var listing = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        var files = new Files();
        files.Needing = file =>
        {
            if (file != Map) return [];
            listing.Set();
            go.Wait(TimeSpan.FromSeconds(10));
            return [Mesh, Texture];
        };
        var read = new ReadAhead(files);
        read.Start(Map);
        Assert.True(listing.Wait(TimeSpan.FromSeconds(10)));

        var releasing = Task.Run(read.Release);
        Assert.NotSame(releasing, await Task.WhenAny(releasing, Task.Delay(100)));
        go.Set();

        await releasing.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Empty(files.Requested);
        // And it reads again afterwards.
        files.Needing = null;
        read.Start(Map);
        Assert.Equal(MapRead.Done, files.Finish(read));
        Assert.Equal([Map], files.Requested);
    }

    static void Until(Func<bool> met)
    {
        var clock = Stopwatch.StartNew();
        while (!met())
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "The read did not get that far.");
            Thread.Sleep(1);
        }
    }

    sealed class Files : IFileLoader
    {
        public readonly Dictionary<string, string[]> Graph = [];
        public Func<string, string[]>? Needing;
        public readonly List<string> Requested = [], Taken = [], Held = [];
        public readonly HashSet<string> Done = [], Refused = [], Broken = [], Empty = [];
        /// <summary>Every request finishes at once. Otherwise only those in <see cref="Done"/>.</summary>
        public bool Reads = true;
        public int Most;

        public IEnumerable<string> Needs(string file) => Needing?.Invoke(file) ?? Graph.GetValueOrDefault(file, []);

        public bool Request(string file)
        {
            if (Refused.Contains(file)) return false;
            Requested.Add(file);
            Most = Math.Max(Most, Requested.Count - Taken.Count);
            return true;
        }

        public MapRead Poll(string file) => Broken.Contains(file) ? MapRead.Failed
            : Reads || Done.Contains(file) ? MapRead.Done : MapRead.Running;

        public bool Take(string file)
        {
            Taken.Add(file);
            // The engine can answer a failed read with an empty value that looks like any other, so a broken file is
            // known by its state alone.
            if (Empty.Contains(file)) return false;
            Held.Add(file);
            return true;
        }

        public void Release() => Held.Clear();

        public MapRead Finish(ReadAhead read)
        {
            var state = MapRead.Running;
            Until(() => (state = read.Poll(out _)) != MapRead.Running);
            return state;
        }
    }
}
