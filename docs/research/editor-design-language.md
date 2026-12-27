# One design language for Forge's editors

The Dialog and Scripts tabs named here are one [Forge tab](../features/editor.md#the-forge-tab) now, with Blocks and the game's texts in it.

Settled 2026-12-02 from the owner's mockup of the Blocks tab ("Blocks of your mod"). The owner's words: "The mockup groups each
rule into a named card, with color-coded When, If, and Then rows that read top to bottom. The aligned fields leave room for the
full flag name, and the footer puts autosave status beside the script conversion controls. Let's settle on this design language
for all of the plugins editors."

This page is the rule every editor of the Forge plugins follows (the Blocks, Dialog, Scripts and Character tabs and the Forge
dock). The pieces are built once, in `godot/template/addons/ocarina_forge/ForgeUi.cs`; an editor uses them and does not style
controls by hand.

## What the mockup says

- A dark **panel with a title** and, on the same line, the panel's **tools**: undo and redo as icon buttons, a thin divider, then
  the one **primary** button ("+ Add a row").
- Each thing the user edits is a **card**: a rounded box whose header holds its own **name** (editable), a **status badge**
  (a green check and "Proven") and **icon buttons** (up, down, delete).
- Inside a card the lines are **rows**: a coloured icon and a coloured word (When, If, Then), then the fields. Rows read top to
  bottom and are joined by a thin vertical line.
- Fields sit in **two aligned columns**: the first holds a dropdown, the second is wide enough for a full flag name.
- A **footer** with the autosave state on the left (a green check and "Autosaved") and the conversion controls on the right
  (a file name and "Convert to script").
- A **read-only code panel** with line numbers beside it.

## Tokens

Nothing is a fixed pixel or a fixed colour where Godot's editor already has one. A token is a name; `ForgeUi` turns it into a
value for the editor's current theme.

### Colour

| Token | Meaning | Source |
| --- | --- | --- |
| `When` | trigger rows, their icon and word | blue: the editor's `accent_color` hue, kept blue in a light theme by a darker variant |
| `If` | condition rows | amber, our own (the editor's `warning_color` is a pale tan); a darker amber in a light theme |
| `Then` | action rows | green: the editor's `success_color` |
| `Proven` | seen working in a game run | `success_color` |
| `Documented` | in Longshot's docs, not run by us | `accent_color` |
| `Preview` | Longshot marks it Preview or limited | the `If` amber |
| `Error` | a row or field is not complete or not valid | `error_color` |
| `Muted` | hints, file paths, the "Autosaved" text when idle | `font_placeholder_color` |
| `Card` / `CardHeader` / `Line` | card body, card header, thin divider and the line joining rows | `dark_color_1` / `dark_color_3` / `contrast_color_1` |

The dark theme is the one the mockup shows. In a light theme the same tokens come out of the same theme keys, so a light editor
gets light cards. A colour is never the only signal: Proven, Preview and error always carry an icon and a word too.

### Spacing, radius, type, icons

| Token | Value (times `EditorScale`) | Use |
| --- | --- | --- |
| `Gap` | 6 | between controls of one row |
| `Pad` | 10 | inside a card, around a panel |
| `RowGap` | 8 | between rows of a card |
| `CardGap` | 12 | between cards |
| `Radius` | 6 | card, field, button corners |
| `Title` | editor main font size + 4 | panel title and card name |
| `Body` | editor main font size | rows and fields |
| `Small` | editor main font size - 2 | hints, badges, footer |
| `Code` | editor code font | code panels and flag/text fields that hold code |
| `Column` | first column 220, second column 420 | aligned fields (a full flag name fits the second) |

Every size is multiplied by `EditorInterface.GetEditorScale()`, so a 4K or a scaled editor keeps the proportions.

Icons are Godot's own editor icons, read by `ForgeUi.Icon(name)` from `GetEditorTheme().GetIcon(name, "EditorIcons")`, so they
follow the theme's colours and light or dark. No icon is drawn or shipped by us. A name the theme lacks gives no icon (never an
error). The set in use:

| Use | Editor icon |
| --- | --- |
| Undo / Redo | `UndoRedo` / `Redo` |
| Add | `Add` |
| Move up / down | `MoveUp` / `MoveDown` |
| Delete | `Remove` (a trash can) |
| When | `Signals` |
| If | `VcsBranches` |
| Then | `Terminal` |
| Proven / saved | `StatusSuccess` |
| Preview | `StatusWarning` |
| Error | `StatusError` |
| Convert, save | `Save` |

### Buttons

| Kind | Look | Use |
| --- | --- | --- |
| Primary | filled with the accent colour | the one main action of a panel ("Add a row") |
| Secondary | the editor's normal button | everything else with a word ("Convert to script") |
| Icon | flat, an icon, a tooltip, no text | undo, redo, up, down; its node name carries the action |
| Danger | icon or word in the error colour | delete, discard |

A panel has one primary button. A destructive button is never primary.

## Building blocks (`ForgeUi`)

| Piece | What it is |
| --- | --- |
| `ForgeUi.Panel(title)` | a vertical box with a title line and a tools area, a body that scrolls, and an optional footer |
| `ForgeCard` | a named card: header (editable or fixed name, badge, icon-button actions) and a body of rows |
| `ForgeRow` | a labelled row with a coloured icon and word, then fields placed in the two aligned columns |
| `ForgeUi.Badge(status, text)` | a pill with an icon, a word and a tooltip |
| `ForgeUi.Error()` | an inline message in the error colour (words; the badge carries the icon); hidden when empty |
| `ForgeFooter` | the status footer: the autosave state at left, controls at right |
| `ForgeUi.Button(kind, text, icon, tip)` | the four button kinds |
| `ForgeUi.Scale(px)` | pixels times the editor scale |

Rules that go with them:

1. A card has a **name** the user can edit. If the thing has none, the card shows a sensible default (for a block rule, its flag).
2. A card **header** holds, from the left: name, then right-aligned the badge, a divider, the icon buttons. Nothing else.
3. Rows **read top to bottom** in the order the thing happens; joined by the thin vertical line.
4. Two columns, always: dropdown first, then the free field. A row with one field puts it in the second column.
5. The **footer** says whether the work is saved ("Autosaved", with the time of the last save in its tooltip; "Not saved" with
   the reason in the error colour), and holds the controls that leave the editor (convert, export).
6. An **error** is shown on the row or field it belongs to, in words, and the work that is complete is still saved.
7. The panel never saves silently without the footer saying so, and never says "Autosaved" for a file it did not write
   (a hand-edited generated file says so in the footer instead).

## How each editor maps onto it

| Editor | Becomes |
| --- | --- |
| **Blocks** | panel "Blocks of your mod", tools = undo, redo, divider, primary "+ Add a row"; each rule is a `ForgeCard` with a name and a Proven/Preview/error badge; rows When / If / Then; footer "Autosaved" + file name + "Convert to script"; code panel at the right |
| **Dialog** | a card of the game's flow is a `ForgeCard`: a kind icon and the step's title in the header (cut with an ellipsis, so cards keep one width), a badge for who owns it (`Game` with a lock, `N yours` with a pencil, `Jump` on a go-on card), hover and selected borders as on the Blocks cards, the step's text in the body. The kind takes the roles of the Blocks tab: what a step says (Says, Asks, Text balloon, Navi's balloon) is the When blue, what it checks (flag check, other question) the If amber, what it does (sets a flag, plays, other action) the Then green, structure (goes on, ends, waits, hands back) muted. A change of the project's wears the same header (kind icon and name: Says, Text balloon, Sets a flag, and a `Yours` badge). The `+` insert points are small icon buttons (`Insert`, an Add icon). The side column is cards (`SelectedCard`, `Your change`, `Change this flag`, `Change this text`), the left lists are cards (`Characters`, `Conversations`), the top bar is a bar of the shared look (`TopBar`) with the shared buttons, and the status line sits over a `ForgeFooter` that says Autosaved after a change is kept. All drawing is in `DialogWorkspace.Look.cs` |
| **Scripts** | the file list is a list of cards (name, badge "needs permission", icon buttons); the permission boxes are rows (icon, word, checkbox) with the Proven/Preview badges; footer holds the autosave state and Save/Convert controls |
| **Character** | each section ("Where it appears", "Behaviour", "Talks", ...) is a card; a flag or number line is a row; the "React in a script" and "React with a block" buttons are secondary buttons in the row |
| **Forge dock** | the section titles and buttons take the same tokens (secondary buttons, primary for the one main action, errors and hints in the token colours); no cards, since a dock is narrow |

The mapping is a restyle only: no editor changes what it does. Each editor is moved over on its own, after Blocks, and each
keeps its own test green.

## Following Godot's editor theme

- Colours come from the editor theme (`EditorInterface.GetEditorTheme().GetColor(name, "Editor")`), so a light editor, a high
  contrast editor and a user's chosen accent colour all work. A card's box is a `StyleBoxFlat` made from the theme's colours, not
  a texture.
- Icons are the editor's, as above; they are re-read when the theme changes (`NotificationThemeChanged`).
- Sizes are multiplied by `GetEditorScale()`.
- Outside the editor (a unit test that builds a control without the editor, or a theme that lacks a key) every lookup has a
  plain fallback, so a control never throws and never shows nothing.
- Fonts: the editor's main font for words, its code font for flag names, text lines and the code panel.

## What was not decided

- A dark card with a drop shadow was not copied: shadows cost drawing time in a long list, and the editor's own panels use none.
- No new icon set; no custom font. If the owner wants the mockup's exact icons later, they replace the names in the table and
  nothing else.
- A light theme was reasoned from the theme keys, not looked at on screen (see the stage reports for what was checked).

## Status (2026-12-02)

Built: `ForgeUi.cs` (all pieces above), the Blocks tab on it as in the mockup, the Scripts tab (permission and builder cards, button kinds, a footer with the save state), the Character tab (each section a card), the Dialog tab (the flow's cards, inserts, side cards, lists, top bar and footer, see the table) and the Flag and Conversation docks (button kinds). Not done, on purpose: a file list of cards in the Scripts tab (the list stays an item list); the Map, Prefab, Asset and Walk docks (not restyled). A light theme and a 4K editor scale are reasoned from theme keys, not looked at.
