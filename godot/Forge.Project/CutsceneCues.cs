using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What the camera sees from at a time. Two keys of one time are a cut: the picture jumps from the first to the second.</summary>
/// <param name="In">The <see cref="CutFrame"/> whose space the view is in; empty for the map's.</param>
public sealed record CutKey(double Time, CutView View, string In = "");

/// <summary>
/// Something that happens at a time of a cutscene besides the camera and the lines (<see cref="CutsceneCues.All"/>).
/// </summary>
/// <param name="Kind">What: an id of <see cref="CutsceneCues.All"/>.</param>
/// <param name="Actor">Who it is done to: a performer's id (<see cref="CutPerformer.Id"/>), empty for what has nobody.</param>
/// <param name="Name">What it is about: an animation, a flag, a sound, a performer to look at, a moment.</param>
/// <param name="Value">A flag's or a number's value, a colour, a pattern, a mood.</param>
/// <param name="Amount">How strong, how fast or how long.</param>
/// <param name="At">Where.</param>
/// <param name="Turn">Which way someone faces there, in degrees.</param>
/// <param name="Live">A value the game gives as it plays (<see cref="CutLive"/>): the number a flag gets, or what someone who is put somewhere faces.</param>
public sealed record CutCue(string Kind, double Time, string Actor = "", string Name = "", int Value = 0, double Amount = 0, CutPoint? At = null, double Turn = 0, string Live = "");

/// <summary>Someone in a cutscene.</summary>
/// <param name="Id">What its cues call it: its node's name in the cutscene's scene.</param>
/// <param name="Actor">The game's name of the actor, or <see cref="CutsceneCues.Link"/>.</param>
/// <param name="Instance">The name its placement in the map has, when it has one: it tells two of an actor apart.</param>
/// <param name="Made">It is not in the map: the game makes it for the cutscene.</param>
public sealed record CutPerformer(string Id, string Actor, string Instance = "", bool Made = false);

/// <summary>Where Link stands in the scene as it begins (null when he is not in it) and which way he faces: in the game, that is where he is.</summary>
public sealed record CutAround(CutPoint? At, double Turn);

/// <summary>
/// A cutscene made in Godot's Animation panel, as Forge read it from its scene (<paramref name="Scene"/>, which is the
/// source): the camera, the lines and everything else by the time it happens.
/// </summary>
/// <param name="Scene">The scene file, <c>res://cutscenes/...tscn</c>.</param>
/// <param name="Blend">Seconds the camera takes to come over from the game's own view; 0 is a cut.</param>
/// <param name="Notes">What in the scene the game does not get, in words.</param>
/// <param name="Around">It plays around Link, wherever he is and whichever way he faces; null for one that plays at its places of the map.</param>
/// <param name="Frames">The nodes the camera is under whose place is only known in the game.</param>
/// <param name="People">Where the scene has the performers those go by.</param>
public sealed record CutTimeline(string Scene, double Seconds, List<CutKey> Camera, List<CutLine> Lines, List<CutCue> Cues,
    List<CutPerformer> Performers, double Blend = 0, List<string>? Notes = null, CutAround? Around = null,
    List<CutFrame>? Frames = null, List<CutPerson>? People = null)
{
    [JsonIgnore] public List<string> AllNotes => Notes ?? [];
}

/// <summary>The things a cutscene's timeline can do, what is wrong with one, and the steps of the game's events that do them.</summary>
public static class CutsceneCues
{
    /// <summary>Link in a cutscene: one actor to the game's events, whatever his age.</summary>
    public const string Link = "Link";
    /// <summary>What Link is called in the game's events.</summary>
    public const string LinkActor = "Player_Event";
    const string Unused = "使用しない";

    /// <param name="Script">The mod's script does it, not the game's event.</param>
    public sealed record CueKind(string Id, string Words, bool Script = false);

    public static readonly IReadOnlyList<CueKind> All =
    [
        new("play", "plays an animation"), new("place", "is put somewhere"), new("put", "is put beside someone"), new("walk", "walks somewhere"),
        new("turn", "turns to someone or somewhere"), new("look", "looks at someone or somewhere"), new("look-ahead", "looks ahead again"),
        new("mood", "changes its face"), new("hide", "goes out of sight"),
        new("flag", "a flag is set"), new("number", "a number flag is set"), new("add", "a number flag goes up or down"),
        new("fade-out", "the picture fades out"), new("fade-in", "the picture fades in"), new("shake", "the camera shakes"),
        new("sound", "a sound of the game's"), new("music", "music of the game's starts"), new("music-stop", "that music stops"),
        new("map-music-stop", "the map's music stops"), new("map-music", "the map's music goes on"),
        new("own-sound", "a sound of the mod's own", Script: true), new("moment", "scripts and blocks are told", Script: true),
    ];

    public static CueKind? Of(string id) => All.FirstOrDefault(kind => kind.Id == id);

    /// <summary>Whether the cue is a step of the game's event (its script does it only when the event is not there).</summary>
    public static bool InEvent(CutCue cue) => Of(cue.Kind) is { Script: false };

    static readonly string[] OfSomeone = ["play", "place", "put", "walk", "turn", "look", "look-ahead", "mood", "hide"];
    public static bool NeedsSomeone(string kind) => OfSomeone.Contains(kind);

    /// <summary>What is wrong with a cue, or null.</summary>
    public static string? ProblemOf(CutCue cue, CutTimeline timeline)
    {
        if (Of(cue.Kind) is not { } kind) return "Forge does not know what to do.";
        if (!(cue.Time >= 0 && cue.Time <= timeline.Seconds + 0.001)) return "it is after the cutscene's end.";
        if (!double.IsFinite(cue.Amount) || !double.IsFinite(cue.Turn)) return "a number in it is not one.";
        CutPerformer? Performer(string id) => timeline.Performers.FirstOrDefault(item => item.Id == id);
        if (NeedsSomeone(cue.Kind) && Performer(cue.Actor) is null)
            return cue.Actor.Length == 0 ? "say who: a performer of the cutscene." : $"no performer is called {cue.Actor}.";
        bool link = Performer(cue.Actor)?.Actor == Link;
        string Known(string end) => string.Join(", ", timeline.Performers.Select(who => who.Id).Append(Link).Distinct()
            .Select(id => end == "position" ? CutLive.PositionOf(id) : CutLive.DirectionOf(id)));
        var target = CutLive.Of(cue.Name, timeline.Performers);
        switch (cue.Kind)
        {
            case "put" when target is not { Direction: false }: return $"say beside whom: {Known("position")}. For a place of the map, key its position on the timeline.";
            case "put" when cue.At is null: return "say where.";
            case "put" when CutLive.Of(cue.Live, timeline.Performers) is not { } faces || faces.Who.Id != target!.Value.Who.Id:
                return $"what it faces is {target!.Value.Who.Id}'s too: {CutLive.PositionOf(target.Value.Who.Id)} to face them, {CutLive.DirectionOf(target.Value.Who.Id)} to face the way they do. To face another, add Turn to after it.";
            case "put" when cue.At is { X: 0, Z: 0 } && CutLive.Of(cue.Live, timeline.Performers) is { Direction: false }: return "it stands where whom it faces does: move it to a side or ahead.";
            case "turn" or "look" when CutLive.Is(cue.Name) && target is null: return $"{cue.Name} is not known here: use {Known("position")}, {Known("direction")}.";
            case "turn" or "look" when target is { Direction: false } && target.Value.Who.Actor == Performer(cue.Actor)!.Actor && (link || target.Value.Who.Id == cue.Actor): return "it is the same performer.";
            case "walk" when timeline.Around is not null: return "nobody can walk in a cutscene that plays around Link: the game's steps for walking take a fixed place of the map. Key the place without a way between (two keys next to each other), or put them there.";
            case "add" when cue.Live.Length > 0: return "a flag can go up by a number you write only. Set a number flag takes a live value.";
            case "number" when cue.Live.Length > 0 && CutLive.NumberOf(cue.Live) is null: return $"{cue.Live} is not known here: use {string.Join(", ", CutLive.Numbers.Select(item => CutLive.Braced(item.Name)))}, or a whole number.";
            case "play" when cue.Name.Length == 0: return "choose the animation.";
            case "play" when !Regex.IsMatch(cue.Name, @"\A[\x21-\x7e]{1,63}\z"): return $"{cue.Name} is not a name of an animation.";
            case "place" or "walk" when cue.At is null: return "say where.";
            case "turn" or "look" when cue.At is null && cue.Name.Length == 0: return "say at whom or where.";
            case "turn" or "look" when cue.At is null && target is null && Performer(cue.Name) is null: return $"no performer is called {cue.Name}.";
            case "turn" or "look" when cue.At is null && cue.Name == cue.Actor: return "it is the same performer.";
            case "mood" when link: return "Link's face is part of his animations.";
            case "mood" when cue.Value is < 0 or > 5: return "a mood is from 0 to 5.";
            case "flag" or "number" or "add" when !Regex.IsMatch(cue.Name, @"\A[A-Za-z0-9_.]{1,120}\z"): return cue.Name.Length == 0 ? "choose the flag." : $"{cue.Name} is not a flag's name.";
            case "sound" or "music" or "music-stop" when !Regex.IsMatch(cue.Name, @"\A[A-Za-z0-9_]{1,120}\z"): return "write the game's name for it.";
            case "fade-out" or "fade-in" when cue.Value is not (0 or 1): return "the colour is black or white.";
            case "fade-out" or "fade-in" when cue.Amount is < 0 or > 3: return "the length is from 0 to 3.";
            case "shake" when cue.Amount is <= 0 or > 3: return "the power is from above 0 to 3.";
            case "own-sound" when !cue.Name.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) && !cue.Name.EndsWith(".wav", StringComparison.OrdinalIgnoreCase):
                return "a sound of your own is a .wav or .ogg file.";
            case "moment" when !Regex.IsMatch(cue.Name, @"\A[A-Za-z][A-Za-z0-9_ ]{0,47}\z"): return "name the moment with letters, digits, _ and spaces.";
        }
        if (cue.At is { } at && new[] { at.X, at.Y, at.Z }.Any(value => !(Math.Abs(value) <= 100_000))) return "the place is more than 100 km away.";
        return kind.Id == "walk" && cue.Amount is <= 0 or > 1 ? "walking speed is from above 0 to 1." : null;
    }

    /// <summary>A cue in words, for lists and messages: "Saria plays Act_Cheer".</summary>
    public static string Describe(CutCue cue)
    {
        string To() => cue.Name.Length > 0 ? cue.Name : "a place";
        return cue.Kind switch
        {
            "play" => $"{cue.Actor} plays {cue.Name}", "place" => $"{cue.Actor} is put at a place",
            "put" => $"{cue.Actor} is put by {cue.Name}", "walk" => $"{cue.Actor} walks to a place",
            "turn" => $"{cue.Actor} turns to {To()}", "look" => $"{cue.Actor} looks at {To()}", "look-ahead" => $"{cue.Actor} looks ahead again",
            "mood" => $"{cue.Actor} shows mood {cue.Value}", "hide" => $"{cue.Actor} goes out of sight",
            "flag" => $"flag {cue.Name} is turned {(cue.Value != 0 ? "on" : "off")}", "number" => $"number {cue.Name} is set to {(cue.Live.Length > 0 ? cue.Live : cue.Value)}",
            "add" => $"number {cue.Name} changes by {(cue.Live.Length > 0 ? cue.Live : cue.Value)}", "own-sound" => $"your sound {cue.Name}", "moment" => $"moment {cue.Name}",
            _ => (Of(cue.Kind)?.Words ?? cue.Kind) + (cue.Name.Length > 0 ? $": {cue.Name}" : ""),
        };
    }

    // ---- the steps of the game's event ----

    /// <summary>A step: the actor of the event that takes it, the actor's own name in the map, the action and its parameters.</summary>
    /// <param name="Of">The other actor it is about, which the event has to know too.</param>
    public sealed record Step(string Actor, string Instance, bool Made, string Action, FlowParameter[] Parameters, (string Actor, string Instance, bool Made)? Of = null);

    /// <summary>An invisible actor the game's events make to keep a place: they put it by someone, and others by it.</summary>
    const string Locator = "Dm_Locator", Start = "ForgeStart";

    /// <summary>Puts an actor beside another, as that one stands and faces then.</summary>
    static Step Beside((string Actor, string Instance, bool Made) who, (string Actor, string Instance, bool Made) of, CutPoint at, double turn)
    {
        var parameters = new List<FlowParameter>
        {
            new("TargetActorKind", 1), new("ActorName", of.Actor), new("InstanceName", of.Instance), new("OffsetBase", 1),
            new("PositionOffset", new[] { (float)at.X, (float)at.Y, (float)at.Z }), new("YAngle", (float)turn), new("IsWaitEnd", true),
        };
        bool link = who.Actor == LinkActor;
        parameters.AddRange(link ? [new("UseDemoWait", true), new("ASCommand", "EvtWait")] : [new("ClothWarpMode", -1)]);
        return new Step(who.Actor, who.Instance, who.Made, link ? "EventPlayerWarpToTargetActor" : "EventWarpToTargetActor", [.. parameters], of);
    }

    static (string Actor, string Instance, bool Made) ActorOf(CutPerformer who) => who.Actor == Link ? (LinkActor, "", false) : (who.Actor, InstanceOf(who), who.Made);

    /// <summary>For a cutscene around Link: keeps where he is as it begins. What the others' places are from.</summary>
    public static Step KeepStart() => Beside((Locator, Start, true), (LinkActor, "", false), new(0, 0, 0), 0);
    public static bool NeedsStart(Step step) => step.Of is { Instance: Start };

    /// <summary>
    /// The camera's angle from here on, or on its way to one: not written by anyone, but read from the camera's own keys
    /// (<see cref="CutsceneEvents.Angles"/>). The script moves the camera, but in an event the game keeps the angle of its own.
    /// </summary>
    /// <param name="cut">The picture jumps there, which the event tells the script.</param>
    public static CutCue Angle(double time, double fov, int frames = 0, bool cut = false) => new(AngleKind, time, Name: cut ? "cut" : "", Value: frames, Amount: Math.Round(fov, 2));
    public static bool IsCut(CutCue cue) => cue is { Kind: AngleKind, Name: "cut" };
    const string AngleKind = "angle";

    /// <summary>
    /// The step the game's events change only the angle by (<c>docs/formats/cameras.md</c>, "The camera's angle in an event"): the
    /// camera's place and what it looks at are "none from where they are", and the script's view is drawn in place of those.
    /// </summary>
    static Step AngleStep(CutCue cue)
    {
        float[] none = [0, 0, 0];
        return new Step("EventCamera", "", false, "EventMoveToTargetPosCamera",
        [
            new("PosVectorSetType", 1), new("PosVector", none), new("AtVectorSetType", 1), new("AtVector", none),
            new("FovySetType", 0), new("TargetFovy", (float)cue.Amount), new("MoveTime", cue.Value), new("IsWaitEnd", false),
            new("StartAccelerateRate", 0f), new("EndRecelerateRate", 0f), new("IsLinearMove", false), new("MoveTotargetPosType", 0), new("MoveToTargetPosCalcMode", 0),
            new("MoveTimeLater", 0), new("DelayLater", 0), new("LookAtDis", -1f), new("LatShiftRange", 0f), new("LongShiftRange", 0f),
            new("Actor1ActorName", ""), new("Actor1InstanceName", ""), new("Actor2ActorName", ""), new("Actor2InstanceName", ""),
            new("IsIgnorePosVectorReferenceActorRot", false), new("IsPosVectorReferenceActorPosOnce", false),
            new("IsIgnoreAtVectorReferenceActorRot", false), new("IsAtVectorReferenceActorPosOnce", false),
            new("CameraCollisionMode", 1), new("CameraCollisionLookAtActor", 0), new("CameraCollisionLookAtActorOffset", new[] { 0f, 1.5f, 0f }),
            new("EnableCameraAlpha", true), new("IsEnableRevertFast", false),
        ]);
    }

    /// <summary>
    /// The steps of the game's event that do a cue. Most are one. What is about a live place takes the game's steps that go by
    /// another actor, and where those take a point only, an actor that keeps the place is put there first.
    /// </summary>
    public static List<Step> StepsOf(CutCue cue, CutTimeline timeline)
    {
        if (cue.Kind == AngleKind) return [AngleStep(cue)]; // (a cutscene made of shots has it too, and no timeline)
        var who = timeline.Performers.FirstOrDefault(item => item.Id == cue.Actor);
        var target = CutLive.Of(cue.Name, timeline.Performers);
        if (cue.Kind == "put" && who is not null && target is { } by && cue.At is { } at)
        {
            bool toward = CutLive.Of(cue.Live, timeline.Performers) is { Direction: false };
            return [Beside(ActorOf(who), ActorOf(by.Who), at, Math.Round((toward ? Math.Atan2(-at.X, -at.Z) * 180 / Math.PI : 0) + cue.Turn, 2))];
        }
        if (cue.Kind == "number" && CutLive.NumberOf(cue.Live) is { } number)
            return [new Step(FlowPatching.FlagActor, "", false, "EventTriggerCopyGameDataInt",
                [new("SrcGameDataName", CutLive.Braced(number)), new("SrcGameDataIndex", -1), new("DstGameDataName", cue.Name), new("DstGameDataIndex", -1)])];
        var start = timeline.Around is { At: { } from } around ? (At: from, around.Turn) : ((CutPoint At, double Turn)?)null;
        if (cue.Kind == "place" && who is not null && start is { } begins && cue.At is { } there)
            return [Beside(ActorOf(who), (Locator, Start, true), CutLive.Seen(there, begins.At, begins.Turn), Math.Round(cue.Turn - begins.Turn, 2))];
        if (cue.Kind is "turn" or "look" && who is not null && (target is { Direction: true } || cue.At is not null && start is not null))
        {
            // (a mark of its own: one that is looked at must not move for the next)
            var mark = new CutPerformer($"ForgeMark_{(int)Math.Round(cue.Time * 1000)}_{who.Id}", Locator, Made: true);
            return
            [
                target is { } way ? Beside(ActorOf(mark), ActorOf(way.Who), new(0, 1, 50), 0)
                    : Beside(ActorOf(mark), (Locator, Start, true), CutLive.Seen(cue.At!, start!.Value.At, start.Value.Turn), 0),
                StepOf(cue with { Name = mark.Id, At = null }, timeline with { Performers = [.. timeline.Performers, mark] })!,
            ];
        }
        if (target is { } person) cue = cue with { Name = person.Who.Id };
        if (cue.Name == Link && timeline.Performers.All(item => item.Actor != Link)) timeline = timeline with { Performers = [.. timeline.Performers, new(Link, Link)] };
        return StepOf(cue, timeline) is { } step ? [step] : [];
    }

    /// <summary>
    /// The step of the game's event that does a cue. The actions and the values of their parameters are those of the
    /// game's own events (<c>docs/formats/cutscenes.md</c>, "Steps a cutscene uses").
    /// </summary>
    static Step? StepOf(CutCue cue, CutTimeline timeline)
    {
        CutPerformer? Performer(string id) => timeline.Performers.FirstOrDefault(item => item.Id == id);
        var who = Performer(cue.Actor);
        bool link = who?.Actor == Link;
        float[] Point() => cue.At is { } at ? [(float)at.X, (float)at.Y, (float)at.Z] : [0, 0, 0];
        Step Of(string action, params FlowParameter[] parameters) => new(link ? LinkActor : who!.Actor, link ? "" : InstanceOf(who!), who!.Made, action, parameters,
            cue.Kind is "turn" or "look" && Performer(cue.Name) is { } other && cue.At is null ? ActorOf(other) : null);
        static Step By(string actor, string action, params FlowParameter[] parameters) => new(actor, "", false, action, parameters);

        // Whom a turn or a look is at: 0 a point, 2 Link, 3 an actor by name.
        var target = cue.At is null ? Performer(cue.Name) : null;
        int toward = target is null ? 0 : target.Actor == Link ? 2 : 3;
        string named = toward == 3 ? target!.Actor : "", instance = toward == 3 ? InstanceOf(target!) : "";
        float[] none = [0, 0, 0];

        switch (cue.Kind)
        {
            case "play":
                return link
                    ? Of("EventPlayerPlayASForFlowchart", new("ASCommand", cue.Name), new("IsWaitEnd", false), new("UseAnmDriven", false),
                        new("IsAllSlot", false), new("KeepOneTimeAnm", false), new("ForceFadeFrame", -1f), new("ClothWarpMode", 0))
                    : Of("EventPlayAS", new("ASName", cue.Name), new("Partial", ""), new("IsAllSlot", false), new("ForceFadeInFrame", -1f),
                        new("IsAnimeDriven", false), new("IsWaitEnd", false));
            case "place":
                return link
                    ? Of("EventPlayerWarpToTargetPosAndRot", new("Position", Point()), new("YAngle", (float)cue.Turn), new("UseDemoWait", true),
                        new("ASCommand", "EvtWait"), new("IsWaitEnd", true), new("ClothWarpMode", 0), new("EnableInAir", false))
                    : Of("EventWarpToTargetPosAndRot", new("Position", Point()), new("YAngle", (float)cue.Turn), new("ClothWarpMode", -1), new("IsWaitEnd", true));
            case "walk":
                return link
                    ? Of("EventPlayerMove", new("WorldPos", Point()), new("MoveSpeed", (float)cue.Amount), new("DecSpeedDistance", 1f),
                        new("WorldPosX", 0f), new("WorldPosY", 0f), new("WorldPosZ", 0f), new("RidableDesiredGear", 0),
                        new("RidableHasToDecelerateNearGoal", false), new("IsSheathed", false), new("IsInertiaMove", false), new("ApplySlowMove", false),
                        new("IsContinueMoveAnimeAfterFinish", false), new("IsWaitEnd", false))
                    : Of("EventAIScheduleMoveToPos", new("Pos", Point()), new("Rot", (float)cue.Turn), new("ASName", "Walk"), new("IsTurnToRot", true),
                        new("IsAlignPos", false), new("DesiredGear", 0), new("ForceIsNotAlignmentWaitPosition", false), new("IsWaitEnd", false));
            case "turn":
                return link
                    ? Of("EventPlayerTurnAndLook", new("Target", toward == 0 ? 0 : 3), new("ActorName", named), new("InstanceName", instance), new("TurnFaceControlType", 1),
                        new("WorldPos", Point()), new("PosOffset", none), new("Direction", 0f), new("KeepTalkWait", true), new("OffsetBase", 0),
                        new("UpperASCommand", ""), new("IgnoreTargetPosMove", false), new("SlowTurn", false), new("UseNormalTurn", false),
                        new("IsDoNavi", true), new("IsWaitEnd", false))
                    : Of("EventNPCTurnToTarget", new("Target", toward), new("IsConfront", true), new("IsWaitEnd", false), new("FaceControlType", 1),
                        new("ActorName", named), new("InstanceName", instance), new("WorldPos", Point()), new("PosOffset", none), new("Direction", 0f),
                        new("OffsetBase", 0), new("LookingControllerName", ""), new("LookIKParameterVariationName", ""), new("IsReleaseThreaten", false),
                        new("EnableAutomaticallyPlayWaitASAfterTurn", true));
            case "look":
                return link
                    ? Of("EventTriggerPlayerLookAtObject", new("Target", toward == 0 ? 0 : 3), new("ActorName", named), new("TurnFaceControlType", 1),
                        new("InstanceName", instance), new("WorldPos", Point()), new("PosOffset", none), new("Direction", 0f))
                    : Of("EventTriggerLookAtObject", new("Target", toward), new("ActorName", named), new("InstanceName", instance), new("WorldPos", Point()),
                        new("PosOffset", none), new("Direction", 0f), new("OffsetBase", 0), new("ResetArriveTransformFixed", false));
            case "look-ahead": return Of(link ? "EventTriggerPlayerRequestLookAtTheFront" : "EventTriggerRequestLookAtTheFront");
            case "mood": return Of("EventTriggerChangeEmotion", new("EmotionType", cue.Value), new("IsActFaceOnly", false));
            case "hide":
                return Of("EventGoOffstageForUser", new("IsWaitEnd", true), new("IsSleepXLink", true), new("ExecuteSetSpeedZeroEveryFrame", false),
                    new("IsRidingTargetGoOffstage", false));
            case "flag": return By(FlowPatching.FlagActor, GameFlow.SetFlag, new("GameDataName", cue.Name), new("Value", cue.Value != 0), new("Index", -1));
            case "number": return By(FlowPatching.FlagActor, "EventTriggerSetGameDataInt", new("GameDataName", cue.Name), new("Value", cue.Value), new("Index", -1));
            case "add": return By(FlowPatching.FlagActor, "EventTriggerAddOrSubGameDataInt", new("GameDataName", cue.Name), new("Value", cue.Value), new("Index", -1));
            case "fade-out" or "fade-in":
                return By("UISystemActor", cue.Kind == "fade-out" ? "EventEventFadeOut" : "EventEventFadeIn", new("Color", cue.Value),
                    new("Length", (int)Math.Round(cue.Amount)), new("IsNoPlayAnime", false), new("IsWaitEnd", false));
            case "shake":
                return By("EventCamera", "EventTriggerRequestCameraShake", new("Pattern", Math.Max(1, cue.Value)), new("Power", (float)cue.Amount),
                    new("ApplyType", 0), new("LoopEndCount", 1), new("IsRumbleController", true));
            case "sound": return By("SoundSystemActor", "EventSoundStartSound", new("SLinkKey", cue.Name), new("IsIgnoreDucking", true));
            case "music": return By("SoundSystemActor", "EventTriggerStartBgmSimple", new("BGMName", cue.Name), new("CommandLife", 2), new("IsReleaseDucking", false));
            case "music-stop": return By("SoundSystemActor", "EventTriggerSoundStopBGM", new("BGMName", cue.Name), new("IsUseSuspendFade", false));
            case "map-music-stop":
                return By("SoundSystemActor", "EventTriggerStopInGameBgm", new("WithPlayableEvent", false), new("CommandLife", 0), new("IsImmediateOnAutoOff", false),
                    new("IsForceFadeTime", false), new("FadeType", 0), new("WaitingResumeInGameBgm", false));
            case "map-music": return By("SoundSystemActor", "EventTriggerStartInGameBgm", new("WithPlayableEvent", false), new("IsFadeIn", false), new("ResumeDelay", 0));
            default: return null;
        }
    }

    /// <summary>One the event makes is told from others of its actor by a name of its own.</summary>
    static string InstanceOf(CutPerformer who) => who.Made ? Regex.Replace(who.Id, @"\W", "_") : who.Instance;

    /// <summary>The actor's entry in the event's file, as the game's own flows have it.</summary>
    public static FlowActor ActorOf(string name, string instance, bool made, IReadOnlyList<string> actions)
    {
        var parameters = new List<FlowParameter>
        {
            new("EventMemberCreateMethod", made ? 1 : 0), new("IsBindNearestActor", false), new("IsGrounding", false), new("IsWorld", false),
            new("UseEventModelAnime", Unused), new("UseEventAS", Unused),
        };
        if (name == LinkActor)
        {
            parameters.Add(new("ExceptionalBindType", 4));
            parameters.Add(new("BindTargetActorNameComponent", "Player"));
            foreach (string part in new[] { "Weapon", "Shield", "Bow" })
            {
                parameters.Add(new($"EquipmentUser_{part}", ""));
                parameters.Add(new($"EquipmentUser_{part}_EquipmentState", 0));
            }
            foreach (string part in new[] { "ArmorHead", "ArmorUpper", "ArmorLower" }) parameters.Add(new($"EquipmentUser_{part}", ""));
        }
        else if (name is "EventCamera" or "Npc_Navi") parameters.Add(new("ExceptionalBindType", 3));
        return new FlowActor(name, instance, "", actions, [], parameters);
    }

    // ---- for the mod's own script ----

    /// <summary>What the script is told of a cue, or null for one it can do nothing about.</summary>
    public static string? Code(CutCue cue, Func<double, string> number, Func<string, string> quote)
    {
        string head = $"{{ at: {number(cue.Time)}, do: {quote(cue.Kind)}, name: {quote(cue.Name)}";
        switch (cue.Kind)
        {
            case "moment" or "own-sound": return head + " }";
            case "number" when CutLive.NumberOf(cue.Live) is { } live: return $"{head}, live: {quote(live)} }}";
            case "flag" or "number" or "add": return $"{head}, value: {cue.Value.ToString(CultureInfo.InvariantCulture)} }}";
            default: return null;
        }
    }
}
