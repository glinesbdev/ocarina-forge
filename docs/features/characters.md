# Characters: the tab, their look and their clips

### The Character tab

A **Character** tab beside 2D, 3D and Forge outlines what one character of the game can do, in one place.
It is read only: each section links to the tab that edits it.
It is a plugin of its own, `addons/ocarina_forge_characters` (a plugin has one main screen); Ocarina Forge's plugin switches it on in a project that lacks it, and a refresh of the addon copies it.
A project with no maps (a models-only project) has no tab.

- **List:** every person (`Npc_`, `Shop_`), enemy and animal that some map of the dump places, found by reading the placements of every map once (about 2 seconds for the full game, off the editor's thread).
  Filter by name or by kind.
- **Maps:** each map that places the character, its age (child, adult, shared) and how many times.
- **Dialog:** the conversations the game starts for it (the same lookup as **Selected actor** in the [Forge tab](conversations-and-dialog.md#the-games-conversations-in-the-forge-tab): its schedule's events, and the flow of its own name), when each starts, how many lines it says, and the first lines in English in the order they are said.
  **Open conversation** shows it in the Forge tab.
  A conversation your project changes (`mod/flows`) says so.
- **Behaviour:** what the dump says the actor does besides talking: the behaviour trees (AINB files) its components name (main action, special action, brain, utility) and the ones its pack carries (event actions, modules, action sequences).
  Each tree folds open to show where it can start (its commands: for a person Wait, Walk, Sleep, Turn, Talk and so on), a count of what its nodes do in plain words ("one shot: set non struct game data bool") and the flags and numbers it names.
  Read only: Forge has an AINB reader and no writer.
  Shared trees (`NpcCommon...`) belong to many actors.
  See [Behaviour and logic files](../formats/behaviour-and-logic.md#behaviour-and-logic-files).
- **Changing a tree's constants:** the trees of the actor's own pack (its event tree, say, or a module) fold open to a list of their constants: each node's parameters, and inputs that no other node, blackboard entry or expression feeds (int, bool, float, text, three numbers).
  Choose one, type a value, **Change**; **Put back** returns the game's value.
  Changes are kept in `mod/characters/<actor>.edit.json` (names and your values only).
  **The panel says which actors an edit reaches**: it is made in the tree's *file*, and every actor whose pack has that file gets the change (`AI/NpcKokiri.event.root.ainb` is in 36 actors' packs, among them the Kokiri NPCs, the shopkeepers and `Npc_EventStarter`).
  An export writes that file into the mod by Longshot's own rule for pack members (`romfs/Pack/Actor/<actor>.pack.zs/AI/<tree>.ainb`, which Longshot puts into every pack that has a member of that path; see Longshot's files.md, "Pack members by their path").
  The file is the game's tree with **only the changed constants' bytes different**: same name, same place, same length, so no reference, component, size table entry or content module is involved.
  It is a changed copy of a game file, so it needs **Use game files where patches cannot** (on by default), and the export warns not to share the mod.
  A text can only become a text the file already holds (a new one would make the file longer).
  A tree that is not byte-identical in every actor that has it is left out, with the actors named.
  Put back, or removing every change of a tree, makes the next export leave the file out and remove it from the mod folder.
  Not editable: node links, new nodes, bound inputs, blackboard defaults, and the shared trees of the shared AI pack (the tab lists only trees of the actor's own pack).
  **Not yet seen working in the game** (the earlier way, a content module with `changeActor` and `tree()`, crashed the game and was removed: see [formats.md](../formats/behaviour-and-logic.md#behaviour-and-logic-files)); an export also removes the `src/forge-content.ts` and the `content`/`content.add` lines an earlier export wrote.
- **React in a script:** the flags and numbers a tree names (the lines "sets flag Shop_SelectItemIndex" under a tree's name) each have a **React in a script** button.
  It makes a script of its own in the mod, `mod/src/hook-<flag>.ts`, which listens with `flagChanged.on(fn, { flag })` (guarded by `flags.has`, and asked again at each map load, since the game's flags exist only after the first map) and calls a `react(previous, value)` function that logs the change: replace its body with what should happen.
  `main.ts` gets one `import` line for it (and is made when the mod has none); `state.read` is ticked.
  A hook that exists is shown, never overwritten, so a script you changed is safe.
  It opens in the Forge tab.
  The game's own flags were heard in the game for the Kokiri shop (`Shop_IsUpdatableStockNumDisplay`, `Shop_SelectItemIndex`, `Shop_SelectItemPrice`) and `PlayerStatus.*`; another name may not be one the game's flag table has, in which case the hook only waits (and `flags.has` says so).
  It reads the flag; it does not change the tree.
- **React with a block:** the button beside it adds a rule for the flag to the mod's [Blocks](blocks.md) and shows it in the Forge tab.
- **Scripts:** the lines of `mod/src` that name the character or one of its flows as a whole word (at most 60), each a link that opens the file at that line in the Forge tab.
  It is a text search, so a script that reaches the character another way (by a prefix, say) is not listed.
- **Animations:** the clips of its model, as the importer reads them (the model's own and the animation files the actor names), with length in frames and seconds at the game's 60 frames a second, and whether the clip loops; a filter box narrows the list.
  **Play in Godot's animation editor** (and double-clicking a clip) opens the actor's model scene (`res://models/<actor>/<actor>.tscn`, which exists when a map of the project places the actor) and selects its AnimationPlayer, so the editor's own Animation panel plays the clip; Forge draws no player of its own.
  An actor with no model in the dump says so.
- **Your clips:** under the game's clips, the clips your project makes for the actor, made and played in Godot's own Animation panel and exported in place of the game's clips of the same name.
  See [Your own clips](#your-own-clips).
- **Also shown:** whether its schedule has it walk a rail, and the gait.
- **Not in it yet** (the sections but Animations are read only): opening the character's map in the editor, changing what a character does.
  Events a map's logic starts are not listed (see [Conversations](conversations-and-dialog.md#conversations)).

Command line: `ocarina-forge-godot character <dump>` lists the characters and their map counts; `character <dump> <actor> [--project <dir>]` prints the same sections for one.
`behaviour <dump>` reads every AINB file of the dump and counts the ones that could not be read; `behaviour <dump> <actor>` outlines the actor's trees; `behaviour <dump> <actor> <pack member>` prints one file of its pack (`... <tree> constants` lists a tree's constants and the component that names it; `... export <projectDir>` lists the tree files the project's changes make).

Code: `Forge.Project/CharacterProfile.cs` (`CharacterIndex`, `CharacterProfiles`), reusing `CharacterTalks.cs`, `GameFlow.cs`, `ModScripts.cs` and the importer's `ModelLocator` and `AnimationLocator`; addon `ocarina_forge_characters/CharacterPlugin.cs` and `CharacterWorkspace.cs`; `DialogWorkspace.OpenFlow`, `ScriptsWorkspace.OpenScript` and `ScriptsWorkspace.AddBlock` are what its links call.
Tests: `CharacterProfileTests.cs`, `ActorBehaviourTests.cs`, `CharacterEditsTests.cs`, `AinbTests.cs` (in the importer's tests, on a synthetic tree, `SyntheticAinb`) and `CharacterWorkspaceTests.cs` (one headless editor start that opens the tab, chooses a character and follows both links).

### A character's look

This changes the game's own character everywhere.
For a character of your own that begins as a copy of one, see [Your own actors](your-own-actors.md).

The Character tab's **Sounds** section has it sound like another actor: see [Music and sound](music-and-sound.md#an-actor-that-sounds-like-another).

Link has a file of his own, which changes all his figures at once: see [Link's look](links-look.md).

The Character tab's **Look** section changes how every one of a game actor looks, through Longshot's `changeActor` (the game's own actor, wherever the game places it; after the game's next start):

- **Another character's model:** type a character's name (the box suggests the characters the maps place) or a model's (`Octorok`, or `<project>.<fmdb>`), then **Use this model**.
  Longshot refuses a model whose skeleton lacks a bone the actor uses, and with it **the actor's whole `changeActor`, its clips too** (a game run, 2026-12-19: Talon's model on Malon, refused for 80 hair, bandana and necklace bones her animations move and `Ph_Skirt` her physics names; her dance was lost with it).
  So Forge checks as Longshot does (`ActorLooks.UsedBones`, `Fit`): the bones the actor's clips move, and the values under any key with `Bone` in it in its component files, following the files they refer to (`Phive/HelperBoneParam/...`), each counted only when the actor's own model has it.
  A model that does not fit is refused in the tab, and left out of an export (the clips stay).
  **Find models that fit** reads every character's model the maps place (about 80 s the first time; the skeletons are kept for the session) and lists those that fit, marking a model the actor already wears ("the same model: colours only": Kokiri 007's and 008's are one, and a game run, 2026-12-20, showed the swap but no visible change); Use this model says so too.
  On the full game (2026-12-19): unique characters such as Malon have none, as their clips move bones of their own; the generic townspeople take many of each other's models (`Npc_Hylia_002_Child` 59), and animals their own kind's (cows, cuccos, dogs, frogs, horses).
  **The chosen character's colour variation comes with its model**: characters that share a model differ by a variation frame (Kokiri 007 and 008: [formats.md](../formats/actors-and-parameters.md#a-models-colour-variation)), which `modelOf` leaves as the actor's own, so Forge also writes `components: { ModelInfo: { "ModelVariationAnims/0/Frame": ... } }` and the same in `rows` (a game run, 2026-12-19: 007's model on 008 without it changed nothing).
  Exported as `model: modelOf("<name>")` (imported as `gameModel`, since the ground pickups' lines import `modelOf` too).
  Nothing of the game ships.
- **Your pictures on its own model:** the list is the texture names its model's materials give, the colours first, each marked with what its name's ending says it holds (`_Alb` colour, `_Nrm` bumps, `_Rgh` roughness, `_AO` shading, `_Emm` glow, `_Thc` skin thickness, `_Mtl` metal; no mark for an ending Forge has no word for).
  A picture shows as itself on a colour; on bumps or thickness it only changes how the light falls, and the tab says so when you choose one.
  Choose one, then **Use a PNG for the chosen texture…** (any size; the game's own is the one its UVs were painted for), or **Start from the game's picture**, which saves the project's copy of that texture as a PNG to paint over.
  **Give the chosen texture back the game's picture** drops it.
  Exported as `skin: { "<texture>": "skins/<actor>/<texture>.png" }`; Longshot makes the game's textures of the PNGs on the player's PC, BC7 in the texture's own colour space.
- **One or the other:** Longshot refuses a `changeActor` with both `model` and `skin`, and an own mesh renames the model a skin would rename too, so choosing one of the three drops the others (the files stay).
  **Back to the game's look** drops them all.
- **Your own mesh** (Preview; seen in the game on 2026-12-21 with Longshot nightly-1759: Fado given a ball with a nose, on Waist, was drawn as the ball with his cloth texture, standing where he stands): **Use your own mesh (OBJ, glTF)…** puts your mesh in place of the actor's model, in metres, Y up, its feet at 0 and facing +Z.
  A glTF is made an OBJ when it is chosen (each mesh placed by its nodes, in its rest pose) and kept as `res://looks/<actor>/mesh.obj`.
  A mesh without bone weights is **rigid**: it moves and turns with one bone, and the actor's animations do not bend it.
  The list beside the button is every bone some part of the model has vertices riding wholly on (one weight full, the others none), the body's middle first, then nearest the root (Waist or Spine on the characters tried).
  Each new vertex is a copy of such a vertex with its own place, normal, tangent and UV, so it keeps that vertex's bone index and weights as the game stores them: no knowledge of how the game maps an index to a bone is needed.
  The mesh is written into that part (with its material, so its textures through your UVs) and the model's other parts are drawn empty (one triangle of one point; their vertices stay, for the game's cloth).
  Parts drawn whole with one bone (no influences) are used only in a model with none skinned (props), and parts of one influence are not used, as where they keep their places is not known.
- **A skinned mesh** (Preview; seen in the game on 2026-12-21 with nightly-1759: a stick figure on Fado's bones, its weights in the OBJ, moved with his animations; the glTF route seen on 2026-12-22: primitives rigged in Blender 5.1 to the skeleton from "Save the model for Blender…" (Ctrl+P, With Automatic Weights), exported as a glb with the armature, bent with his animations; he talks with it, in Kokiri Forest and, 2026-12-22, in a new map: see "A character whose talk waits on its own map's flag"): a glTF whose mesh is rigged to the actor's skeleton bends with its animations.
  Save the skeleton with **Save the model for Blender…** (under Animations), bind your mesh to its bones in your program, keeping their names and rest pose, and choose the glTF.
  Its vertices are placed as Godot draws them at the skeleton's rest, and each keeps its bones by name and weights (a `vw` line a position in the kept `mesh.obj`).
  The export finds each name in the actor's skeleton, as the game or Godot names it; a bone the part does not move with gives its weight to its nearest parent that it does, and the heaviest bones up to the part's influence count (4 or 8 on the characters read) are kept.
  Unless you choose a part, the mesh goes in the one that moves with the most bones (the body's skin on Fado and Malon); a chosen part that cannot bend (each vertex on one bone, as one picked for a rigid mesh) is passed over, and the export says so.
  Export from Blender with the mesh selected as well as the armature: a glTF with no mesh is refused and the mesh you had is kept.
  Bones not in the skeleton are left out, and their vertices move with the bone chosen in that part, else the part's first bone (nearest the root: `Spine_1` on Fado's body); the export's warnings say how many.
- **Your mesh's picture** (Preview, seen in the game 2026-12-22): a glTF's picture paints the mesh when the glTF is chosen (its first material's albedo texture, or, with no texture, a swatch of its colour), kept as `res://looks/<actor>/mesh.png`; **Paint your mesh with a PNG…** chooses another, and **Your mesh in its part's own textures** drops it.
  The picture is laid on by the mesh's texture coordinates.
  The part's other maps of its own set (normals, roughness, shading, thickness) are made flat, so the game's bumps and shading for its own UVs do not show; shared ones such as skin detail stay.
  The material, and so its shader, is the part's: on Fado's body, the skin shader.
  A mesh of several materials is painted with the first's picture only, so lay its pieces out on one picture (an atlas).
  Use a flat, opaque texture, not a material's preview ball: see-through pixels are likely to be drawn in the colour stored under them, often black.
  The textures ship in the mod uncompressed (RGBA8), larger than the game's; a picture over 2048 a side is halved.
  See [formats.md](../formats/models.md#a-meshs-own-textures).
- **Your own mesh on a prop** (Preview; seen in the game on 2026-12-22 with Longshot nightly-1759: Kokiri Forest's `Obj_Pot_A_01` pots given a 0.9 m ball with a nose and a picture were drawn so, were solid to Link, were lifted without looking strange, and broke when the sword met the ball's edge, outside the old pot's; the four `Obj_TBox_A_01` chests of Mido's house were drawn as the ball too, and still gave their contents when opened, though nothing was seen to open: a rigid mesh rides one bone, here the chest's body, so it has no lid of its own; Link touched the ball's shape, not the box's): the list's **Props** kind shows the things of the world some map places whose `ActorInfo` row names a model (pots, chests, signs, furniture, items), and a prop takes a mesh and a picture as a character does.
  Every one of that prop the game places changes.
  Other actors made from it keep the game's look and collision; where the game gives them one model file that cannot be parted, they wear the mesh as well and the export names them.
  **Fit its collision to your mesh** (on by default; `"collision": "game"` in `looks/<actor>.json` when off) stretches the prop's boxes, balls, capsules, cylinders and hulls from the box its game model fills to the box your mesh fills; each keeps its kind, so a pot made a crate is still touched as a round hull.
  The export says what stays the game's: collision baked as a mesh, shapes that follow a moving bone (a chest's lid), a set shared through a parent file, and shapes of too many points.
  Chests, doors, signs and pushed blocks also have collision baked into the game's maps, so Link may still touch their old shape; pots do not.
  What a prop breaks into, and where Link's hands hold it, stay the game's.
  **After an export, the first start of the game may still show the old look:** Longshot starts with the plan it kept, sees the change, and reloads it while the game runs, but when a file needs more room than the game set aside it leaves the whole reload to the next start (log: `this reload ... waits for the next start`; seen 2026-12-22).
  Close the game and start it once more.
  **Refused:** models whose geometry is only in packed meshlets (the wooden crates `Obj_BrokenBox_A_01`, candlesticks, most pushed blocks: 98 of the 860 placed objects with a model Forge finds) and 25 others, mostly with no part whose vertices ride on one bone; the other 737 take a mesh.
  Land and buildings are not listed.
  See [formats.md](../formats/actor-files-and-changes.md#a-props-collision).
  The export ships it as the pots of 2026-12-20 were: `alias` copies the actor's model from the player's game to `Model/Forge_<actor>.<fmdb>.bfres.zs`, the mod's asset patch `romfs/<that path>.lspatch` (made against the game's file: the mesh's bytes and the moved ones only) makes the copy the mesh, and `changeActor` sets the ModelInfo's `ModelProjectName` and the `ActorInfo` row's, with the row's `ModelAabbMin`/`Max` grown to hold the mesh (never made smaller than the game's box).
  The model's own animation file, `Model/<project>.anim.bfres.zs` (Fado's holds his first pose), is aliased to `Model/Forge_<actor>.anim.bfres.zs` too, as the game may find it by the model's name.
  With both, Fado wearing a skinned stick figure talked in Kokiri Forest (2026-12-21); placed in a new map he did not, which was a flag only Kokiri Forest's logic sets, not the mesh ("A character whose talk waits on its own map's flag" under [Export a Longshot placement mod](export.md#export-a-longshot-placement-mod)).
  Nothing of the game ships, and every other actor of that model looks as it did.
  It needs a Longshot from 2026-12-18 on (nightly-1759, or v4.2.0).
  Code: `Forge.Project/ActorMeshes.cs`, `Forge.Import/Scene/ObjMesh.cs`, `BfresGeometryWriter` (`OneBoneVertices`, `Empty`, a template vertex); `docs/formats/models.md`, "Writing geometry into a shape".
- Kept in `res://looks/<actor>.json` (names and your choices) and the PNGs in `res://looks/<actor>/`, outside `mod/`, so the export writes them rather than copying the folder.
- **A picture that began as the game's** is marked with the PNG's hash when it is saved.
  Exported unchanged, it is left out (it would be the game's picture, shipped); painted over, it is exported with a warning not to share the mod.
- **Longshot's limits, checked before an export:** PNG only (a JPEG named `.png` is refused), not interlaced, at most 4096 pixels a side, at most 32 pictures an actor.
  A texture name the actor's model does not have is left out with a warning.
- **An actor whose files other actors' packs hold** (116 props and 191 characters, and some more that share a file) gets its model, pictures, clips and flag in every one of those packs, so the change shows whichever the game reads first; actors made from it keep the game's.
  Checked with Longshot's own merge on the game's packs; models, clips and a picture seen in the game (2026-12-22, nightly-1759).
  A character may be two actors that take turns on a story flag, each with its own look: Kokiri Forest's shopkeeper is `Npc_Kokiri_001_Shop_Child_ShortStock` before `Meet_DekuTree_IsAfter_Step02_Exp` and `Npc_Kokiri_001_Shop_Child` after it.
  Pictures on such an actor need a Longshot from 2026-12-18 on (nightly-1759, or v4.2.0).
  Where two of yours share one file that cannot be parted, the second is left out and the export says so.
  See [formats.md](../formats/materials-and-textures.md#bfres-materials-version-10), "An actor's files in other actors' packs", just above it.
  Code: `Forge.Project/ActorFamily.cs`.
- **One `changeActor` an actor a mod** (Longshot's rule): the look and your clips of one actor go out in one call (`ActorChanges.Module`).
  With another model, your clips must still move bones that model has.
- **Seen in the game (2026-12-20, nightly-1542):** Fado (`Npc_Kokiri_Fado_Child`, Kokiri Forest) given `Npc_Kokiri_009_Child`'s model is drawn with it: the first `changeActor` model on a character a map places (Longshot's own runs drew Link's and songs').
  Earlier runs taught the rest of this section: Talon's model on Malon was refused with her clips (the fit check), Kokiri 007's on 008 changed only a colour frame (the same model), and the Kokiri boys' models `MC_001` to `MC_004` look so alike that a swap among them is hard to see, as their colours come from a variation the receiving actor may not name.
  **Pictures on a game actor, seen in the game (2026-12-20):** Malon with a solid blue `Mt_Hair_..._Alb` and a magenta `Mt_Cloth_..._Alb` (which also colours her boots: one atlas) was drawn so, her clip file loaded in the same `changeActor` (log: `Npc_Hylia_Malon_Child's skin made: 2 textures and the model Med88d5f2_C0417d9f5.Npc_Hylia_WC_Malon_Child, 162 ms`).
  A skin makes a renamed copy of the model, so Longshot's bone check of her clips says "the model's bones not known" and lets them through.
  Godot does not show the look: the model scene keeps the game's.

Code: `Forge.Project/ActorLooks.cs` (the store, the checks, the export), `Forge.Project/ActorChanges.cs` (the content module's `changeActor` lines), `CharacterProfile.Textures`; addon `CharacterWorkspace.DrawLook`; [the export's parts](export.md#how-a-feature-puts-something-in-the-mod) `ModParts.Actors.cs` (looks) and `GodotModParts.cs` (clips), which `LongshotExport` puts into one module.
Tests: `ActorLooksTests`.

### Your own clips

A character's **Animations** section on the Character tab holds **your clips** under the game's.
Each one plays in place of the game's clip of its name (`Wait`, `Walk`...) on every one of that actor in the game, once the mod is exported and the game started again.
They are made with Godot's own animation tools; Forge adds only what Godot lacks.

**Making them:**

- **Edit your clips in Godot's animation editor** opens the actor's model scene, puts your library on its AnimationPlayer as `mod` (beside the game's library `""`) and selects the player.
  In the Animation panel: Animation > New, in the library `mod`, named as a game clip; select a bone on the skeleton and key it (the 3D view's skeleton gizmo, the Inspector's bone pose).
  Save the scene (Ctrl+S) to keep them.
  A reimport writes the model scene again without `mod`; the button puts it back.
  Your clips stay in `res://animations/<actor>.tres`, a Godot `AnimationLibrary` the generator never writes.
- **Copy the chosen game clip to yours** copies the game's clip chosen in the list above into your library under its name, to change.
  It holds the game's curves: a mod with it is for you, not to share (the export says so).
- **Save the model for Blender…** writes the model scene as a glTF with Godot's glTF exporter: the mesh on its skeleton, in the bone names your clips use.
  It is your game's model: keep it on this PC.
- **Add clips from a file…** takes a file Godot imported (a glTF, FBX or `.blend` scene, or an animation library) and copies its clips into yours, each track kept by its bone's name.
  A clip of a name you have replaces yours.
- **A humanoid's clips** (a Mixamo FBX, or any rig whose bones Godot's importer names with its humanoid profile: the file's import settings, Skeleton > Retarget > Bone Map with `SkeletonProfileHumanoid`) are **moved onto the character's skeleton** instead, by the same button.
  Choose the game clip it replaces in the list above first: a file of one clip takes that name and loops as that clip does (Mixamo names every clip `mixamo_com`; with nothing chosen it takes the file's name, to rename).
  Each of the character's main bones (hips, spine, neck, head, shoulders, arms, hands, legs, feet, toes, five fingers of three joints) turns in the world as its humanoid bone turns from its rest, keyed at 60 frames a second; the hips' movement moves the character's `Skl_Root`, scaled by the two hip heights.
  **Keep a humanoid clip's travel** keeps the hips' movement across the ground; unticked (the default) only up and down, so the character stays where the game puts it.
  The game's people share these bones' names (Malon, Kokiri, Gorons, Hylians, Impa, soldiers, Gerudo, Zoras: all 51); a character without a humanoid's body (`Skl_Root`, spine, neck, head, arms, legs) is refused with what it lacks, and a bone a character or rig lacks (a Moblin's little fingers) is left out.
  Both rigs must stand alike: Mixamo's and the game's people stand in a T-pose, up and facing as Godot imports them; a rig in another rest pose can be made to with the import option Fix Silhouette.

The list shows each clip's length, whether it loops, and two marks: **not a clip the game plays** (it is left out of the mod) and **from the game's** (not to share).

**In an export** (a current build's mods folder), for each actor with clips: Forge rebuilds the actor's skeleton in the game's bone names and rest pose (read from the dump, mapped from the Godot names by their place), keeps each clip's bone tracks, and writes them with Godot's glTF exporter.
Longshot's builder (`mod anim`, the one the check of scripts uses, or one Forge finds that has the command) writes the game's animation files from that glTF: `anims/<actor>.loop.anim.bfres` for the looping clips and `anims/<actor>.anim.bfres` for the rest.
The file holds only your curves and bone names.
Forge reads each file back and warns of a clip or a bone it lacks.
Forge marks each bone of the file whose rotation is a quaternion (bit `0x00100000`; `ActorAnimations.MarkQuaternions`), which Longshot's `mod anim` leaves out until MagicBeanDev/Longshot#4344: without it the game reads the rotations as Euler angles and the character tips over.
Forge's content module (`src/forge-content.ts`) gives the files to the actor: `changeActor({ actor, animations: [{ file, order: "last" }] })`, after the game's, so the game takes your clip where both have the name.
Longshot: [assets.md](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/main/docs/modding/assets.md#animations) ("Preview, not yet run in the game").

Left out, each with a warning: a clip whose name the actor's model has no clip of (the state machine plays only its own names), a clip longer than 1023 frames (17 s), a clip that moves no bone of the skeleton.
Tracks other than a bone's position, rotation and scale are dropped from a clip, with a warning.
A project with its own content module, or a mods folder for an older build, gets no clips (Forge does not write into your module).
No builder with `mod anim`: the clips are left out and the export says so.

**Godot's own tools, and where Forge cannot use them:**

| Step | Godot's own | Forge's, and why |
|---|---|---|
| Make, key and play a clip | the Animation panel, the skeleton gizmo, AnimationPlayer | - |
| Keep the clips | an `AnimationLibrary` resource | - |
| Bring clips from Blender, Maya... | Godot's importer (glTF, FBX, `.blend`) | Forge moves the clips onto the actor's skeleton by bone name: the game's skeletons (cuccos, Octoroks, people) are each their own. |
| Bring a humanoid's clip (Mixamo) | Godot's importer, and its BoneMap to `SkeletonProfileHumanoid` to name another rig's bones | Godot retargets at import, between skeletons both imported with one profile. A game character's skeleton is built by Forge, not imported, so Forge does the retarget step itself (`HumanoidRetarget`), reading Mixamo's names or the profile's. |
| Give another program the skeleton | Godot's glTF exporter | - |
| Write the game's file | - | Longshot's `mod anim` turns the glTF into the game's `.anim.bfres`. Godot has no BFRES writer, and Forge cannot carry Longshot's (GPL-3), so it runs it as a program. |
| Give the clip to the actor | - | Longshot's `changeActor({ animations })` in Forge's content module; for an actor whose files other packs hold, the file in `romfs/Model/` and its name in the actor's Animation component. |
| Loops | a clip's loop mode | Longshot marks every clip of a file looping or not, so Forge writes two files. A back-and-forth (ping-pong) loop plays from the start again in the game. |
| Tracks | any property, method, audio, blend shape, Bezier | Only bone position, rotation and scale reach the game. |
| Clip names | any | Only names the actor's animation state machine plays. New names need a state machine writer (ASB), which Longshot lacks. |
| Frames | seconds | The game's files are frames, played at 60 a second (`mod anim --fps 60`; `mod anim`'s own default, 30, made a clip play twice as fast: a game run, 2026-12-19). Forge reads the game's clips into Godot at the same rate, so a clip shows in the editor at the game's speed. A project built before has its game clips at 30 (half speed): build it again before copying a game clip; an older copy is warned of at export. |
| Preview | AnimationPlayer in the editor | The game blends clips through its state machine, which the editor does not have: a clip is seen alone. |
| Bone scale | per bone | Godot has no segment scale compensation. Forge bakes it into the game's clips it shows, so a copied clip that scales a parent bone may differ in the game. Untried. |

**Checked in the game (2026-12-19, `Npc_Hylia_Malon_Child`'s `Def_Wait` on a new map):** a clip plays, after the game's next start, when its file comes **last** in the actor's `AnimationResources`; put first (Longshot's default, as its example does), the game's own clip of that name played.
Forge writes `{ file, order: "last" }`.
**A humanoid's clip, checked in the game (2026-12-19):** Mixamo's "Silly Dancing" moved onto Malon (51 bones, her bones' directions within 5 degrees of the dancer's on average) played as her `Def_Wait`; it played tipped over until the file's quaternion bones were marked, and upright after.
**Not checked yet:** copies of the game's actors (`actor({ from, animations })`): Forge changes the game's own; Link's skeleton against the humanoid bones.
The editor buttons were not clicked in an editor yet; the export, the glTF round trip and the read back ran headless on the real dump (`Animal_Cucco`).

Code: `Forge.Project/ActorAnimations.cs` (names, the module, running `mod anim`, marking quaternions, the read back), `Forge.Project/HumanoidClips.cs` (the humanoid bones and the game's they drive), addon `ocarina_forge/AnimationExport.cs` (the editor's steps and the export), `ocarina_forge/HumanoidRetarget.cs` (a humanoid's clip moved onto a skeleton), `CharacterWorkspace.DrawOwnClips`; the export calls it in `GodotModParts.cs`.
Tests: `Forge.Project.Tests/ActorAnimationsTests.cs`, `HumanoidClipsTests.cs`.
