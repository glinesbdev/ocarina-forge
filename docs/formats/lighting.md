# Scene lighting, fog, and effects

What lights a place in the game is in files, which Forge reads (`Forge.Import/Scene/LightFiles.cs`, `MapLight.cs` and `LampFiles.cs`).
What was measured is from the names and the structure of the files of game version 1.1.0; what is only assumed is said to be.
What Forge does with it is in [the page on light and sky](../features/light-and-sky.md).

## Which light a map has

`Banc/GameBancParam/<map>.game__banc__GameBancParam.bgyml` names it (80 files).

| Key | What it is |
| --- | --- |
| `WorldMgrName` | The place's world parameter, below. |
| `EnvSetName` | A plain name such as `Dungeon` or `KokiriForest`. What it chooses was not found in a file. |
| `LocationalLightScenePlacement` | The map's lamps, below. |
| `EnvEffectType`, `CloudEnvType`, `OverwriteWaterFogParam`, `IsEnableBakeLight` | Read by nothing of Forge's. |

A key that is missing comes from the `$parent`.
An adult's map has the child's as its parent, and a boss's or a stage's map its dungeon's.
So what a mod changes for one map also reaches the maps that have it as their parent and say nothing else.
More than one map may name the same lamp file: the two Kokiri Forests do.

## The files

All are BYML, each may name a `$parent` (`Work/<path>.gyml`), and holds only what differs from it.
A group within a group is merged key by key, over as many parents as there are.
A list is not merged: the one of the file itself is taken.

| File | Where | What it is |
| --- | --- | --- |
| `WorldMgr/WorldParam/*.game__wm__WorldParam.bgyml` | Loose, and `MainField` in `Pack/Bootup.Nin_*.pack.zs` | A place |
| `WorldMgr/ResEnvPaletteTimeTable/*` | `Pack/EnvPalette.pack.zs` | Which palette comes at which hour |
| `WorldMgr/ResEnvPalette/*` | `Pack/EnvPalette.pack.zs` | The light of one time of day |
| `WorldMgr/ResFixedEnvPalette/*` | `Pack/EnvPalette.pack.zs` | What is in place of it inside houses and caves |
| `WorldMgr/ResEnvPaletteAreaUnique/*` | `Pack/EnvPalette.pack.zs` | What is added to it in one place |
| `WorldMgr/ResWeatherInfluenceParam/*` | `Pack/EnvPalette.pack.zs` | What the weather changes |
| `System/GameGraphics/LocationalLightScenePlacement/*` | Loose | A map's lamps |
| `System/GameGraphics/LocationalLightPointSetting/*`, `LocationalLightSpotSetting/*` | Loose | How a lamp shines |

## A place (`WorldParam`)

- `BasePalette_Bluesky` and `BasePalette_Cloudy` are the tables of the hours by a clear and by a cloudy sky.
- `DefaultEnvPalette` is the one palette of a place that has neither, such as a dungeon.
  Some fields have all three; that the hours win there is assumed.
- `ConditionEnvTimePalette` is a list of other tables, each with a flag of the game's (`GameDataCondition`), such as Hyrule Field's when Ganon rules.
- `IsSolarMotion` is only true for Hyrule Field: there the sun goes over the sky.
  Everywhere else the light comes from `MainLightAzimuth` and `MainLightElevation` at all hours, unless the table of the hours has its own (`IsForceMainLight`).
- For a sun that moves there are `SunRiseAzimuth`, `SunElevation`, `MoonElevation`, `MainLightMinElevation`, `SunriseHoure`, `SunsetHoure` and their minutes.
  Between rise and set there is no curve in the files, so Forge's path is a guess: half a turn, and as high as the sine of the way gone.
- That an azimuth is from north by the east, with north away from the camera in Godot (-Z), is assumed as well.
- `IndoorFixedEnvPalette`, `AreaUniquePalette` and `WeatherData/WeatherFileName` name the three files above.

### How a map chooses its weather

A map names no weather.
Its place does, by `WeatherData/WeatherFileName`, and that file says what each kind of weather makes of the palette: which of the two tables is used (`SelectTimePaletteType`), whether it rains, how thick the clouds are and how they change mist and colours.
Which kind of weather it is at an hour is decided by the program.

### `ResEnvPaletteAreaUnique` and `ResFixedEnvPalette`

The first is a small addition for one place: shifts of the white balance and an effect of the air (`EnvEffect`).
Kokiri Forest's has only the effect, which is a hash.
The second is a palette for inside: only the groups with their flag `IsOverwrite...` are used in place of the palette's.
`KokiriForestHouse` is the light of all of the forest's houses.

## The hours (`ResEnvPaletteTimeTable`)

`TimeTableArray` has an entry for each time of day: `Hour` and `Min` (missing is 0), `BlendTime` in minutes, `EnvPalette` and `Name`.
The names are `BeforeSunrise`, `Sunrise`, `Morning1`, `Morning2`, `Noon`, `Evening1`, `Evening2`, `Sunset`, `AfterSunset`, `Night`, `MidNight` and `Common`, and few tables have all of them.
That an entry begins at its hour, and takes `BlendTime` to come in over the one before, is assumed.
A table may have nothing but a `$parent`.

## A palette (`ResEnvPalette`)

There are 191 of them.
Colours are linear, and most can be brighter than white.
**Each colour has its strength beside it, and a colour with no strength changes nothing.** (Seen in the game.)

| What | Colour | Strength |
| --- | --- | --- |
| Sun or moon | `BgDifColor`, with `BgDifTemperature` when `BgDifUseTemperature` | `BgDifIntensity` |
| Light from the sky | `HemiLightColorTop`, `HemiLightColorBottom` | `HemiLightIntensity` |
| The sky, and its light | `SkySunColor` | `SkySunColorIntensity`, `SkyLightAdhocScale` |
| Mist that shines by itself | `VolumeFogParams1/EmissionColor` | `EmissionDensity`: **higher is thinner** |
| Mist lit by the sun | `VolumeFogParams1/MieColor` | `MieDensity`: higher is thinner, by its values |
| Glow round what is bright | none | `BloomIntensity`, `BloomThreshold` |
| How bright the picture is | none | `ExposureValue`: higher is darker |

`VolumeFogParams2` is a second layer, used when `VolumeFogEnableFog2` is set.
Both layers also have where they begin and end (`NearFadeStart` and so on), how they fall off with height (`EHFYOffset`, `EHFFalloff`) and noise.
`FogColor`, `FogStart` and `FogEnd` are an older fog, which nearly all palettes leave without effect.
`WhiteBalanceTemperature` and `WhiteBalanceTint` tint the whole picture.

`BgDifColor` is multiplied by the colour of `BgDifTemperature` when `BgDifUseTemperature` is set; that this is how the two go together is assumed.
`SkySunColorNoUse` is set in two of three palettes, and is taken to mean that `SkySunColor` is not used.

## What a mod has for a light of its own

A map gets another light by `WorldMgrName` and `EnvSetName` in its parameter file, as a patch.
Maps below it in the chain of `$parent` that say nothing of these get what they had written into theirs.

A light of the author's own is these files, all with the game's as their `$parent`:

- `romfs/WorldMgr/WorldParam/<name>_<mod>...bgyml` with the names of the tables or of the one palette.
  Its `ConditionEnvTimePalette`, which is a list and so is there whole, names the own tables too.
- `romfs/Pack/EnvPalette.pack.zs/WorldMgr/ResEnvPaletteTimeTable/...` with `TimeTableArray` whole, for a clear and for a cloudy sky.
- `romfs/Pack/EnvPalette.pack.zs/WorldMgr/ResEnvPalette/...` for each time of day with something changed, holding only that.
  A changed `BgDifColor` also has `BgDifUseTemperature` off, a changed `SkySunColor` has `SkySunColorNoUse` off, and changed mist has `VolumeFogIsEnabled` on, where the game has it otherwise.

## Lamps (`LocationalLightScenePlacement`)

`GroupSetting` has groups, and each group's `PlacementSetting` has lamps by name.
A lamp has `Position`, `RandomHash`, `LightType` and the name of a setting.
There are three kinds, by the hash in `LightType`: a point (`PointLightSetting`), a spot (`SpotLightSetting`) and an amplifier (`AmplifierLightSetting`), which has no light of its own.
A lamp with no `LightType` is a point.
`Latitude` and `Longitude` turn a spot, and `GameLamp.DirectionOf` has the formula; it was checked against the lights above 17 doors.
Some lamps name a setting the game does not have, and some name none.

A setting has `Color` or a temperature, `Intensity`, `SourceRadius`, and for a flame how it flickers.
A spot's has its inner and outer angle, and `SourceAttenuationDistance`, its near distance in metres.
With `IsEnableExposure` (which is on when it is not there) the brightness of the place goes for the lamp too, so one that is strong at night is lost in the sun.
Without it a lamp is as strong by day as by night, and its number is far smaller. That is read from the sizes of the numbers, and not from the game's program.
There is no reach in the files, and no greatest `Intensity`: the game's own go up to 500 for a point and 17,000 for a spot, both with `IsEnableExposure`.
What a spot's file leaves out is an `InnerAngle` of 0, an `OuterAngle` of 30 and a near distance of 0, by the game's program.

### How a lamp fades

Longshot has it from the game's lighting shader, for its own shadows of lamps (`docs/dev/reference/ray-tracing.md` and `gpu/vk/shaders/rt_lamps.comp` there).

- A spot gives a place its strength over the square of the distance, times the cone, times how much of it there is near the lamp, times how much of it is left at its reach.
- Near the lamp that share is `t^6 * (7 - 6t)`, where `t` is the distance divided by the near distance, 1 at most.
  So with a near distance of 14 m there is 0.06 % of the light 3 m away, 27 % at 9.4 m, and all of it from 14 m on.
  With a near distance of 0 all of it is there right from the lamp.
- A point gives its strength divided by `1 + max(distance - SourceRadius, 0)²`, and has no near distance.
- The reach is worked out by the game's program. How is not known.

That `SourceAttenuationDistance` is the shader's near distance is read from its name and its default, and it fits what was seen.
A spot of strength 406 with one of 14 m, 9.4 m above the roof of Kakariko's well, left the roof as dark as the houses' roofs at night.
23 of the game's 32 spot settings have a near distance, 21 of them of 1 m or more, and the greatest is 14 m.

### A lamp in Godot's measures

- **Energy** is `Intensity` divided by pi, as a lamp of the game lights a surface by its strength over the square of the distance, and Godot multiplies its energy by pi.
  For a setting with `IsEnableExposure` it is also multiplied by `1 / (1.2 * 2^ExposureValue)`, with the lowest `ExposureValue` of the map's palettes: a node has one energy for all hours, and lamps are looked at in the dark.
- **Attenuation** is 2, which is the square of the distance.
  The game's files have nothing for another: a spot of strength 15 with an attenuation of 0.12 is about 70 times as bright in Godot, 9.5 metres away, as what the mod has of it.
- **Range** is where the light is down to a hundredth: `sqrt(energy / 0.01)`, from 1 to 60 metres. The game's files have no such value.
- **The near distance** has nothing in Godot, which shows a spot bright right up to the lamp.
  So a lamp of the game's, and a copy of one with the same light, keeps what its setting has.
  One that an author added or gave another light has 0 in the mod, as Godot shows it.
  The node's `ocarina_lamp_near` is another one that was set in the Inspector.
- **Colour** is `Color` times that of the temperature, brought to 1 at most; what was above goes into the energy.
- **Angle** is `OuterAngle`.

How bright a lamp looks where it falls is its strength over the square of the distance.
The game's lamps over doors have 10 and hang about 3 metres above the door's foot, which makes about 1.
In the game at night, added points were plain to see where they gave 5 and more, one above the roof of Kakariko's well tinted what it gave 1 to 8, and an added spot that gave the ground 0.15 was not to be seen.
A picture of that well in Godot, with the same lamp and an attenuation of 2, looks as the game does.
The roof throws no shadow of that lamp: the posts and the spring below it are lit too.

Back again, a changed energy sets `Intensity` in proportion.
If only the range was changed, the energy is `range² * 0.01`.
A changed colour sets `Color`, `Intensity`, and `IsUseColorTemperature` to false.
A changed angle sets `OuterAngle`, and `InnerAngle` in the same proportion.
A near distance other than the setting's sets `SourceAttenuationDistance`.
A light with no setting of the game's becomes one with `Color`, `Intensity`, `IsEnableExposure` false and a `SourceRadius` of 0.1.

### What a mod has for changed lamps

- A typed patch of the map's lamp file, of what differs. Added lamps are in a group `Forge`.
- When the map shares its lamp file with one that is not its child, or has none, a lamp file of its own with the old one as `$parent`, and a patch of the map's parameter file that names it.
  The game does the same: the lamp files of both Graveyards have a common one as their parent and say only what differs of some of its lamps.
  Nothing can be taken out of a parent, so a lamp that is to go gets a setting with `Intensity` 0.
- A setting of the mod's own for each light that is not one of the game's, with the game's as `$parent`.

## The game's light in Godot

`Forge.Project/EditorLight.cs` makes Godot's values of a palette's.
The measures are Forge's own, chosen so that the game's maps look right beside each other. They are not the game's.

- The brightness is taken into each strength: `1 / (1.2 * 2^ExposureValue)` times the game's strength.
- The sun's energy is that divided by pi. What is above 2 counts for three tenths, and 3 is the most.
  It has no shadow, so it also shines under a roof: Zora's Domain has 2.9 at noon, and its white floor is washed out by it.
- The light from all sides is the hemisphere's colours by `HemiLightIntensity`, and a tenth of the sky's strength times `SkyLightAdhocScale`.
  It is never less than 0.12, so that a dark place can still be worked in.
- The game works its sky out from the air. Here it is `SkySunColor` in a fixed blue above and a fixed haze at the horizon.
- The mist is one layer over the whole view: `10^-(density + 1.2)` for each metre, from both layers and both densities. 7 or more is none, and 0.02 is the most.
- The glow is twice `BloomIntensity`, from `BloomThreshold` on, but not below 1.
- The white balance, the clouds, the height of the mist, its noise and its near and far ends have no like in Godot and are left out.

## What the placement files already contain

Effect actors are the `Eft` prefix (`Eft_Firefly` is in the synthetic fixture).
`EftLoc_` and any gyaml with `Locator` are markers: a missing mesh is not an error.
A gyaml with `Fog` in the name, including `VolumeFogArea`, is a volume outline.
The viewport draws a small cross on those three groups.
The cross is a gizmo.
It is not a particle simulation.

In the dump, 371 `Eft` actors have a pack (three spellings: `EftLoc_`, `Eftloc_`, `EftLoci_`), and the maps' placement files place 365 of them, 1,929 times.
Most stand in the `_Dynamic` file (1,630), the rest in `_Static`.
A placement has a place, some a turn, 68 a `Scale` (the `CameraEnv` ones are the size of a room) and 370 a `Presence`.
None but one has `Dynamic` values.
About 80 are in the lists of `AiGroups`, `SimultaneousGroups` and `FarDeleteGroups`, and a few are named by the `Links` of others.
An added placement with only `Gyaml`, `Translate` and `Rotate` was seen to show in another map than its own ([which ones](../features/light-and-sky.md#effects)).

Actor `Dynamic` keys identify parameters.
Their values do not establish color or range.
A retail `VolumeFogArea` parameter list was not available for this investigation.

## GameBancParam

`Banc/GameBancParam/<Level>.game__banc__GameBancParam.bgyml` is the per-area parameter file the terrain loader already opens.
The terrain loader reads `TerrainSceneName`, `TerrainScenePosition`, and `$parent`; the light reads the keys above.
Other keys are reported by name and left alone.
A test fixture once used a document shaped `{"Climate": {}}` as a stand-in for a file with no actors.
That is not evidence the game has a `Climate` key.

## Baked light

Most of what lights the ground, the walls and the houses is baked: worked out before, and kept in files.
Live are the sun or moon, the sky's colour, the mist and the glow by the hour, and the few lamps above: 124 in 16 maps, and 29 amplifiers.

| Files | What they are |
| --- | --- |
| `Bake/Scene/<map>_G_<x>_<z>.bkres.zs` | 2,037 files: which piece of scenery has its light where, in which light map |
| `Tex/RBake_Scene_<map>_G_<x>_<z>_d<n>_*.bntx.zs` | The light maps: 1,430 textures, 2.3 GB |
| `TerrainArc/<terrain>/*.bake_gi.extm`, `*.bake_ao.extm` | The same for the terrain |
| `Bake/Probe/Scene/<map>/X<x>_Y<y>_Z<z>_<n>.bkprb.zs` | 1.8 GB. By the name the light in the air, for what moves. Not read yet |
| `Bake/Light/<map>.bklight.zs` | The lights themselves, one list for each of the 80 maps |

A `.bkres` is a SARC with `bkdat.byaml`, and that has `DataElements`.
In the file of Kakariko Village that was read there are two: one with `DataType` 3 and one light map (`_d0_t0`), and one with `DataType` 5, `MonoSH`, `SkyVisibility`, `BouncedSkyLight` and two (`_d1_shgi0_uf3`, `_un3`).
So by its names the bake also holds how much of the sky each spot sees, which is how a baked wall can still follow the live sky.
`ModelElements` has a `Guid` for each piece, which is the id of its placement and `_0`, and for each of its materials the place in the light map (`TexcoordOffset`, `TexcoordScale`, `TextureIndex`).
A piece that a mod adds has no entry there and gets no baked light.

The palettes of the hours say how strong the baked light is: `ExposureBakeLightCorrect`, with `ExposureBakeLightMinLuminance` and `ExposureBakeLightMaxLuminance`, and `VolumeFogProbeBakeLightScale` for the mist.
What they do is read from their names, and none was tried.

### The lists of lights (`.bklight`)

A list is `BKLT`, the number 1, three counts, and then three parts of 32-bit floats with nothing between them.
The sizes were solved from all 80 files, which fit to the byte.

| Part | Bytes each | What is in it |
| --- | --- | --- |
| 1 | 28 | place, colour times strength, radius (0.1 for most) |
| 2 | 52 | place, direction, colour times strength, a number not known, angle (20 to 60), two numbers not known |
| 3 | 60 | place, two directions, three numbers not known, width, height, a number not known: by its measures a lit surface such as a window |

What the fields mean is read from their values, and not from the game's program.

| Map | Baked (part 1, 2, 3) | Live lamps |
| --- | --- | --- |
| Kokiri Forest, child | 144, 10, 56 | 0 |
| Kakariko Village, child | 133, 113, 214 | 10 |
| Zora's Domain, child | 14, 120, 125 | 35 |
| Forest Temple | 120, 537, 1,557 | 4 |

49 of the 80 files differ, with 32,265 lights in them.
Every lamp of Kakariko Village but one stands within 3 m of a baked light, and those at the fires of Hyrule Castle within 1 m: a lamp is an extra beside the baked light of the same fire or door, and not all of its light.
A lamp that is moved or removed leaves the baked light of its place behind, and that is little: a door in Kakariko Village without its lamp was dark in the game (2026-12-30).

The game's program names these lists, and `BakeLightResourceRendererParam` has an `IntensityScale` of 0.05 and a `MaxSourceRadius` of 0.05.
So it seems to draw them live too, at a twentieth of their strength, perhaps for the glints on what is wet or polished. That is not settled.

### What the terrain and materials say of it

The TSCB index declares `bake_ao.extm` (`0x5100`) and `bake_gi.extm` (`0x5200`).
`bake_ao.extm` is the ground occlusion grid described above.
`bake_gi.extm` is only a declared extension.
Its payload is not decoded.
`custom.extm` is not decoded either.

BFRES `bake0` and `bake1` bind `CmnTex_BakeDefault` or `CmnTex_BakeLightDefault`, or a `Dummy*` texture.
Those are shared placeholders, not a per-scene lightmap, and the viewer does not sample them.
On `Land_LakeHrl_Island_E_05` the grass, soil, and seal materials have no `_a*` slot, and the old fallback treated `bake0` as an unknown colour sampler because the texture stem is one token (`bakedefault`) and `bake0` was not in the non-colour sampler list.
The bound file is BC5 (`0x1E01`).
That is what drew the white and black ground.
A material with no `_a*` now uses a named albedo from its shader options or texture list, or the shader's const colour, or the neutral tan.
It does not fall back to the bake.
Grass and soil here are not a terrain material-index blend.
The `bake` vertex attribute is a second UV.
It is not written into the glTF.
The glTF writer stores occlusion as `occlusionTexture` on the ORM image and does not set `texCoord`, so the loader samples `TEXCOORD_0` (attribute `uv`).
A channel of 1 samples `TEXCOORD_1` (`uv1`).
A mesh that lacks that attribute is drawn without the sample.

## What Longshot has said, not re-checked on a dump here

These notes are from public Longshot write-ups.
They are not file layouts, and this checkout did not open the game's files to confirm them.

- Volumetric Ground and Sky fog is edited in memory from "environment-palette" resources (Longshot PR #2423, unmerged).
  The PR names the menu fields (near/far density, noise, scattering, absorption, emission attenuation).
  It does not publish a romfs path or a struct.
  Placed mist and local fog volumes are separate from those two layers.
- Fog and exposure come from the game's own values.
  `RX_VK_OOT_FOG` and `RX_VK_OOT_EXPOSURE` do nothing (Longshot PR #159).
- The renderer description in Longshot PR #727 talks about screen-space AO, cascaded sun shadows, per-object baked light, and reflections from a fixed environment picture.
  That is a description of the frame, not a file format.

From the Longshot modding API (spec revision 4, 2026-11-19, and the world-layer commit described on PR #1958).
These are the published names, not measurements from a dump:

- `has(name)` answers whether this game build has a feature.
  It returns false for an unknown name and does not throw.
  Importing a `longshot/...` module this API version does not have is refused at link time (section 9).
  Section 7.2 says a mod's modules are its static imports, and `import()` does not resolve.
  The same section says every API module's default export is its frozen namespace, and a function whose feature this build lacks is still exported and throws `NotAvailableError` when called.
  A static import fails when the module is absent from the API version.
  It does not fail merely because `has()` is false.
  The default capture entry does not static-import `longshot/gfx`.
  `lighting-mod --install --gfx-probe` does, and reads that default export's names without calling them.
- `game.state()` returns `frame`, `mode`, `map`, `age`, and `timeOfDay`.
  The published return does not include sun direction, sun colour, ambient, fog, sky, exposure, or a tonemap curve.
- `player.state()` returns `position`, `velocity`, `life`, `maxLife`, `rupees`, and `maxRupees`.
- `longshot/gfx` is the world-drawing module.
  Its permission and `has()` name are `gfx.world` (drawing) and `gfx.shader` (screen effects).
  Spec section 10.1 lists `world.line`, `world.circle`, `world.box`, `world.quad`, `world.model`, and a separate `model` import.
  Section 10.3 exports `effect`.
  PR #1958's world-layer commit describes lines, boxes, circles, and billboards, and `WorldShape` handles (`moveTo`, `setPoints`, `setStyle`, `setText`, follow an actor, `setVisible`, `release`).
  The spec says those shapes are lit by a simple model that uses the scene's sun direction.
  That sentence describes the renderer.
  It is not a function that returns the sun.
  Section 10.3: `effect({ fragment, stage, uniforms })` returns a screen-effect handle (`set`, `setEnabled`).
  The shader's output goes to the screen.
  Section 10.4 says nothing reads that output back into a script, and the API does not replace the game's shaders.
  No published getter returns sun, fog, ambient, exposure, or an environment palette.
- The same spec revision marks `longshot/gfx` and `longshot/world` as not built yet.
  `docs/modding/gfx.md` and `docs/modding/world.md` on the public `mod-api` branch were not readable from here (404).
  `longshot/world` (`world.ray`) is the collision query height-check uses once `has("world.ray")` is true.
  Lighting capture does not static-import it.

From a Longshot run on 2026-11-25 (the `modding-with-editor` build), not from the spec: `has("gfx.world")` was true, `has("gfx.shader")` was false, `has("game.pause")` was true, and `has("world.ray")` and `has("world.rayAll")` were false.
The log file was `<game>\logs\mod-run.txt`.
The store file was `<game>\dev\user\modstore\global\local~lighting-capture.json` (the slash in `local/lighting-capture` is a `~`).
That file is the storage key map (`lighting` and `lighting:<map>`).
It has no `mod` field.
`game.state().map` for Child Kokiri was `KokiriForest_Child`, which is the same key `map_name_for_banc` makes from `KokiriForest_Child_Static` and `KokiriForest_Child_Dynamic`.
A run of the dynamic import logged `TypeError` with the message `import("longshot/gfx") in /main.js: a mod's modules are its static imports; import() is not available`.
That text is the runtime saying what section 7.2 says.
The same run granted the permissions the manifest asked for, including `gfx.world`.
The permission grant and the missing dynamic import are separate.

Observed on Bradyn's `modding-with-editor` build, 2026-11-25, from a static import that read names and types and did not call them.
The log line was `FORGE_LIGHTING gfx` followed by:

```json
{"present":true,"staticImport":true,"moduleKeys":["world","effect"],"types":{"world":"object","effect":"function"},"worldType":"object","worldKeys":["line","box","circle","billboard"],"world":{"line":"function","box":"function","circle":"function","billboard":"function"}}
```

Compared with spec revision 4, this build's module exports `world` and `effect` only.
There is no `model` export.
`world` has `line`, `box`, `circle`, and `billboard`.
It does not have `quad` or `model`, which section 10.1 names.
The four values are functions.
The `WorldShape` methods in the PR #1958 note are on a handle those functions return.
This run did not call them, so those names are not in the log.
`effect` is a function.
Section 10.3 says that function builds a screen-effect handle from a fragment shader.
It does not return sun, fog, ambient, exposure, or an environment palette.
An earlier run the same day had `has("gfx.shader")` false.
Section 7.2 says a function whose feature the build lacks is still exported and throws `NotAvailableError` when called.
This run did not call `effect`.

What that means: `longshot/gfx` on this build is overlay drawing (`world.line`, `world.box`, `world.circle`, `world.billboard`) plus `effect`.
It has no lighting getters.
Capture leaves sun, fog, ambient, exposure, sky, and env null.
Those names are stored under `gfx` and are not copied into the lights.

Spec section 7.5 warns when one mod's script exceeds 2 ms in a frame (8 ms is a fault).
On this build `actors.list` was about 0.9 ms a call, and the capture tripped that warning.
The mod now calls `actors.list` on a frame that does not also write storage, and at most once every 600 frames.
A sample keeps the effect list from the last refresh.

From the spec, section 12.4: grants are kept in `mods.json`, in the mod entry's `"granted"` field, and a required permission goes with the mod's switch.
Section 5.4 says `mods.json` is the one list of which mods are on, in the user folder, and the sample entry has `id`, `enabled`, and `version`.
From Bradyn's Longshot log on the `modding-with-editor` build, not from the spec's sample path: that file is `<game>\dev\mods.json`, and a permission can be pre-granted by listing it in the mod entry's `"granted"` array.
That is the game's grant record.
It is relevant to setting permissions when Forge creates a mod (issue #30).
It is not a field of `mod.json`.
