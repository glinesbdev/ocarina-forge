using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>SHA-256 of the importer version plus the raw bytes of each romfs file. A pack member hashes the archive.</summary>
public static class SourceHash
{
    public static string Of(DumpFolder dump, IEnumerable<string> sources, string? outputVersion = null)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Add(sha, ProjectPlan.ImporterVersion);
        if (outputVersion is not null) Add(sha, outputVersion);
        foreach (string source in sources.Where(item => item.Length > 0).Distinct(StringComparer.Ordinal).OrderBy(item => item, StringComparer.Ordinal))
        {
            Add(sha, source);
            string file = source.Split('#')[0];
            string path = Path.Combine(dump.Romfs, file.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path))
            {
                // A new map's file is served from the game's file it is made from.
                if (dump.Exists(file))
                {
                    byte[] served = dump.Stored(file);
                    Add(sha, served.Length.ToString());
                    sha.AppendData(served);
                }
                else Add(sha, "missing");
                continue;
            }
            var info = new FileInfo(path);
            if (source.StartsWith(GroundPictures.File(dump) + "#", StringComparison.Ordinal))
            {
                // Hundreds of models use this one file of 50 MB, so its bytes are read once.
                sha.AppendData(Digests.GetOrAdd((path, info.Length, info.LastWriteTimeUtc), static key => Digest(key.Path)));
                continue;
            }
            Add(sha, info.Length.ToString());
            using var stream = File.OpenRead(path);
            var buffer = new byte[128 * 1024];
            int read;
            while ((read = stream.Read(buffer)) > 0)
                sha.AppendData(buffer.AsSpan(0, read));
        }
        return Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
    }

    static readonly ConcurrentDictionary<(string Path, long Length, DateTime Written), byte[]> Digests = new();

    static byte[] Digest(string path)
    {
        using var stream = File.OpenRead(path);
        return SHA256.HashData(stream);
    }

    static void Add(IncrementalHash sha, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        sha.AppendData(BitConverter.GetBytes(bytes.Length));
        sha.AppendData(bytes);
    }
}
