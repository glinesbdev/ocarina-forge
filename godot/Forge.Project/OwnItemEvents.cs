using System.Text;

namespace OcarinaForge.Project;

/// <summary>
/// What the author's scripts hear when Link uses one of the mod's own items (<see cref="OwnItemUse"/>): the script
/// <c>mod/src/items.generated.ts</c>, with a <c>used</c> for each. The script that does the taking out tells it
/// (<see cref="OwnItemUseScript"/>), and a Block can listen as a script does.
/// </summary>
public static class OwnItemEvents
{
    public const string Generated = "items.generated.ts";

    /// <summary>The first line of the script; the second holds the hash of the rest, so that one changed by hand is left as it is.</summary>
    public const string Marker = "// Written by Ocarina Forge from items/. Do not edit: choose what an item does in its Inspector.";

    static string ScriptPath(string projectDir) => Path.Combine(ModScripts.Path(projectDir), Generated);

    /// <summary>
    /// Writes the script when an item is used in a way of the author's, or when it is there already and is not what the items make
    /// now. True when it was written.
    /// </summary>
    public static bool Refresh(string projectDir)
    {
        var ids = OwnItemUse.Ids(projectDir);
        string file = ScriptPath(projectDir), code = Compile(ids);
        bool there = File.Exists(file);
        if (!there && ids.Count == 0) return false;
        if (there && (File.ReadAllText(file) == code || ChangedByHand(projectDir))) return false;
        Directory.CreateDirectory(ModScripts.Path(projectDir));
        RunJournal.Writing(file);
        File.WriteAllText(file, code);
        return true;
    }

    /// <summary>The scripts of the author's that hear of an item, below the project's folder.</summary>
    public static IEnumerable<string> Named(string projectDir, string id)
    {
        var named = new System.Text.RegularExpressions.Regex($@"\bitems\??\.{id}\b");
        return ModScripts.Files(projectDir).Where(file => file != Generated && named.IsMatch(File.ReadAllText(Path.Combine(ModScripts.Path(projectDir), file))))
            .Select(file => $"{ModOverlay.Folder}/{ModScripts.Folder}/{file}");
    }

    /// <summary>Whether the script is there and is not as Forge wrote it.</summary>
    public static bool ChangedByHand(string projectDir)
    {
        string file = ScriptPath(projectDir);
        if (!File.Exists(file)) return false;
        string[] parts = File.ReadAllText(file).Split('\n', 3);
        return parts.Length < 3 || parts[0] != Marker || parts[1] != "// " + Blocks.Hash(parts[2]);
    }

    /// <summary>The script for the items of these ids.</summary>
    public static string Compile(IReadOnlyList<string> ids)
    {
        string body = Code.Replace("//ITEMS\n", string.Concat(ids.Select(id => $"  {id}: item(\"{id}\"),\n")), StringComparison.Ordinal);
        return new StringBuilder(Marker).Append('\n').Append("// ").Append(Blocks.Hash(body)).Append('\n').Append(body).ToString();
    }

    static readonly string Code = """
        // Import it in a script of yours:
        //   import { items } from "./items.generated.ts";
        //   items.StarBomb.used.on((e) => { ... });
        import log from "longshot/log";

        /** What is told when Link uses an item: its id, its name in Longshot's calls (":StarBomb"), where he stands and which way he looks, in degrees. */
        export type ItemUsed = { id: string; item: string; position: { x: number; y: number; z: number }; yaw: number };
        /** One that gives back false has not let Link use it: nothing happens, and none is used up. */
        type Listener = (e: ItemUsed) => unknown;

        function item(id: string) {
          const all: Listener[] = [];
          return {
            used: {
              /** Calls fn each time Link uses the item. Returns what stops it. */
              on(fn: Listener): { off(): void } {
                all.push(fn);
                return { off() { const at = all.indexOf(fn); if (at >= 0) all.splice(at, 1); } };
              },
            },
            /** Forge's own script calls this. False when a listener did. */
            tell(e: ItemUsed): boolean {
              let go = true;
              for (const fn of [...all]) {
                try { if (fn(e) === false) go = false; }
                catch (error) { log.error(`${id}: ${error}`); }
              }
              return go;
            },
            /** Whether anything listens. */
            heard: () => all.length > 0,
          };
        }

        export const items = {
        //ITEMS
        };

        """.ReplaceLineEndings("\n");
}
