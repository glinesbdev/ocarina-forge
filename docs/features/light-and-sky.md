# Light and sky

Look at a map in the game's light, and change it.

## See a map in the game's light

Open a map's scene (under `maps/`) and it has the light the game gives the place: sun or moon, the light from the sky, mist and glow.
Click the scene's first node, and the Inspector has **Light in this view** at its top.

- **The game's light** switches between it and the editor's plain light, which is there to build in a dark place.
- The slider is the hour of the day, and beside it is what the game calls that time.
  A place with one light all day has no slider.
- **Cloudy sky** is there for a place that has another light under clouds.
- **Mist** can be switched off: the game's hides much of a map that is seen from above.

It is only how you look at the map.
Nothing of it is saved in the scene, and nothing of it is in the mod.
The choice is kept for the project, for all its maps.

It is close to the game's light, and not the same.
Godot has no like for the clouds, the height of the mist, the white balance and what the weather does, so they are left out.
The sun has no shadow in the editor and also shines under a roof: the white floor of Zora's Domain is washed out by it at noon.
Most of what lights a map's ground and walls in the game is baked into it, and Forge does not show or change that.
Many dungeons have next to no other light: they keep the plain light, with the game's mist.
What each value becomes in Godot is in [the page on the files](../formats/lighting.md).

## Give a map the light of another place

Click the scene's first node, and under **Light in the game** choose a place at **Looks like**.
The map has that place's light: sun or moon, sky, mist, glow and brightness at each hour.
The scene shows it at once, and the arrow or **As the game has it** goes back.
It works for the game's maps and for maps of your own.

Only the light is the other place's.
Lamps stay, and so does the light that is baked into the map, which is most of it in many dungeons.
A choice is for one map: the adult's map keeps its light when the child's gets another, also where the game has them share one.

Seen in the game: the Lost Woods with the light of Gerudo Valley.
Preview, not seen in the game yet: the light in a new map.

## A light of your own

1. Click the scene's first node and press **Change this light** under **Light in the game**.
   Forge makes a file in `lights/` from the light the map has, gives it to the map and opens it in the Inspector.
   The game's light and other maps stay as they are.
2. Choose a **Time of day**, and the open map is shown at that hour.
   A cloudy sky has times of its own where the place has one.
   A star is at each time you changed.
3. Change what you like:
   - **Sun and moon**, **Light from the sky** and **Sky**: colours, and a strength for them.
   - **Mist**: two kinds, one that shines by itself and one that shows in the light, each with a colour and how thin it is.
     A lower number is thicker mist, and 7 is next to none.
     A few places have a second layer.
   - **Glow** round what is bright, and the **Brightness** of the whole picture.
4. The map shows it at once.
   The arrow at a value puts it back as before, and the tip of a number says what that was.

**A colour alone may change nothing**: it needs the strength beside it.
The Inspector says so where a colour you changed has none.
A strength is the game's own number, and it takes more of it to be seen in a bright place than in a dark one.

To give the same light to another map, choose it there at **Looks like**, under **Your own lights**.
Rename, copy or delete the file in FileSystem as any other: the maps that have it follow a new name.
What you leave alone goes on being the light of the place it was made from.

The game has another light for three places once something in the story is so: Hyrule Field of the child, and Kokiri Forest and Zora's Domain of the adult.
A light of your own made from one of these stays the same then.
Houses and caves with a light of their own inside, and what the weather does, stay as the place has them.

Seen in the game: a map with parameters, times and a palette of its own that hold only what differs, and colours changed together with their strengths, one time of day at a time.
Preview, not seen in the game yet: a changed sky or glow, a cloudy day of its own, one light on several maps, and the light after the story changes it.

## Lamps

The game's live lamps of a map are Godot's own lights, in the **Lamps** node of its scene: an `OmniLight3D` shines to all sides, a `SpotLight3D` in a cone.
Forge puts them there the first time you open the map, and from then on they are the scene's.
That alone changes nothing in the mod.

They are few: Kakariko Village has 10 beside 460 lights that are baked into the map, and Kokiri Forest has none.
A lamp mostly stands beside the baked light of the same fire or door.
A lamp you add shines on top of it, and where you move or remove one, only the baked light is left: a door in Kakariko Village without its lamp was dark in the game.

A lamp is its light only.
The lantern or the fire you see in the game is a thing of the map, so it stays where it is when you move or remove the light, and a lamp you add has none.

- **Move, turn, copy, remove, rename** them as any node, with undo.
- **Add** one with **Add lamp** under **Add to the open map** in the OcarinaForge dock, or with Godot's own **Add Child Node**: any `OmniLight3D` or `SpotLight3D` in a map is a lamp, also inside a scene of your own that you place.
  A light inside one of the game's models is not.
- **Choose its light** in the Inspector, under **Lamp in the game**: the game's lights by what they are (a flame, a lamp over a door), and the rest by colour and strength.
  The game's own numbers of it are below.
- **Change the colour, the energy, the range or a spot's angle** in Godot's own rows, and the mod gets a light of its own, made from the one it had.
  The arrow at **Light** goes back.

The game has no range for a lamp, so more range makes a stronger light.
**Lights well** in the Inspector says how far away it is still as bright as the game's lamps are at the doors below them.
Something twice as far away takes four times the energy: a lamp ten metres above the ground needs an energy of about 32.
There is no greatest energy that Forge or the game's files know of.

Many of the game's spots give little light near the lamp and none beside it, up to 14 metres away.
**Fades in over** in the Inspector of a spot says up to where, and **Lights well** counts with it.
Godot cannot show it, so a spot that you add or give another light has 0 there: it is bright right up to the lamp in the game too, as you see it.
The game's own spots keep what they have, and so do copies of them until you choose another light.
Set it on any spot, and the arrow goes back.

For a light added with Godot's own **Add Child Node** only the energy counts, until you choose one of the game's lights for it.
Godot's other rows of a light (attenuation, shadow, specular and so on) have nothing in the game, so the Inspector of a lamp leaves them out.
Where Godot shows a lamp otherwise than the game will, the Inspector says so, with a button that shows it as it will be:

- its Attenuation is another than the game's (the export warns of this too);
- its energy was raised and its range was not, so its light ends sooner in Godot than in the game;
- its range alone was changed, which makes it a stronger or a weaker light in the game.

The button, **Show It as in the Game**, changes nothing of the lamp in the mod.
A light from Godot's own **Add Child Node** has an Attenuation of 1 and a range of 5 metres, so it needs that button first.
The eye that hides a node is not in the mod either.
A lamp that is lost in the sun is shown as it is when the place is darkest, and the Inspector says which ones are.
A few of the game's own lamps have no kind of light but change the light around them: they are not shown, and stay as they are.

The Inspector says which other maps have the same lamps, where a change goes for those too.
When another map only happens to use the same file, your map gets one of its own and the other stays as it is.
A lamp you remove there is still in the game and gives no light.

Seen in the game: added lamps on the ground and above a roof, also with a light of the mod's own, an added spot that is bright right up to the lamp, a removed lamp, and a soldier's lamp in another colour.
The one above the roof, in Kakariko Village at night, was as bright there as in Godot, and like Godot's without a shadow it shone through the roof.
An added spot with an energy of 129 that faded in over 14 metres was as good as not there 9 metres below it.
Preview, not seen in the game yet: moved lamps of the game's, and a map with a lamp file of its own.
A door's lamp that was moved was not noticed in the game, neither in a lit place nor before the gate of Kakariko Village at night, four metres above the ground and pointing down.
A picture of the gate has a warm patch about two metres wide under that spot, which is most likely its light; there is none without the lamp to compare.
A door's lamp is faint, and gives little light nearer than 2.5 metres.
One added spot of the light of a house's lamp was not to be seen ten metres above the ground of Kakariko Village, where it gives a seventh of the light of a door's lamp.

## Effects

The game's fire, mist, waterfalls, shafts of light, insects and the like are things of their own in a map, with no model.
Forge shows each as a marker (`Marker3D`) in the **Effects** node of the map's scene, named for what it is, such as `Waterfall mist`.
It puts them there the first time you open the map, and that alone changes nothing in the mod.

- **Move, turn, scale, copy or delete** them as any node, with undo.
  A deleted one is taken out of the game when [the export removes deleted actors](export.md).
- **Add one of any place**: in the Game Library's **Effects**, choose one and press **Add to open map**, or drag it into the 3D view.
  The search takes our words, a place, or the game's name.

The editor does not draw them, so look at them in the game.
The words are made of the game's names for its effects, as nothing else in its files says what they are: a few may be off.
A row's tip has the game's name.

Many effects may show only in the place they were made for.
The Game Library and the Inspector say what was seen in the game:

| Effect, placed in Kokiri Forest | In the game |
| --- | --- |
| Waterfall mist, Kokiri Forest | shows, away from the waterfall |
| Fire, Death Mountain Trail | shows a wide red light with low mist, and no flame |
| Low mist, Fairy's Fountain | shows |
| Pillar of light, Chamber of Sages | shows |
| Waterfall, Great Fairy's Fountain | shows |
| Lava fall, Death Mountain Crater | shows |
| Shaft of light, Castle town | shows |
| Fire, Inside Ganon's Castle | shows |
| Steam, Goron City | shows |
| Aurora, Ice Cavern | shows nothing |
| Fireflies, Hyrule Field | could not be told from the insects the forest has itself |
| all others | not tried |

Seen in the game: an effect of the game's that was moved.
Preview, not seen in the game yet: turned, scaled and removed effects.
The fire of Death Mountain Trail was tried lying on its side and three times as large, and its red light is so wide that no difference could be told.

Code: for the light of a map `MapLooks.cs`, `OwnLight.cs`, `LightRows.cs`, `OwnLightUsers.cs`, `MapLookSettings.cs` and `LightFileSettings.cs`; for the view `EditorLight.cs`, `MapLights.cs`, `MapLightView.cs`, `MapLightInspector.cs`, and the readers in `Forge.Import/Scene/`; for lamps `EditorLamps.cs`, `LampWords.cs`, `MapLamps.cs`, `LightDocs.cs`, `ModParts.Visuals.cs`, `MapLampNodes.cs`, `LampInspector.cs`, `LampSettings.cs`; for effects `MapEffects.cs`, `MapEffectNodes.cs`, `LongshotExport.Effects.cs`, `EffectInspector.cs`, `EffectSettings.cs`, `EffectLibraryDock.cs`.
Tests: `LightFilesTests.cs`, `EditorLightTests.cs`, `MapLampsTests.cs`, `MapLooksTests.cs`, `OwnLightsTests.cs`, `MapEffectsTests.cs`, `MapLightEditorTests.cs`.
