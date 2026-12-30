namespace OcarinaForge.Project;

/// <summary>
/// Numbers in a mod's screens in the game's own fonts for them (<see cref="GameFonts.Numbers"/>). Longshot has no name for these, so
/// the script reads one from the player's own game as the mod starts, with <c>longshot/romfs</c>, and draws its digits as shapes. The
/// mod holds nothing of the font. A game that does not give it, or a player's no, leaves the letters Longshot has.
/// </summary>
public static class GameNumbers
{
    /// <summary>All these fonts have.</summary>
    public const string Characters = " +,-./0123456789:";

    /// <summary>Whether all of a text is in these fonts: digits and what stands with them, and values that are numbers or the time.</summary>
    public static bool Write(string text, ScreenValues.Has has) =>
        text.Length > 0 && ScreenValues.Pieces(text, has).All(piece => piece.Value?.Digits ?? piece.Text.All(letter => Characters.Contains(letter)));

    /// <summary>The script's part that reads the fonts and draws with them.</summary>
    /// <param name="fonts">Those the screens use, by the names of <see cref="GameFonts"/>.</param>
    public static string Code(IEnumerable<string> fonts) => Script.ReplaceLineEndings("\n").Replace("/*LETTERS*/", Characters)
        .Replace("/*FONTS*/", string.Join(", ", fonts.Select(font => $"\"{font}\"")));

    /// <summary>
    /// A font of the game's is an OpenType one under a key (<c>docs/formats/fonts.md</c>), whose letters are Type 2 charstrings. A
    /// Canvas fills one outline at a time and has no holes, so a letter with holes is cut across the middle of each: the parts are
    /// whole, and lie over each other by so much that no line is seen where they meet.
    /// </summary>
    const string Script = """
        // ---- the game's own letters for numbers, read from the player's game: the mod has none of them ----

        type Point = [number, number];
        /** A letter: how wide it is, and its outlines, for a line one high and from the baseline down. */
        type Letter = { wide: number; lines: Point[][] };
        type NumberFont = { up: number; down: number; letters: Map<string, Letter> };
        const numberFonts = new Map<string, NumberFont>();

        /** The OpenType file in one of the game's fonts: its words are changed with a key, which the first of them tells. */
        function openFont(file: Uint8Array): DataView {
          const from = new DataView(file.buffer, file.byteOffset, file.byteLength), key = (from.getUint32(0, true) ^ 0x18029a7f) >>> 0;
          const words = file.byteLength >> 2, open = new DataView(new ArrayBuffer((words - 2) * 4));
          for (let i = 2; i < words; i++) open.setUint32((i - 2) * 4, (from.getUint32(i * 4, true) ^ key) >>> 0, true);
          if (open.getUint32(0) !== 0x4f54544f) throw new Error("it is no font this mod can read");
          return open;
        }

        function readFont(font: DataView): NumberFont {
          const number = (at: number, bytes: number): number => { let all = 0; for (let i = 0; i < bytes; i++) all = all * 256 + font.getUint8(at + i); return all; };
          const table = (name: string): number => {
            for (let i = 0; i < font.getUint16(4); i++) {
              const at = 12 + i * 16;
              if (String.fromCharCode(...[0, 1, 2, 3].map((n) => font.getUint8(at + n))) === name) return font.getUint32(at + 8);
            }
            throw new Error(`it has no ${name}`);
          };
          // (a list of pieces: from where to where each is)
          const index = (at: number): { items: Array<[number, number]>; end: number } => {
            const count = font.getUint16(at), size = count ? font.getUint8(at + 2) : 0, base = at + 2 + (count + 1) * size;
            if (count === 0) return { items: [], end: at + 2 };
            const place = (i: number): number => base + number(at + 3 + i * size, size);
            return { items: Array.from({ length: count }, (_, i) => [place(i), place(i + 1)]), end: place(count) };
          };
          const dict = (from: number, to: number): Map<number, number[]> => {
            const all = new Map<number, number[]>();
            let held: number[] = [];
            for (let at = from; at < to;) {
              const b = font.getUint8(at++);
              if (b === 12) { all.set(1200 + font.getUint8(at++), held); held = []; }
              else if (b <= 21) { all.set(b, held); held = []; }
              else if (b === 28) { held.push(font.getInt16(at)); at += 2; }
              else if (b === 29) { held.push(font.getInt32(at)); at += 4; }
              else if (b === 30) { while ((font.getUint8(at) & 15) !== 15 && font.getUint8(at) >> 4 !== 15) at++; at++; held.push(0); }
              else if (b <= 246) held.push(b - 139);
              else if (b <= 250) held.push((b - 247) * 256 + font.getUint8(at++) + 108);
              else held.push(-(b - 251) * 256 - font.getUint8(at++) - 108);
            }
            return all;
          };

          const cff = table("CFF "), tops = index(index(cff + font.getUint8(cff + 2)).end), shared = index(index(tops.end).end).items;
          const top = dict(...tops.items[0]), glyphs = index(cff + (top.get(17)?.[0] ?? 0)).items;
          const [long = 0, own = 0] = top.get(18) ?? [], hidden = dict(cff + own, cff + own + long), more = hidden.get(19)?.[0], subs = more ? index(cff + own + more).items : [];
          const em = font.getUint16(table("head") + 18), hhea = table("hhea"), hmtx = table("hmtx"), wides = font.getUint16(hhea + 34);

          const outlines = (glyph: number): Point[][] => {
            const lines: Point[][] = [], held: number[] = [];
            let x = 0, y = 0, hints = 0, line: Point[] = [], ended = false;
            const to = (dx: number, dy: number): void => { x += dx; y += dy; line.push([x / em, -y / em]); };
            const move = (dx: number, dy: number): void => { line = []; lines.push(line); to(dx, dy); };
            const curve = (ax: number, ay: number, bx: number, by: number, cx: number, cy: number): void => {
              const x0 = x, y0 = y, x1 = x0 + ax, y1 = y0 + ay, x2 = x1 + bx, y2 = y1 + by, x3 = x2 + cx, y3 = y2 + cy;
              for (let i = 1; i <= 8; i++) {
                const t = i / 8, u = 1 - t, a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;
                line.push([(a * x0 + b * x1 + c * x2 + d * x3) / em, -(a * y0 + b * y1 + c * y2 + d * y3) / em]);
              }
              x = x3; y = y3;
            };
            const take = (): number => held.shift() ?? 0;
            // (curves that start and end level or upright by turns; the last may have one number more)
            const turns = (level: boolean): void => {
              while (held.length >= 4) {
                const last = held.length === 5;
                if (level) { const [a, b, c, d] = [take(), take(), take(), take()]; curve(a, 0, b, c, last ? take() : 0, d); }
                else { const [a, b, c, d] = [take(), take(), take(), take()]; curve(0, a, b, c, d, last ? take() : 0); }
                level = !level;
              }
            };
            const run = ([from, end]: [number, number], deep: number): void => {
              if (deep > 10) throw new Error("its letters go too deep");
              for (let at = from; at < end && !ended;) {
                const b = font.getUint8(at++);
                if (b === 28) { held.push(font.getInt16(at)); at += 2; continue; }
                if (b === 255) { held.push(font.getInt32(at) / 65536); at += 4; continue; }
                if (b >= 251) { held.push(-(b - 251) * 256 - font.getUint8(at++) - 108); continue; }
                if (b >= 247) { held.push((b - 247) * 256 + font.getUint8(at++) + 108); continue; }
                if (b >= 32) { held.push(b - 139); continue; }
                switch (b) {
                  case 1: case 3: case 18: case 23: hints += held.length >> 1; break;
                  case 19: case 20: hints += held.length >> 1; at += (hints + 7) >> 3; break;
                  case 4: move(0, held.at(-1) ?? 0); break;
                  case 21: move(held.at(-2) ?? 0, held.at(-1) ?? 0); break;
                  case 22: move(held.at(-1) ?? 0, 0); break;
                  case 5: while (held.length >= 2) to(take(), take()); break;
                  case 6: case 7: for (let level = b === 6; held.length > 0; level = !level) { const by = take(); to(level ? by : 0, level ? 0 : by); } break;
                  case 8: while (held.length >= 6) curve(take(), take(), take(), take(), take(), take()); break;
                  case 24: while (held.length >= 8) curve(take(), take(), take(), take(), take(), take()); to(take(), take()); break;
                  case 25: while (held.length >= 8) to(take(), take()); curve(take(), take(), take(), take(), take(), take()); break;
                  case 26: { let side = held.length % 4 ? take() : 0; while (held.length >= 4) { const [a, c, d, e] = [take(), take(), take(), take()]; curve(side, a, c, d, 0, e); side = 0; } break; }
                  case 27: { let side = held.length % 4 ? take() : 0; while (held.length >= 4) { const [a, c, d, e] = [take(), take(), take(), take()]; curve(a, side, c, d, e, 0); side = 0; } break; }
                  case 30: turns(false); break;
                  case 31: turns(true); break;
                  case 10: case 29: {
                    const of = b === 10 ? subs : shared, one = of[(held.pop() ?? 0) + (of.length < 1240 ? 107 : of.length < 33900 ? 1131 : 32768)];
                    if (!one) throw new Error("it names a piece it has not got");
                    run(one, deep + 1);
                    continue;
                  }
                  case 11: return;
                  case 14: ended = true; break;
                  default: throw new Error(`its letters have what this mod does not know: ${b}`);
                }
                held.length = 0;
              }
            };
            run(glyphs[glyph], 0);
            return lines.filter((one) => one.length > 2);
          };

          // (which letter is which glyph, from the table of the first 65536 letters)
          const cmap = table("cmap"), letters = new Map<string, Letter>();
          for (let i = 0; i < font.getUint16(cmap + 2) && letters.size === 0; i++) {
            const at = cmap + font.getUint32(cmap + 4 + i * 8 + 4);
            if (font.getUint16(at) !== 4) continue;
            const twice = font.getUint16(at + 6), ends = at + 14, starts = ends + twice + 2, steps = starts + twice, ranges = steps + twice;
            for (const letter of "/*LETTERS*/") {
              const code = letter.charCodeAt(0);
              for (let s = 0; s < twice; s += 2) {
                if (code > font.getUint16(ends + s)) continue;
                const start = font.getUint16(starts + s), step = font.getUint16(steps + s), range = font.getUint16(ranges + s);
                if (code < start) break;
                const found = range === 0 ? code + step : font.getUint16(ranges + s + range + (code - start) * 2), glyph = range === 0 || found === 0 ? found & 0xffff : (found + step) & 0xffff;
                if (glyph > 0 && glyph < glyphs.length) letters.set(letter, { wide: font.getUint16(hmtx + Math.min(glyph, wides - 1) * 4) / em, lines: outlines(glyph) });
                break;
              }
            }
          }
          return { up: font.getInt16(hhea + 4) / em, down: -font.getInt16(hhea + 6) / em, letters };
        }

        /** What of some outlines is above a line across, or below it. */
        function side(lines: Point[][], at: number, below: boolean): Point[][] {
          const kept: Point[][] = [], cuts: Array<{ from: Point; to: Point; line: Point[] }> = [];
          const inside = (p: Point): boolean => (below ? p[1] >= at : p[1] < at);
          const across = (a: Point, b: Point): Point => [a[0] + ((b[0] - a[0]) * (at - a[1])) / (b[1] - a[1]), at];
          for (const line of lines) {
            const first = line.findIndex((p, i) => inside(p) && !inside(line[(i + line.length - 1) % line.length]));
            if (first < 0) { if (inside(line[0])) kept.push(line); continue; }
            let part: Point[] = [];
            for (let i = 0; i < line.length; i++) {
              const p = line[(first + i) % line.length], before = line[(first + i + line.length - 1) % line.length], after = line[(first + i + 1) % line.length];
              if (!inside(p)) continue;
              if (!inside(before)) part = [across(before, p)];
              part.push(p);
              if (!inside(after)) { part.push(across(p, after)); cuts.push({ from: part[0], to: part[part.length - 1], line: part }); }
            }
          }
          // (along the line it is in and out by turns, so each end goes on at the one beside it)
          const ends = cuts.flatMap((cut) => [cut.from, cut.to]).sort((a, b) => a[0] - b[0]);
          while (cuts.length > 0) {
            const start = cuts.pop()!, joined = [...start.line];
            for (let end = start.to; ;) {
              const next = ends[ends.indexOf(end) ^ 1], i = cuts.findIndex((cut) => cut.from === next);
              if (i < 0) break;
              joined.push(...cuts[i].line);
              end = cuts[i].to;
              cuts.splice(i, 1);
            }
            kept.push(joined);
          }
          return kept;
        }

        const within = (p: Point, line: Point[]): boolean => {
          let is = false;
          for (let i = 0, j = line.length - 1; i < line.length; j = i++) {
            const [x, y] = line[i], [u, v] = line[j];
            if (y > p[1] !== v > p[1] && p[0] < ((u - x) * (p[1] - y)) / (v - y) + x) is = !is;
          }
          return is;
        };

        /** Outlines without holes: cut across the middle of each, by parts that lie over each other by twice `lap`. */
        function whole(lines: Point[][], lap: number): Point[][] {
          const middles = lines.filter((line, i) => lines.filter((other, j) => i !== j && within(line[0], other)).length % 2 === 1)
            .map((hole) => { const ys = hole.map((p) => p[1]); return { at: (Math.min(...ys) + Math.max(...ys)) / 2, high: Math.max(...ys) - Math.min(...ys) }; }).sort((a, b) => a.at - b.at);
          const parts: Point[][] = [];
          let rest = lines;
          for (const { at, high } of middles) {
            const over = Math.min(lap, high / 4);
            parts.push(...side(rest, at + over, false));
            rest = side(rest, at - over, true);
          }
          return [...parts, ...rest];
        }

        for (const name of [/*FONTS*/])
          romfs.load(`Font2/Scalable/${name}.Nin_Ounce_NVN2.bfotf.zs`, { zstd: true }).then((file) => { numberFonts.set(name, readFont(openFont(new Uint8Array(file)))); })
            .catch((error: unknown) => log.info(`The numbers have the plain letters, since the game's own (${name}) could not be read: ${error}`));

        type NumberOf = { font: string; size: number; line: number; color: `#${string}`; align?: "center" | "end"; text: string; style: StyleRef };

        /** A number in the game's own letters for them, or in the plain ones where they are not there. */
        function GameNumber({ font, size, line, color, align, text, style }: NumberOf): UiElement {
          const there = useGame(() => numberFonts.has(font)), of = there ? numberFonts.get(font) : undefined;
          const letters = [...text].map((letter) => of?.letters.get(letter));
          if (!of || letters.some((letter) => !letter)) return <Text style={style}>{text}</Text>;
          const wide = letters.reduce((sum, letter) => sum + (letter?.wide ?? 0), 0) * size, base = (line - (of.up + of.down) * size) / 2 + of.up * size;
          // (where two parts of a letter meet, both fade: as much as makes one of them again. What hangs over the letters is drawn too)
          const clear = color.length > 7 ? Number.parseInt(color.slice(7), 16) / 255 : 1, lap = clear >= 1 ? 1 : clear <= 0 ? 0 : (1 - Math.sqrt(1 - clear)) / clear - 0.5, edge = Math.ceil(size / 8);
          return (
            <Box style={[style, { display: "flex", flexDirection: "row", alignItems: "start", justifyContent: align ?? "start" }]}>
              <Canvas style={{ flexShrink: 0, size: { width: wide + edge * 2, height: line + edge * 2 }, margin: -edge }} onDraw={(d) => {
                let x = edge;
                for (const letter of letters) {
                  if (!letter) continue;
                  for (const part of whole(letter.lines, lap / size)) d.path({ points: part.map(([px, py]) => [x + px * size, edge + base + py * size] as const), closed: true, fill: color });
                  x += letter.wide * size;
                }
              }} />
            </Box>
          );
        }


        """;
}
