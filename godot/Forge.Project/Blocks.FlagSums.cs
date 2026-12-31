namespace OcarinaForge.Project;

/// <summary>
/// A flag's number made more or less. Longshot has no call for it: a flag is read and then set, and it is set only once
/// everything of the frame has run, so a second rule in the same frame would read what the first one read and its sum would be
/// lost. The mod therefore remembers what it wrote to a flag in this frame, and counts on from that. No other script can come
/// between, as a mod's own run one after the other. A flag of the mod's that is kept in the save is there at once.
/// </summary>
public static partial class Blocks
{
    static string FlagSumCode(BlockAction action) => $"addToFlag({NameCode(action.Name)}, {(action.Op == "sub" ? "-" : "")}{Number(action.Number)});";

    static readonly string[] FlagNowHelper =
    [
        "// What this mod wrote to a flag in this frame. The game takes it only at the end of the frame, and until then the flag reads as",
        "// it was: what comes after it in the same frame goes on from here, so that two that die at once count as two.",
        "const flagWrites: Record<string, [number, number]> = {};",
        "function flagNow(flag: string): number {",
        "  const wrote = flagWrites[flag];",
        "  return wrote && wrote[0] === state().frame ? wrote[1] : flags.get(flag);",
        "}",
        "",
    ];

    static List<string> FlagSumHelper(bool keeps, bool live) =>
    [
        "function addToFlag(flag: string, more: number) {",
        .. (live ? new[] { "  more = Math.round(more);" } : []),
        "  inPlay(() => {",
        "    try {",
        .. (keeps ? new[] { "      if (kept.has(flag)) { kept.set(flag, kept.get(flag) + more); return; }" } : []),
        "      const value = flagNow(flag) + more;",
        "      if (flags.set(flag, value)) flagWrites[flag] = [state().frame, value];",
        "      else log.warn(`${flag} was not changed.`);",
        "    } catch (err) {",
        "      log.warn(`Cannot change ${flag} by ${more}: ${err}`);",
        "    }",
        "  });",
        "}",
        "",
    ];
}
