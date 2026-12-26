# Game text

Generating a map project writes the dump's text as gettext files, one per language, in `res://locale/`, and adds one of them, English when the dump has it, to `internationalization/locale/translations` in `project.godot`.
Godot reads every file listed there at each start, and a build starts Godot too: all sixteen took 2.7 s (2026-12-22).
To use `Tr` in another language in a scene of your own, add its file in **Project Settings > Localization**, and Forge keeps it there.
A project from an earlier Forge, which listed them all, is changed to one once, by its next build; one that listed only some is left as it is.
For an existing project, choose **Import game text** in the dock, or run:

```powershell
& $godot --headless --path $project -- --import-text
```

A script reads a text with `Tr("EventFlowMsg/Npc_Kokiri_Saria_Child:<label>")`: the message file inside the language archive without `.msbt`, a colon, and the label.
The locales are `de_DE`, `en_GB`, `en_US`, `es_ES`, `es_MX` (from `USes`), `fr_CA` (from `USfr`), `fr_FR`, `it_IT`, `ja_JP`, `ko_KR`, `nl_NL`, `pl_PL`, `pt_BR`, `ru_RU`, `zh_CN`, and `zh_TW`.

Control tags stay in the text as markers (see [formats.md](../formats/texts-and-ui.md#message-files)).
Nothing in the project interprets them yet, so a `Label` shows them as written.
Keep them where they belong when you edit a line.
The files hold the game's text: `locale/` has its own `.gitignore`, and they must not be committed or shared.
A text file is rewritten only when its source archive or the converter changes, so a hand edit stays until then.
Back up edited files before updating Forge.
A model catalog gets no text.

## Text in an exported mod

Edit a `msgstr` in a `.po` file, in a text editor or a `.po` editor, and choose **Export Longshot Mod…**.
Forge compares each imported locale file with the dump and writes a Longshot `texts` patch for the changed lines only, under `patches/text/<archive>/`.
A new key `<message file>:<label>` adds that label, and a message file the archive lacks is created.
Control tags are kept: `{3:0:010000}` becomes `{tag:3.0:010000}`.
You can also type Longshot's own forms, such as `{page}` or `{color:highlight}`, which its documentation marks as preview.
`{{` and `}}` are braces.

As with the Game texts page, a changed line shows after the game is started again.
A line is left out, with a warning, when it is empty, fuzzy, not a valid tag or brace, or holds a tab or another control character.
A line over Longshot's limits (16384 bytes, 255 parameter bytes in a tag), and for an older build a line with a tag or brace, goes into [a copy of its message file](export.md#changes-a-patch-cannot-say); with that turned off, the long one is left out with a warning.
A line deleted from a file is not removed from the game.
A locale file written from another version of its archive or of the converter is not exported at all.

**Text tags need a Longshot build that reads them.**
The `mod-api` branch at `5c1cd9f5b` does.
The `editor-mod` build `806715ede` does not: from its source, it would show `{tag:...}` as written, so for a `mod.json` mod Forge puts such lines in a copy of the message file instead.
See [formats.md](../formats/longshot-patches-and-manifest.md#longshot-text-patches).

## Game texts (a page of the Dialog tab)

**Game texts**, at the top of the Dialog tab's left column, opens a page that writes over the game's own texts: the areas' names (the card shown on entering an area, `LocationMsg/Location`), the screens' fixed texts (`LayoutMsg/<screen>`, such as `GameOver_00`), or any other text of the game.
**Conversations** goes back.
It is a page of the Dialog tab rather than a tab of its own because a fifth Forge tab button made the editor too wide for a 1280-pixel window (the right docks were cut off).
It reads the game's text from the dump, so it does not need **Import game text**.

- **The list:** choose **Area names** (the game's, then the project's new maps' places: naming one makes the map a place of its own, see [New maps](new-maps.md#new-maps), "Its place"), **Screen texts** (then a screen), **All texts** (every message file of the language; at most 1,000 are listed, so search to narrow them) or **Changed** (yours).
  The search matches the label, the game's text and yours.
  **Shown in** picks the language the game's texts are shown in.
  A changed text shows yours after an arrow.
- **A text:** the game's text, then **Your text, in every language**: what every language shows instead.
  **A language's own text** gives one language a text of its own, which wins over the one for every language; the line under it lists the languages that have one.
  A note says when a text has something Longshot would not take (a `}` that ends no tag, an unknown tag) or is longer than any of the game's texts in that file, so it may not fit.
  **Use the game's text again** takes the label's text out in every language.
  Typing is kept 0.6 seconds after you stop, when you leave the page or the tab, and when the editor saves.
- **Kept in** `mod/texts.json`: the message file, the label, your text and the languages' own texts, nothing of the game's text, so it can be shared and committed.
  Importing the game text again does not touch it.
  When something else changes the file while the page is open, only the texts you typed go over it: see [Changes from outside](mod-in-filesystem.md#changes-from-outside).
- **Export:** each language archive of the game that has the message file gets a `texts` patch, `patches/forge-texts/<archive code>/<file>.json`, that sets the label to the language's own text or else the text for every language.
  A label a language's file lacks is left out of that language.
  A text Longshot would refuse is left out with a warning, and so is a label no language has.
  For a `mod.json` build, which shows tags as written, a text with a tag or brace is left out with a warning.
  A text with a line break keeps it; Forge does not split boxes here.
- **Colours:** the game's text is drawn with its colours (the key-word colour the game gives places and items, such as "Ganondorf's Castle" in a Threads of Time step, in orange-red; its other colours in blue, as the Dialog tab's cards do).
  **Start from the game's text** puts the game's text, with its tags, in the box you last typed in, so you change its words and keep its colours.
  The key-word colour reads `{color:highlight}`...`{/color}` there; the game's other colours and tags stay as Forge's markers (`{0:3:0100}`, `{0:4:}` a new box), which you keep where they are.
  **Key word colour** puts the selected words in that colour.
  Under the box, a line draws your text with its colours.
  The export writes the key-word colour as the game's own numbered tag (`{tag:0.3:0000}` ...
  `{tag:0.3:ffff}`), which every Longshot build with text tags takes, and not Longshot's name for it, which its docs mark Preview.
  The game's text has 3,065 uses of the key-word colour and a few hundred of four others (`0100`, `0300`, `0400`, `0500`), whose look no run has checked.
  Seen in a game (owner, 2026-12-09): a Threads of Time step and its story text rewritten with the key-word colour around new words showed those words in the game's orange-red.
  A coloured text needs a `mod.toml` build; for a `mod.json` build it is left out with a warning.
- **Start the game again to see a change.**
  A running game keeps the texts it has already read: when the export rewrites a mod the game has open, Longshot's hot reload serves the changed message file only from its next load, and the game reads its screens' texts once, at its start.
  Seen 2026-12-09: prompts changed while the game ran ("Open", "Check") stayed as they were until the game was started again, then showed.
  The page says so under its footer, and the export says so whenever it writes texts patches (from this page or from the `.po` files).
- **With the `.po` files:** a line edited both here and in a `.po` file (**Text in an exported mod**) gets two patches setting one label, and which wins is Longshot's load order.
  Change a text in one place.
- **Seen in a game** (2026-12-09, Longshot `6c06d9810`, Windows 10; the 48 patches this export wrote for three texts, in the profile's `rename-test` mod; the game's log: "48 typed patches", no error): `KokiriForest` set to "Forge Texts Woods" for every language showed on the area card on arriving in Kokiri Forest and on the save list's slots there; `MenuOverlay_00:ItemMenu` set to "Forge Items" showed as the pause menu's Items tab.
  A text for one language only (en_GB in that run) was not looked at, since the game ran in US English.
  `DoCommand_00:Talk` was in the run but not reached.

Code: `Forge.Project/TextEdits.cs` (the file, its export), `GameLines` in `GameFlow.cs` (a language's text, its message files), `ModParts.Dialogue.cs` (export); `addons/ocarina_forge/TextsWorkspace.cs` (the page) and `OcarinaPlugin.cs` (it and the Dialog page share the Dialog tab).
Tests: `TextEditsTests.cs` and `TextsWorkspaceTests.cs` (a headless editor opens the page from the Dialog tab, renames an area in every language and in one, lists the changed texts and a screen's, puts the game's text back, and goes back to the conversations).
