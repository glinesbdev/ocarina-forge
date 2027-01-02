using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>What a sword, a shield or a tunic of the author's own has beside what every item has: what it does in Link's hands, who wears it and where he finds it, and a shape of its own (<see cref="GearShapes"/>).</summary>
public partial class ItemSettings
{
    const string Shapes = "Shape", SheathPictures = "Its sheath's pictures", Empty = "Where the game has nothing";
    const string WornYoung = "Young Link", WornGrown = "Grown-up Link", WornBoth = "Both";

    static string TitleOf(GearKind kind) => kind switch { GearKind.Sword => "Sword", GearKind.Shield => "Shield", _ => "Tunic" };

    void AddGear(List<InspectorField> fields, OwnItem own, OwnItemEdits edits, OwnItemFacts item, DumpFolder dump)
    {
        // (the scene may have been changed since by an undo, or by another program)
        GearShapes.Renew(Project, own.Id, dump);
        var facts = GearFacter.Read(dump, own.From)!;
        var gear = GearEdits.Read(Project, own.Id);
        AddDoes(fields, own, facts, gear, dump);
        AddWorn(fields, own, edits, item, facts, gear, dump);
        if (facts.Kind == GearKind.Tunic)
        {
            AddTunicLook(fields, own, edits, gear, dump);
            return;
        }
        AddShape(fields, own, facts.Kind, dump);
        AddGearLook(fields, own, edits, facts, gear, dump);
        GearShapes.Follow(Project, own.Id, dump);
    }

    void AddDoes(List<InspectorField> fields, OwnItem own, GearFacts facts, GearEdits gear, DumpFolder dump)
    {
        string section = TitleOf(facts.Kind), name = Called(dump, own.From);
        fields.Add(Note(section, "does", facts.Kind == GearKind.Tunic ? GearTunic.Does(GearTunic.Kept(facts, gear)) : facts.Does));
        fields.Add(Note(section, "story", facts.Story));
        if (facts.Kind == GearKind.Tunic) AddEffects(fields, section, facts, gear, name);
        else if (facts.Kind == GearKind.Sword)
        {
            string others = string.Join(", ", GearFacter.Donors(dump).Select(item => GearFacter.Read(dump, item)!).Where(other => other.Kind == GearKind.Sword).Select(other => $"the {Called(dump, other.From)} {other.Strength}"));
            fields.Add(Number(section, "strength", "Strength", $"How much a hit takes off. The game's have: {others}. A jump and a spin take off more, as with the game's.", GearEdits.StrengthKey, gear.Strength, facts.Strength, 1, GearEdits.MostStrength));
            if (facts.Hit is { } hit && gear.ReachOf(dump, Project, own.Id, facts) is { } reach)
                fields.Add(new InspectorField(section, "reach", "Reach", FormattableString.Invariant($"How far from Link's hand it hits. The {name} does to {hit.Reach:0.##} m. Not chosen, one with a shape of its own hits as far past its tip as that one does. ")
                    + $"The node {GearShapes.Reach} in the scene of its shape is the same number, with a handle.")
                {
                    Type = Variant.Type.Float, Hint = PropertyHint.Range, HintText = FormattableString.Invariant($"{GearEdits.LeastReach},{GearEdits.MostReach},0.01,suffix:m"),
                    Get = () => reach,
                    Set = value => Set("Change reach", GearEdits.ReachKey, Math.Round(value.AsDouble(), 2)),
                    Revert = () => Set("Change reach", GearEdits.ReachKey, null),
                    Changed = () => gear.Reach is not null,
                });
            else fields.Add(Note(section, "no_reach", $"How far it hits is as with the {name}: the game's file says it in a way Forge does not know."));
        }
        else if (facts.Large is not null && gear.Ages(facts).Young)
            fields.Add(new InspectorField(section, "fits_young", "Fits young Link", $"The {name} is too large for him: he has it on his back, with his sword drawn too, and crouches under it. Ticked, he holds this one on his arm and stands behind it, as he does with the Deku Shield.")
            {
                Type = Variant.Type.Bool, Get = () => gear.Fits,
                Set = value => Set("Change whether it fits young Link", GearEdits.FitsKey, value.AsBool() ? true : null),
                Revert = () => Set("Change whether it fits young Link", GearEdits.FitsKey, null), Changed = () => gear.Fits,
            });
        AddRefused(fields, section);
    }

    /// <summary>What the Equipment page has of it: for which Link, and in which square.</summary>
    void AddWorn(List<InspectorField> fields, OwnItem own, OwnItemEdits edits, OwnItemFacts item, GearFacts facts, GearEdits gear, DumpFolder dump)
    {
        var (grown, young) = gear.Ages(facts);
        string usual = GearEdits.WornBy(facts.Grown, facts.Young);
        if (facts.Kind == GearKind.Tunic) fields.Add(Note(Bag, "worn_by", "It is for grown-up Link. The game has no model of a tunic for young Link."));
        else fields.Add(new InspectorField(Bag, "worn_by", "Worn by", $"Who can put it on. The {Called(dump, own.From)} is for {Who(usual).ToLowerInvariant()}.")
        {
            Choices = [("", [WornYoung, WornGrown, WornBoth])],
            Get = () => Who(GearEdits.WornBy(grown, young)),
            Set = value => Wear(value.AsString() switch { WornYoung => GearEdits.ByYoung, WornGrown => GearEdits.ByGrown, _ => GearEdits.ByBoth }),
            Revert = () => Wear(null),
            Changed = () => gear.Worn.Length > 0,
        });
        var squares = GearFacter.Squares(dump).Where(square => square.Kind == facts.Kind).ToList();
        bool tunic = facts.Kind == GearKind.Tunic;
        // (a tunic is in that of the one it is made from until another is chosen)
        string first = tunic ? squares.FirstOrDefault(square => square.Actors.Contains(own.From)) is { } its ? With(its) : "" : Empty;
        string With(GearSquare square) => $"With the {Called(dump, square.Actors[0])}";
        fields.Add(new InspectorField(Bag, "square", "Square", $"Where it is on the Equipment page of the + menu, where Link puts it on. The page has {squares.Count} squares for {TitleOf(facts.Kind).ToLowerInvariant()}s, and a mod cannot add one. "
            + "Each shows the first thing in it that he has and may wear.")
        {
            Choices = [("", tunic ? [] : [Empty]), (tunic ? "" : "In the square of another", [.. squares.Select(With)])],
            Get = () => squares.FirstOrDefault(square => square.Actors.Contains(gear.Square)) is { } chosen ? With(chosen) : first,
            Set = value => Set("Change square", GearEdits.SquareKey, value.AsString() == first ? null : squares.FirstOrDefault(square => With(square) == value.AsString())?.Actors[0]),
            Revert = () => Set("Change square", GearEdits.SquareKey, null),
            Changed = () => gear.Square.Length > 0,
        });
        AddBefore(fields, gear, squares.FirstOrDefault(square => square.Actors.Contains(gear.Square.Length > 0 ? gear.Square : tunic ? own.From : "")), grown, young);
        var places = GearFacter.Places(dump, Project, OwnItems.All(Project).Where(other => GearFacter.KindOf(other.From) is not null));
        var said = GearFacter.Shown(dump, own.Id, facts.Kind, places);
        for (int at = 0; at < said.Count; at++) fields.Add(Note(Bag, $"shown_{at}", said[at], warning: said[at].Contains("this one is not shown", StringComparison.Ordinal)));
        fields.Add(Note(Bag, "puts_on", "Link puts it on there himself. A rule or a conversation can give it to him, and not put it on him."));
        AddPrices(fields, edits, item);
        AddRefused(fields, Bag);

        static string Who(string worn) => worn switch { GearEdits.ByYoung => WornYoung, GearEdits.ByGrown => WornGrown, _ => WornBoth };
        void Wear(string? worn) => Set("Change who wears it", GearEdits.WornKey, worn == usual ? null : worn);
    }

    void AddShape(List<InspectorField> fields, OwnItem own, GearKind kind, DumpFolder? dump)
    {
        string scene = GearShape.Scene(own.Id);
        bool has = GearShape.Has(Project, own.Id);
        fields.Add(has
            ? new InspectorField(Shapes, "open", "Open its shape", $"{scene}: put meshes under its nodes, and move, turn and scale them as in any scene. Saved, it is what your mod has.")
                { Press = _ => EditorInterface.Singleton.OpenSceneFromPath(scene) }
            : new InspectorField(Shapes, "make", "Make a shape of its own", $"Makes {scene} and opens it, with the game's own in it to line yours up with.")
            {
                Press = _ =>
                {
                    ModFileWatch.Step(UndoRedo, $"Make a shape: {File.Name}", ScenePath(own), () => GearShapes.Make(Project, own.Id, dump));
                    Seen();
                    EditorInterface.Singleton.OpenSceneFromPath(scene);
                },
            });
        const string tip = "Takes a .glb, .gltf or .obj file as it is. One from outside your project is copied into the item's folder. It takes the place of what was there.";
        fields.Add(kind == GearKind.Sword
            ? new InspectorField(Shapes, "choose", "Choose a mesh file", tip) { Menu = [ForSword, ForSheath], Press = chosen => Ask(own, chosen == ForSheath ? GearShape.Sheath : GearShape.Sword, dump) }
            : new InspectorField(Shapes, "choose", "Choose a mesh file", tip) { Press = _ => Ask(own, GearShape.Shield, dump) });
        if (!has) fields.Add(Note(Shapes, "none", "It has the shape of the game's. A shape of your own can be a model you have, or boxes and cylinders put together in Godot."));
        else
        {
            foreach (string part in GearShape.Parts(kind))
                if (GearShape.Mesh(Project, own.Id, part) is { } mesh)
                    fields.Add(Note(Shapes, $"made_{part}", FormattableString.Invariant($"{part}: {mesh.Triangles:N0} triangles, {mesh.Max.X - mesh.Min.X:0.##} m wide, {mesh.Max.Z - mesh.Min.Z:0.##} m long.")));
                else if (part == GearShape.Sheath) fields.Add(Note(Shapes, "no_sheath", "Its sheath is the game's: that of what it looks like."));
                else fields.Add(Note(Shapes, $"no_{part}", $"Nothing is under {part} yet, so it has the shape of the game's."));
            var said = GearShapes.SaidOf(own.Id);
            for (int at = 0; at < said.Count; at++) fields.Add(Note(Shapes, $"said_{at}", said[at], warning: true));
            fields.Add(Note(Shapes, "back", "To have the game's shape again, delete shape.tscn in FileSystem."));
        }
        AddRefused(fields, Shapes);
    }

    const string ForSword = "For the sword", ForSheath = "For its sheath";

    static string ScenePath(OwnItem own) => $"{OwnItems.Folder}/{own.Id}/{GearShape.File}";

    /// <summary>Has Godot look for new files, and the rows here show what is there now.</summary>
    static void Seen()
    {
        EditorInterface.Singleton.GetResourceFilesystem().Scan();
        if (ModFileWatch.Current is { } watch)
            foreach (var rows in ModFileWatch.Users(watch).OfType<FieldsPanel>()) rows.Later();
    }

    void Ask(OwnItem own, string part, DumpFolder? dump)
    {
        var dialog = new EditorFileDialog
        {
            Name = "ChooseShape", Title = $"Choose the mesh of the {part.ToLowerInvariant()}", Access = EditorFileDialog.AccessEnum.Filesystem, FileMode = EditorFileDialog.FileModeEnum.OpenFile,
            Filters = ["*.glb,*.gltf,*.obj ; Meshes"], CurrentDir = Project,
        };
        EditorInterface.Singleton.GetBaseControl().AddChild(dialog);
        dialog.FileSelected += async file =>
        {
            var toasts = EditorInterface.Singleton.GetEditorToaster();
            try
            {
                toasts.PushToast(await GearShapes.Choose(Project, own.Id, part, file, dump, UndoRedo));
                Seen();
                EditorInterface.Singleton.OpenSceneFromPath(GearShape.Scene(own.Id));
            }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException or ImportException)
            {
                toasts.PushToast($"{System.IO.Path.GetFileName(file)} was not used: {ex.Message.TrimEnd('.')}.", EditorToaster.Severity.Error);
            }
        };
        dialog.VisibilityChanged += () => { if (!dialog.Visible) dialog.QueueFree(); };
        dialog.PopupCenteredRatio(0.6f);
    }

    void AddGearLook(List<InspectorField> fields, OwnItem own, OwnItemEdits edits, GearFacts facts, GearEdits gear, DumpFolder dump)
    {
        string body = facts.Kind == GearKind.Sword ? GearShape.Sword : GearShape.Shield, usual = $"{InGame} ({Called(dump, own.From)})";
        bool shaped = GearShape.Mesh(Project, own.Id, body) is not null, sheathed = facts.Kind == GearKind.Sword && GearShape.Mesh(Project, own.Id, GearShape.Sheath) is null;
        var others = GearFacter.Donors(dump).Where(item => item != own.From && GearFacter.KindOf(item) == facts.Kind).ToList();
        // (with a shape of its own, it is only the sheath's look that is chosen here)
        if (!shaped || sheathed)
        {
            fields.Add(new InspectorField(Look, "looks_like", shaped ? "Its sheath is that of" : "Looks like", shaped ? "The sword has a shape of its own. Its sheath is that of one of the game's, until you give it one in the scene."
                : $"Another {TitleOf(facts.Kind).ToLowerInvariant()} of the game's{(facts.Kind == GearKind.Sword ? ", with its sheath" : "")}. What it does stays as it is.")
            {
                Choices = [("", [usual]), ("Another of the game's", [.. others.Select(item => Called(dump, item))])],
                Get = () => edits.Look.Model is { } model ? Called(dump, model) : usual,
                Set = value => Like(others.FirstOrDefault(item => Called(dump, item) == value.AsString())),
                Revert = () => Like(null),
                Changed = () => edits.Look.Model is not null,
            });
            AddRefused(fields, Look);
        }
        if (!shaped && edits.Look.Model is null)
            AddPictures(fields, Pictures, own, dump, own.From, edits.Look, (texture, png, fromGame) => Paint(own, texture, png, fromGame), look => KeepLook("Change picture", look));
        if (sheathed && (GearFacter.Read(dump, edits.Look.Model ?? own.From) ?? facts).Sheath is { Length: > 0 } sheath)
            AddPictures(fields, SheathPictures, own, dump, sheath, gear.Sheath, (texture, png, fromGame) =>
            {
                KeepSheath(GearEdits.Painted(Project, own.Id, texture, png, fromGame));
                EditorInterface.Singleton.GetResourceFilesystem().Scan();
            }, KeepSheath);

        void KeepSheath(ActorLook look) => Set("Change sheath's picture", GearEdits.SheathKey, OwnItemEdits.LookNode(look));
        // (the pictures of one sheath are of no use to another)
        void Like(string? model) => ModFileWatch.Step(UndoRedo, $"Change look: {File.Name}", [File.Path, $"{OwnItems.Folder}/{own.Id}/{own.Id}.tscn"], () =>
        {
            OwnItems.Set(Project, own.Id, OwnItemEdits.LookKey, OwnItemEdits.LookNode(model is null ? ActorLook.None : ActorLook.None with { Model = model }));
            OwnItems.Set(Project, own.Id, GearEdits.SheathKey, null);
            if (System.IO.File.Exists(OwnItems.Disk(Project, own.Id, own.Id + ".tscn"))) OwnItemGroundMaker.Make(Project, own.Id);
        });
    }

    static string Called(DumpFolder dump, string actor) => OwnItemFacter.NameOf(dump, actor) is { Length: > 0 } name ? name : actor;

    // ---- its picture

    void AddDrawn(List<InspectorField> fields, OwnItem own) => fields.Add(new InspectorField(Item, "draw", "Make a picture of it", (GearFacter.KindOf(own.From) == GearKind.Tunic ? "Forge draws a tunic in the colour you gave it, with the shadow under it. It is the file "
        : "Godot draws the shape you gave it, as the game has its own in the bag, with the shadow under it. It is the file ")
        + $"{GearIcon.File} in the item's folder, and is the icon from then on. Press it again once the {(GearFacter.KindOf(own.From) == GearKind.Tunic ? "colour" : "shape")} has changed.")
    {
        Press = _ =>
        {
            if (GearFacter.KindOf(own.From) == GearKind.Tunic) { DrawTunic(own); return; }
            if (GearShapes.Body(Project, own.Id) is not { } body)
                throw new InvalidOperationException("It has no shape of its own yet, and a picture of the game's would be the game's art, which a mod must not hold. Make it a shape first, or give it a picture of yours.");
            if (!Thumbnails.CanDraw)
            {
                body.Free();
                throw new InvalidOperationException("This Godot runs without a screen, so it draws nothing.");
            }
            Draw(own, body, GearFacter.KindOf(own.From)!.Value);
        },
    });

    async void Draw(OwnItem own, MeshInstance3D body, GearKind kind)
    {
        var toasts = EditorInterface.Singleton.GetEditorToaster();
        try
        {
            if (await GearPortrait.Of(body, kind) is not { } made) { toasts.PushToast($"{own.Id}: Godot drew nothing.", EditorToaster.Severity.Warning); return; }
            string icon = GearIcon.Keep(Project, own.Id, made);
            Set("Change icon", OwnItemEdits.IconKey, icon);
            toasts.PushToast($"{own.Id} has a picture of its shape.");
            Seen();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException) { toasts.PushToast($"{own.Id} has no new picture: {ex.Message}", EditorToaster.Severity.Error); }
    }
}
