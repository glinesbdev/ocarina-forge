# Notices for the Godot spike

The C# readers in `Forge.Import` implement the layouts documented in the format notes.

People and libraries this work depends on or follows:

- **Hyblitze** and **Zirem** — the field, actor, and format notes this repo already documents and this port follows.
- **NupExplorer** (lunixxx37) — the published meshlet bit layout. Forge implements that layout in its meshlet decoder. NupExplorer's source is not copied. https://github.com/lunixxx37/NupExplorer
- **KaboWabo / Kabosune** — terrain and texture notes already recorded in this repo's format docs.
- **BfresLibrary** (KillzXGaming / Syroot) — the vertex-format id list (big-endian ushorts such as `_F32_3` = `0x0518`), the public Switch FSKA header for major 9 and 10 (flags, absolute offsets, curve element counts), and the FSKL matrix-list order (smooth entries first, the u16 at `+0x3A`, then rigid entries, the u16 at `+0x3C`). This spike does not link or copy that library. The FSKA reader follows that published header and the documented curve evaluation (value, out-slope, in-slope); it was checked with a hand-built clip, not a retail file. https://github.com/KillzXGaming/BfresLibrary
- **Switch Toolbox** (KillzXGaming) — reference for how a displayed mesh indexes that combined matrix list, and for a rigid vertex storing an index into the rigid half. No code from it is included. https://github.com/KillzXGaming/Switch-Toolbox
- **evfl** (leoetlino) — the community's description of the event flow format. Forge has its own reader, checked against the dump; no code from the library is included. https://github.com/zeldamods/evfl
- **ToxicToucan** — the static compound collision layout, as documented in oot-texture-tool (GPL-3.0). `BakedCollisionMove` and `CompoundFile` follow that layout. No code from that program is included.
- **NuxsGit** — reference only. No code from it is included.
- **ZstdSharp.Port 0.8.5** (Oleg Stepanischev) — MIT. Used to decompress zstd frames and dictionary packs. https://github.com/oleg-st/ZstdSharp
- **zstd** (Meta / Facebook) — the format ZstdSharp ports. BSD license, https://github.com/facebook/zstd
- **Avalonia 12.0.5** — MIT. Desktop controls, windowing, and file pickers. https://github.com/AvaloniaUI/Avalonia
- **Godot Engine 4.7.2** — MIT. https://godotengine.org
- **AssetRipper.TextureDecoder 2.6.3** (ds5678) — MIT. Used for ASTC footprints outside the Godot CPU image decoder. https://github.com/AssetRipper/AssetRipper.TextureDecoder

No Nintendo titles, characters, or game files are in this folder. Import caches, `.godot/` output, and a project produced by `ocarina-forge-godot new` stay on the machine that owns the dump. The generator does not copy the dump into the repository.
