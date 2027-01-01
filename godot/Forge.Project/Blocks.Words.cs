namespace OcarinaForge.Project;

/// <summary>
/// Rules, conditions and actions in words.
/// </summary>
public static partial class Blocks
{
    /// <summary>One test or group in words: "Link's hearts is at least 4", "(the map is A or the map is B)".</summary>
    public static string Words(BlockCondition item, bool top = false)
    {
        if (item.IsGroup)
        {
            string inner = string.Join(item.Group == "any" ? " or " : " and ", item.Children.Select(child => Words(child)));
            return top || item.Children.Count < 2 ? inner : "(" + inner + ")";
        }
        if (item.Subject == "quest") return QuestWords(item);
        if (item.Subject == "defeated") return DefeatedWords(item);
        var field = BlockEvents.AnyField(item.Subject);
        string subject = item.Subject switch
        {
            "flag" => item.Arg.Trim(), "world" => item.Arg.Trim(), "screen" => "the screen " + item.Arg.Trim(), "hud" => HudWords(item.Arg), "map-sound" => "the sound " + item.Arg.Trim() + " of the map", "item:count" => "how many Link holds of " + Shown(item.Arg), "item:total" => "how many Link can carry of " + Shown(item.Arg),
            _ => field?.Words ?? Subjects.FirstOrDefault(entry => entry.Id == item.Subject).Words ?? item.Subject,
        };
        bool named = BlockValues.Named(item.Subject) || field is { Number: false };
        return $"{subject} {OpWords(item.Subject, item.Op)}{(NeedsNumber(item.Op) || named ? " " + Shown(item.Value) : "")}";
    }

    static string DefeatedWords(BlockCondition item)
    {
        // (a function's list is several, whatever it is called)
        if (NamesOf(item.Arg) is [var one] && InputOf(one) is null) return $"{(item.Op is "all" or "any" ? "every" : "not every")} {Shown(one)} is defeated";
        return item.Op switch
        {
            "any" => $"any of {ListWords(item.Arg, "and")} is defeated",
            "none" => $"none of {ListWords(item.Arg, "and")} is defeated",
            _ => $"{ListWords(item.Arg, "and")} {OpWords("defeated", item.Op)}",
        };
    }

    // ---- words ----

    static string Phrase(BlockAction action) => PhraseOf(action) + (ShowsTaken(action) || ShowsGiven(action) ? " and show it" : "");

    static string PhraseOf(BlockAction action) => action.Kind switch
    {
        "log" => "write to the log",
        "set-flag" when action.Op is "add" or "sub" => $"{(action.Op == "add" ? "increase" : "decrease")} {action.Name.Trim()} by {action.Number.Trim()}",
        "set-flag" => $"set {action.Name.Trim()} to {action.Number.Trim()}",
        "give-item" => $"give Link {action.Number.Trim()} of {Shown(action.Name)}",
        "take-item" => $"take {action.Number.Trim()} of {Shown(action.Name)} from Link",
        "equip" => action.Op switch
        {
            "off" => $"take off Link's {action.Text}",
            "give" when IsOwn(action.Name, out string own) => $"give Link {own} if he lacks it, to put on in the + menu",
            "give" => $"put {action.Name.Trim()} on Link, given if he lacks it",
            _ => $"put {action.Name.Trim()} on Link if he has it",
        },
        "spawn" => $"make {Shown(action.Name)} appear {PlaceWords(action.At ?? new BlockPlace())}" + action.Op switch
        {
            "alive" => $", at most {action.Number.Trim()} at a time",
            "total" => $", at most {action.Number.Trim()} in all",
            _ => "",
        },
        "link" => action.Op switch
        {
            "add" => $"increase Link's {action.Name} by {action.Number.Trim()}",
            "sub" => $"decrease Link's {action.Name} by {action.Number.Trim()}",
            _ => $"set Link's {action.Name} to {action.Number.Trim()}",
        },
        "actor" => action.Text == "shown"
            ? $"{(action.Op == "off" ? "hide" : "show")} {TargetWords(action)}"
            : $"{BlockProperties.OpWords(action.Op).Split(' ')[0]} the health of {TargetWords(action)}"
                + (action.Op == "set" ? $" to {action.Number.Trim()}" : $" by {action.Number.Trim()}"),
        "world" => $"turn {action.Name} {(action.Op == "off" ? "off" : "on")}",
        "cutscene" => $"play the cutscene {action.Name.Trim()}",
        "talk" => $"start the conversation {action.Name.Trim()}",
        "quest" => QuestPhrase(action),
        "screen" => ScreenPhrase(action),
        "hud" => HudPhrase(action),
        "map-sound" => $"{(action.Op == "stop" ? "stop" : "play")} the sound {action.Name.Trim()} of the map",
        MapMarkers.Kind => MarkerPhrase(action),
        ButtonPrompts.Kind => PromptPhrase(action),
        "actor-sound" => $"have {SourceName(action)} make the sound {action.Name.Trim()}",
        "wait" or "navi" or "sound" or "message" or "travel" => MorePhrase(action),
        "run" => $"run {action.Name.Trim()}" + (action.Inputs?.Where(entry => entry.Value.Trim().Length > 0).ToList() is { Count: > 0 } given
            ? " with " + string.Join(", ", given.Select(entry => $"{entry.Key} {ShownAll(entry.Value)}")) : ""),
        _ => action.Kind,
    };

    /// <summary>Which actors an actor change changes, in words: "every Enemy_Wolfos here", "the event's actor", "the Enemy_Wolfos
    /// nearest Link", "each Enemy_Wolfos within 10 metres of Link".</summary>
    public static string TargetWords(BlockAction action)
    {
        string file = Shown(action.Name);
        string only = file.Length > 0 ? $" (only {file})" : "";
        return TargetOf(action) switch
        {
            "event" => "the event's actor" + only,
            "dealer" => "who dealt the hit" + only,
            "nearest" => $"the {file} nearest Link",
            "near" => $"each {file} within {(action.Within ?? "").Trim()} metres of Link",
            _ => $"every {file} here",
        };
    }

    /// <summary>A place in words: "2 metres in front of Link, facing Link", "at Obj_GossipStone_A_01 in KokiriForest_Child".</summary>
    public static string PlaceWords(BlockPlace at)
    {
        string where = at.Kind switch
        {
            "point" => $"at ({at.X.Trim()}, {at.Y.Trim()}, {at.Z.Trim()}) in {at.Map.Trim()}",
            "placement" => $"at {(at.Label.Trim().Length > 0 ? at.Label.Trim() : "a placed actor")} in {at.Map.Trim()}",
            _ => at.Side == "x" ? $"{at.Distance.Trim()} metres from Link along the map's x axis"
                : $"{at.Distance.Trim()} metres {(Sides.FirstOrDefault(item => item.Id == at.Side).Words ?? at.Side).Replace("him", "Link").Replace("his", "Link's")}",
        };
        return at.Facing is "link" or "toward" ? where + ", " + Facings.First(item => item.Id == at.Facing).Words : where;
    }

    public static string Describe(BlockRow row)
    {
        string arg = row.When.Arg.Trim();
        string text = row.When.Kind switch
        {
            "map" => arg.Length > 0 ? $"When {ListWords(arg, "or")} has loaded" : "When a map has loaded",
            "actor" => $"When {ListWords(arg, "or")} appears",
            "item" => arg.Length > 0 ? $"When Link gets {ListWords(arg, "or")}" : "When Link gets an item",
            "flag" => $"When {arg} changes",
            "function" => $"When a rule runs {arg}" + (row.AllInputs.Count > 0 ? $" ({string.Join(", ", row.AllInputs.Select(input => input.Name.Trim()))})" : ""),
            _ => NameOf(row with { Name = null }),
        };
        if (row.When.Kind == "flag" && row.If.Op != "any") text += $", if the new value {Ops.First(item => item.Op == row.If.Op).Words}{(NeedsNumber(row.If.Op) ? " " + row.If.Value.Trim() : "")}";
        if (row.And.Count > 0)
            text += (row.When.Kind == "flag" && row.If.Op != "any" ? ", and " : ", if ") + string.Join(" and ", row.And.Select(item => Words(item, row.And.Count == 1)));
        return text + ", " + (row.Then.Count == 0 ? "do nothing" : string.Join(", then ", row.Then.Select(Phrase)));
    }

    public static string Describe(DamageBlock rule)
    {
        var parts = new List<string>();
        if (rule.Scale.Trim().Length > 0) parts.Add("multiply it by " + rule.Scale.Trim());
        if (rule.Add.Trim().Length > 0) parts.Add("add " + rule.Add.Trim() + " quarter hearts");
        if (rule.Min.Trim().Length > 0) parts.Add("at least " + rule.Min.Trim());
        if (rule.Max.Trim().Length > 0) parts.Add("at most " + rule.Max.Trim());
        string who = rule.Side == "dealt" ? "a hit others take" : "a hit Link takes";
        if (rule.From.Trim().Length > 0) who += " from " + Shown(rule.From);
        if (rule.Target.Trim().Length > 0) who += " on " + Shown(rule.Target);
        if (rule.With.Trim().Length > 0) who += " with " + Shown(rule.With);
        string also = rule.AllThen.Count == 0 ? "" : ", then " + string.Join(", then ", rule.AllThen.Select(Phrase));
        return $"Always, for {who}: {string.Join(", ", parts)}{also}";
    }
}
