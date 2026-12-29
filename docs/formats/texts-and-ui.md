# Texts and UI

## Message files

Text is in `Mals/<region><language>.Product.<version>.sarc.zs`, 16 archives in the checked dumps, each holding `.msbt` files.
Longshot's [files.md](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/files.md) names these archives and their `texts` patches.
An MSBT file starts `MsgStdBn`, has `FF FE` at `+0x08`, the encoding at `+0x0C` (0 UTF-8, 1 UTF-16), the version at `+0x0D`, and a u16 section count at `+0x0E`.
Sections start at `+0x20`: a four-byte magic, a u32 size, eight bytes of padding, then the body, aligned to 16.

- `LBL1`: u32 group count, then per group a u32 label count and a u32 offset from the body.
  A label is a u8 length, the name, and a u32 text index.
- `TXT2`: u32 text count, then a u32 offset per text from the body.
  A text ends at a zero code unit.

A control tag is the code unit `0x0E`, then u16 group, u16 type, u16 parameter size, and the parameters.
`0x0F` closes a tag and is followed by u16 group and u16 type.
Parameters can contain zero bytes, so a reader has to step over tags to find the end of a text.
Forge writes `{group:type:hex}` and `{/group:type}`, and doubles literal braces.

Reading the `v3.2.0` and `modding-with-editor` dumps gave 21,138 labelled texts per language, with the same count in all 16, and no file or label error.
The most frequent tags in `USen` are `3:0`, `5:1`, `4:0`, `0:3`, and `0:4`.
Outside notes describe `3:0` as an emotion, `4:0` as an animation, `5:1` as a pause, `0:4` as a new page, and `0:3` as a colour.
Forge has not checked those meanings.

Writing: a changed copy keeps every section and the other texts' bytes, replaces texts in `TXT2` by their label's index, and sets the section's size and the file's length (u32 at `+0x12`).
Encoding every text of the `USen` and `JPja` archives again from what the reader returned gave all 540 message files of each byte for byte (21,138 texts).

## The name over the text box

Read 2026-12-26 from the game's tables; **not seen in the game yet**.
A name is shown for a speaker when both are so:

- the speaker's row in `RSDB/GameActorInfo` has `HasSpeakerName` true;
- `ActorMsg/Npc` has the label `<ActorName>_Name`, `ActorName` being that of the speaker's row in `RSDB/ActorInfo`.
  Several actors share one name that way.

A made-up actor with only the label showed no name in the owner's run of 2026-12-24, as it had neither row.
Forge's export adds both rows for a name of the author's own, copied from `SystemTextNPC`, an actor the game has only to speak.
Many of the game's characters have `HasSpeakerName` false, which is why no name shows in their own talks either.

## The game's UI: layouts and their texts

Read 2026-12-06 from the dump `TheLegendofZeldaOcarinao-cdfd46a54d`.
Plans that use this: [research/custom-ui.md](../research/custom-ui.md).

- **Layouts:**
  - `UI/Layout2Archive/<name>.Product.100.Nin_Ounce_NVN2.blarc.zs`, for `Common`, `Title`, `Boot` and `ZeldaNotes`.
  - Each is zstd with the dump's dictionaries (`Pack/ZsDic.pack.zs`), then a SARC.
  - `Common` holds 157 layouts, one file each, named `<Layout>.buil`.
    The SARC's name table lists each name four times, with the same data.
  - Each layout's textures are in the matching `.bntx.zs` (`Common`'s is 62 MB).
- **The layout format:**
  - A `.buil` file starts with the magic `BFFH` and names `Nintendo.Ui.ResModels.LayoutResData`.
    It has a `BFSI` part and a `StringPool`.
  - This is not `BFLYT`, and no public description was found (one web search, 2026-12-06).
    What was read of it since is [below](#what-is-in-a-layout).
  - **The area card:** `Location_00.buil`, 53 KB.
    - Panes: `N_TypeField_00..03` and `N_TypeDungeon_00..03`, sizes `N_Large_00` and `N_Small_00`, and text panes `T_Location_00`, `T_Title_00` and `T_Small_00`.
    - States: `LocationIn` and `ForceOut`.
    - Font: `ZeldaGlyphDeco`.
- **UI pictures:**
  - `UI/Tex/` (257 files) and `UI/CustomTex/` (731).
  - `UI/CtrlGuideSetTable`.
  - `UI/Pouch/PouchTable` and `BottleTable`.
- **Area names:** in `Mals/<lang>/LocationMsg/Location.msbt`, one label an area: `KokiriForest`, `HyruleField`, `LostWood`, `InsideTheDekuTree` and so on (`HountedWasteland` is the game's own spelling).
  In `USen` they are UTF-8 texts, and `KokiriForest` is "Kokiri Forest".
- **Seen in a game** (owner, 2026-12-07, Longshot `6c06d9810`, Windows 10): a `texts` patch on `USen`, setting `KokiriForest` to "Forge Test Woods", changed the card shown on entering Kokiri Forest.
- **Each layout's fixed texts:** `Mals/<lang>/LayoutMsg/<Layout>.msbt`, 39 files (715 labels in `USen`) such as `PlayerStatus_00`, `GameOver_00`, `DoCommand_00` (the action prompts: `Talk`, `Open`, `Check`), `MenuOverlay_00` (the pause menu's tabs: `ItemMenu` is "Items") and `Title_00` (`0000` "New Game", `0001` "Continue").
- **Seen in a game** (2026-12-09, Longshot `6c06d9810`, Windows 10): a `texts` patch on `USen` setting `MenuOverlay_00:ItemMenu` to "Forge Items" renamed the pause menu's Items tab.
  The area card's name also shows on the save list's slots.
- **A running game keeps its screen texts:** an export into a mod the game had open changed `DoCommand_00:Open` and `Check`; Longshot hot-reloaded the mod ("1 paths served anew from their next load"), but the prompts kept the game's words until the game was started again (owner, 2026-12-09).
  The game reads these texts once, at its start.

### What is in a layout

Read 2026-12-29 from the 164 layouts of the four archives, to lay out [the looks of the game's own](../features/your-own-screens.md#the-looks-of-the-games-own) as the game has them.
Forge itself does not read them: the places and colours were taken over by hand.
What each field is was told from its values and from pictures of the game, and the rest of a record is not known.

Every layout is 3840 x 2160, with its origin in the middle and up as more.
Offsets are from the start of the file, or of the record, and all numbers are little endian.

| At | What |
| --- | --- |
| `0x110` | u64, where the strings are |
| `0x118` | Lists of 32 bytes each: u64 where the names are, u64 where the records are (both lists of u64), and the count, a u32 at `+24`. In order: panes, materials, pictures, texts, one not known, other layouts in this one |
| `0x228`, `0x230` | The textures: where the list is, and the count |
| `0x2C0`, `0x2C8` | The colours: where they are, and the count. Each is four floats, as **linear light**: a colour for a screen needs the sRGB curve first |
| `0x2F8` | Two floats, the size of the layout |

A **pane**:

| At | What |
| --- | --- |
| `+0x00` | Three floats, how it is turned |
| `+0x10` | Two floats, its scale |
| `+0x1C` | Two floats, where it is, from its parent's |
| `+0x28` | u32, its parent's number, or `FFFFFFFF` |
| `+0x2C` | Two floats, its size |
| `+0x38` | u32: bit 0, whether it is seen; bits 7 to 9, its kind (1 a picture, 2 a text, 6 another layout; 3, 4, 5 and 7 not known); from bit 11, two bits each, which point of itself is at its place, across (1 left, 2 middle, 3 right) and down (1 top, 2 middle, 3 bottom), and which point of its parent that is from |
| `+0x3C` | u16, its material, or `FFFF` |
| `+0x42` | u16, its number in the list of its kind |

- **A material** has the number of its first texture at `+0x14`, and ten numbers of colours from `+0x18`: four for the corners, then those that tint it.
- **A text** has its font's name (`Normal`, `Special`, `External_00`) at `+0x00`, its size as two floats at `+0x08`, the label of its words at `+0x18`, and how it is aligned at `+0x70` and `+0x74`.
- **Another layout** in this one is named at `+0x00`.

The movements (how a window comes and goes) were not read.

### Numbers in a text

**A number in a text** is tag group 2, type 1: u16 length and the flag's ASCII name, `FF FF` (no index), and a last byte that is 0 in spoken lines and 1 in the screens' texts, as in `MiniGame_Score_ForMessage`.
