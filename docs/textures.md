# Textures

The BNTX readers and block-linear addressing are in `godot/Forge.Import/Bntx/`. This note is the Switch 2 GOB order that the castle brick walls needed.

## What stayed scrambled

`textureLayout` (BRTI `+0x34`) is the block height, and ASTC 8×5 is 8 pixels wide and 5 tall. That part was already right. `Land_HrlCastle_Wall_Brick_A_Lighter_Alb` is 1024×1024 ASTC 8×5, block height 1, mip 0 of 425984 bytes. `Land_HrlCastle_Wall_Brick_Blend_A_Alb` is ASTC 6×6, block height 1, mip 0 of 484352 bytes. The PNGs were still broken: brick seams ran in zigzags, and rectangles of tiles sat 8–16 pixels off. The mean colour was fine.

The same mip-0 blocks, decoded with ARM's reference astcenc and with texture2ddecoder, showed the same seams. The colour decoder is not the fault. The bytes are in the wrong GOB slots.

## How the order was found

A GOB is 64 bytes by 8 rows, 512 bytes. Above the 16 bytes of one element, the Tegra X1 order is y0 at 16, x0 at 32, y1 at 64, y2 at 128, x1 at 256. A search over that bit order, scored by the mean absolute difference of samples four pixels apart (the same edge score as the decoder's noise check), found one arrangement that lays both castle albedos down as straight bricks and plaster:

| Texture | Footprint | Blocks | Tegra score | Swapped score |
| --- | --- | --- | --- | --- |
| `Land_HrlCastle_Wall_Brick_A_Lighter_Alb` | 8×5 | 128×208 | 12.10 | 11.23 |
| `Land_HrlCastle_Wall_Brick_Blend_A_Alb` | 6×6 | 172×176, pitched | 10.27 | 9.11 |

The gap is about a point because a brick wall is full of real edges. It is enough to rank the two orders, and the picture changes from zigzag seams to clean courses. The decoder's "much smoother" retry wants a drop of ten points and a score under half, so it does not fire on these. The order is chosen from the element size, not from the score.

## Bit 5 is y1, bit 6 is x0

The order that won swaps bit 5 and bit 6. y0 stays at 16, y2 stays at 128, and x1 stays at 256. y1 moves from 64 to 32. x0 moves from 32 to 64. `((y % 8) // 2) % 2` is the 32 term. `((xx % 32) // 16)` is the 64 term. `xx` is the byte column, `x * bytes_per`.

Tegra X1, inside one GOB:

```text
(x%64/32)*256 + (y%8/2)*64 + (x%32/16)*32 + (y%2)*16 + x%16
```

Switch 2, the 16-byte pieces of that same GOB:

```text
(x%64/32)*256 + (y%8/4)*128 + (x%32/16)*64 + (y%4/2)*32 + (y%2)*16 + x%16
```

Block height stays the `textureLayout` value. Both castle albedos are log2 0, so the GOB stack is one GOB tall. `swizzle` and `deswizzle` use the same address, so a round trip and an export write the order the reader used.

A block at element `(0, 2)` is byte 32 in this order and byte 64 in the Tegra order. A block at `(1, 0)` is byte 64 here and byte 32 on Tegra. When both of those bits are set, `(1, 2)`, both orders land on byte 96.

## Which formats

Every element size uses the Switch 2 order:

- 16 bytes: ASTC, every footprint, including 8×5, 6×6, and 10×5, and BC2, BC3, BC5, BC6, BC7
- 8 bytes: BC1 and BC4
- 4 bytes: the terrain's height and material samples. RGBA8 is read the same way, but no file in the dump's `Tex` uses it, so that one is unmeasured.

An earlier version of this note kept 8- and 4-byte elements on Tegra X1 because they looked clean. They were not. Measured on 2026-12-22 over every file of the dump at least one GOB in size (the first 256 by 256 blocks of the largest), by the mean absolute difference of the decoded texels either side of each block border in mip 0 (for terrain, of neighbouring samples; lower is smoother):

| Files | Smoother in Tegra | Smoother in Switch 2 | Same | Mean, Tegra | Mean, Switch 2 |
| --- | --- | --- | --- | --- | --- |
| BC1 (`0x1A01`, `0x1A06`) | 0 | 617 | 1 | 13.6 | 8.5 |
| BC4 (`0x1D01`) | 3 | 6,694 | 0 | 13.0 | 5.8 |
| BC5 (`0x1E01`, already read in Switch 2) | 1 | 724 | 35 | 16.3 | 5.2 |
| `.hght`, heights × 1000 | 1 | 1,923 | 731 | 0.373 | 0.163 |
| `.mate`, first surface, neighbours that differ | 12 | 1,569 | 676 | 6.6% | 4.1% |

The BC4 textures that lean to Tegra are `Mt_Cloth_Npc_U_JabuJabu_Mtl`, `Cloth_Kokiri_RedAnginKnitting_A_Rgh` and `Noise_White_00_Fi`, and the BC5 one is `Grain_Dirt_00_Nrm`: noise or fine grain, where neither order is smooth. Single textures, before (Tegra) and after (Switch 2):

| Texture | Format | Size | Before | After |
| --- | --- | --- | --- | --- |
| `Bomb_Leaf_Alb` | BC1 | 512×512 | 9.08 | 4.95 |
| `Mt_Leaf_Enemy_Scrub_Mad_Leaf_Alb` | BC1 | 512×512 | 13.67 | 7.01 |
| `CmnTex_Map_IceCave_Snow_C_RAH` | BC1 | 512×512 | 11.91 | 7.05 |
| `Angin_Tile_A_AO` | BC4 | 512×512 | 19.86 | 9.85 |
| `Etc_ShadowTemple_Frog_A_Rgh` | BC4 | 768×768 | 20.08 | 9.65 |
| `Land_LakeHrl_CliffFront_F_06_AO` | BC4 | 341×341 | 22.45 | 7.37 |

BC5 was read in Switch 2 already, so it does not change: `2dVolume_Texture_01_Directional_Nrm` (128×128) scores 7.13, and 26.97 in Tegra; `Ink_Thin_Trail_00_HQ_Fia` (128×512) 7.13, and 20.55.

For five BC1 and BC4 textures (`Mt_Leaf_Enemy_Scrub_Mad_Leaf_Alb`, `CmnTex_Map_IceCave_Snow_C_RAH`, `Etc_ShadowTemple_Frog_A_Rgh`, `Angin_Tile_A_AO`, `Bomb_Leaf_Alb`), all 720 orders of the six address bits inside a GOB were scored, and this one was the smoothest on each. So 8-byte blocks need no third order.

## Smaller levels

`textureLayout` is mip 0's block height. A smaller level's is the level above's, halved while the level still fits in one block (`BlockLinear.LevelLog2`). Forge read every level after mip 0 with a height of one GOB until 2026-12-22, which scrambled the smaller levels of textures stored with more. Measured on every sixth `Tex` file with a taller block:

| Level | Textures | Mean, one GOB | Mean, halved | Smoother halved | Smoother at one GOB |
| --- | --- | --- | --- | --- | --- |
| BC1 mip 1 | 61 | 10.21 | 8.31 | 61 | 0 |
| BC1 mip 2 | 58 | 10.76 | 9.05 | 58 | 0 |
| BC4 mip 1 | 614 | 10.59 | 7.54 | 613 | 0 |
| BC4 mip 2 | 563 | 11.76 | 9.05 | 558 | 3 |
| BC5 mip 1 | 51 | 16.05 | 10.46 | 50 | 1 |
| BC5 mip 2 | 38 | 16.11 | 11.12 | 37 | 1 |
| ASTC mip 1 (every 40th file) | 44 | 9.35 | 5.01 | 44 | 0 |
| BC7, BC3, BC6 | not scored | | | | |

The levels' stored sizes are the same either way, so they do not tell the two apart.

## The header

The header does not select the order. The castle albedos share this BRTI prefix at `+0x10`:

```text
09 02 00 00 00 00 0b/0a 00 01 00 00 00 06 3x 00 00
```

| Offset | Field | On those albedos |
| --- | --- | --- |
| `+0x10` | flags byte | `0x09` |
| `+0x11` | dimension | `0x02` (2D) |
| `+0x12` | tile mode | 0, block linear |
| `+0x14` | swizzle u16 | `0x0000` |
| `+0x16` | mip count | `0x0A` or `0x0B` |
| `+0x18` | following u32 | 1 |
| `+0x1C` | format | `0x3x06` (sRGB ASTC) |
| `+0x34` | `textureLayout` | `0x00000000`, block height log2 0 |
| `+0x38` | `sizeRange` | `0x000100C9` |

The swizzle field is 0, so it is not a pattern id. The flags byte is `0x09` on these files and is not read as a switch.
