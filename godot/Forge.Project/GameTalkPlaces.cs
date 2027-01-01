using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>A place among the cards of a game's conversation where an author can put steps, or why not.</summary>
/// <param name="Tip">Who comes by there, in words.</param>
/// <param name="Why">Why nothing can be put there. Then it is shown, and cannot be used.</param>
public sealed record TalkPlace(TalkSpot At, string Tip, string? Why = null);

/// <summary>
/// Where the cards of a game's conversation get a "+". Most steps need one: everybody who comes to the step passes it. Where more ways
/// than one lead to a step, each way gets one of its own too, for who comes that way alone.
/// </summary>
public static class GameTalkPlaces
{
    /// <summary>The place before a step for everybody who comes to it, or null where there is none to speak of.</summary>
    public static TalkPlace? Before(GameFlow flow, int step)
    {
        if (flow.CannotChange is not null || step < 0 || flow.Chart.Events[step] is JoinEvent) return null;
        var at = new TalkSpot(TalkAt.Step, flow.Chart.Events[step].Name);
        var leads = flow.Leads(step);
        if (flow.ComesRound(step))
            return new(at, "", leads.Any(Changes) ? "The game's conversation comes back to this step, so nothing can be put before it for everybody. Use the + of an answer that leads here."
                : "The game's conversation comes back to this step, so nothing can be put before it. Choose a step outside the round, or an answer in it.");
        return leads.Count <= 1 ? new(at, "Add something of yours before this step")
            : new(at, $"Add something of yours before this step, however Link gets here: {string.Join(", ", leads.Take(4).Select(Words))}{(leads.Count > 4 ? $" and {leads.Count - 4} more" : "")}");
    }

    /// <summary>The place at the head of a way or of an entry point, for who comes that way alone. Null where the "+" of the step after it does.</summary>
    /// <param name="shown">Its first step is drawn there, and not as a link to where it is.</param>
    public static TalkPlace? Head(GameFlow flow, TalkSpot spot, bool shown)
    {
        if (flow.CannotChange is not null || GameTalkCheck.Place(flow, spot) is not null) return null;
        int next = GameTalkCheck.Target(flow, spot);
        if (shown && next >= 0 && flow.Chart.Events[next] is not JoinEvent && flow.Leads(next).Count <= 1 && !flow.ComesRound(next)) return null;
        return new(spot, spot.Kind == TalkAt.Entry ? $"Add something of yours here, only for when it starts at {DialogCards.Pretty(spot.Name)}" : "Add something of yours here, only after this answer");
    }

    /// <summary>Whether a patch can send what leads there elsewhere.</summary>
    static bool Changes(TalkSpot lead) => lead.Kind != TalkAt.Step;

    static string Words(TalkSpot lead) => lead.Kind switch
    {
        TalkAt.Entry => $"at the start of {DialogCards.Pretty(lead.Name)}", TalkAt.Way => $"by answer {lead.Answer + 1} of {lead.Name}", _ => $"from {lead.Name}",
    };
}
