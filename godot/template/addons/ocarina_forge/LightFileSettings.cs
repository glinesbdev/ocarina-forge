using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The rows of a light of the author's own: a time of its day, and the values it has then.</summary>
[Tool]
public partial class LightFileSettings : FileSettings
{
    const string Light = "This light";

    private protected override IEnumerable<InspectorField> Rows()
    {
        var light = OwnLights.Read(Project, File.Name);
        if (MapLightView.Current is not { GameFiles: { } game } view) return [Note(Light, "why", "The game's light cannot be read.", warning: true)];
        if (MapLightFiles.Of(game, light.From) is not { World.Length: > 0 } of || LightWorld.Read(game, of.World) is not { } world || OwnLights.Moments(world) is not { Count: > 0 } moments)
            return [Note(Light, "why", $"It is made from {light.From}, and the game has no light of a place of that name. No map gets it.", warning: true)];
        var moment = OwnLights.At(moments, world, view.Hour, view.Cloudy)!;
        var before = new LightValues(game.Read(moment.Palette) ?? []);
        var changes = light.Times.GetValueOrDefault(moment.Key);
        var now = changes is null ? before : new LightValues(LightFiles.Over(before.All, OwnLights.Changed(before, changes)));

        var fields = new List<InspectorField> { InspectorField.Fixed(Light, "from", "Made from", light.From, "The place whose light it is where nothing is changed.") };
        if (moments.Count > 1)
            fields.Add(new InspectorField(Light, "time", "Time of day", "What is below is for this time. The open map is shown at an hour of it. A star is at each time with something changed.")
            {
                Choices = [("", [.. moments.Select(Word)])], Get = () => Word(moment),
                Set = value => { if (moments.Find(item => Word(item) == value.AsString()) is { } chosen) view.Look(hour: chosen.Hour, cloudy: chosen.Cloudy); },
            });
        if (!view.Shows(File.Name)) fields.Add(Note(Light, "unseen", "The open map does not have this light, so you do not see it. Select the map's first node and choose it at Looks like."));
        foreach (string lost in light.Times.Keys.Where(time => moments.All(item => item.Key != time)))
            fields.Add(Note(Light, "lost" + lost.Replace('/', '_'), $"It has changes for {lost}, and {light.From} has no such time. They are left out.", warning: true));
        AddRefused(fields, Light);
        foreach (var rows in LightRows.Of(before).GroupBy(row => row.Section))
        {
            fields.AddRange(rows.Select(Field));
            if (rows.Any(row => changes?.ContainsKey(row.Path) == true && LightRows.Unseen(now, row)))
                fields.Add(Note(rows.Key, "nothing", rows.Any(row => row.Thin) ? "This mist is as thin as none, so its colour is not seen. Make it thicker: a lower number at Thinness."
                    : "The strength is 0, so the colour is not seen. Give it one: the row below it.", warning: true));
            AddRefused(fields, rows.Key);
        }
        return fields;

        string Word(LightMoment item) => light.Times.ContainsKey(item.Key) ? item.Word + " *" : item.Word;

        InspectorField Field(LightRow row)
        {
            object was = LightRows.Value(before, row), value = LightRows.Value(now, row);
            string tip = $"{row.Tip}\n{(was is double number ? $"As before: {number:0.###}." : "The arrow puts it back as before.")}";
            return new(row.Section, row.Path.Replace('/', '_'), row.Label, tip)
            {
                Type = row.Colour ? Variant.Type.Color : Variant.Type.Float, Hint = row.Colour ? PropertyHint.ColorNoAlpha : PropertyHint.Range,
                HintText = row.Colour ? "" : FormattableString.Invariant($"{row.Least},{row.Most},{row.Step},or_greater,or_less"),
                Get = () => value is LightColour colour ? Screen(colour) : Variant.From((double)value),
                Set = given => Put(row, moment, row.Colour ? Of(given.AsColor()) : given.AsDouble(), was),
                Changed = () => changes?.ContainsKey(row.Path) == true, Revert = () => Put(row, moment, null, was),
            };
        }
    }

    void Put(LightRow row, LightMoment moment, object? value, object was)
    {
        // (what is as before needs no saying)
        if (value is LightColour a && was is LightColour b ? Screen(a).IsEqualApprox(Screen(b)) : value is double x && was is double y && Math.Abs(x - y) < 1e-6) value = null;
        Keep($"{row.Section}, {row.Label.ToLowerInvariant()}, {moment.Word.ToLowerInvariant()}", () =>
        {
            var light = OwnLights.Read(Project, File.Name);
            light.Set(moment.Key, row.Path, value);
            OwnLights.Save(Project, File.Name, light);
        });
        MapLightView.Current?.LightChanged(File.Name);
    }

    static LightColour Of(Color colour) => LightColour.FromScreen(colour.R, colour.G, colour.B);

    static Color Screen(LightColour colour)
    {
        var seen = colour.Screen();
        return new Color((float)seen.R, (float)seen.G, (float)seen.B);
    }
}
