import camera from "longshot/camera";
import { flags, mapLoading, state, update } from "longshot/game";
import { pad } from "longshot/input";
import log from "longshot/log";
import { damageTaken, remove } from "longshot/rules";
import { Box, Text, hideGameHud, mount, screen, styles } from "longshot/ui";

export interface Point { x: number; y: number; z: number }
/** Where the camera is, the point it looks at, how wide it sees (degrees, top to bottom) and how far it leans (degrees). */
export interface View { at: Point; look: Point; fov: number; roll: number }
/**
 * Something said: by whom, how long after the shot begins, and for how long. In the game's text box all stands still until the player
 * goes on, and then goes on from `on`; or the rest goes on `meanwhile`.
 */
export interface Line { who: string; says: string; at: number; seconds: number; on?: number; meanwhile?: boolean }
/** `blend`: the seconds it takes to come over from the view before it (0: a cut). No `to`: the camera stands still. */
export interface Shot { seconds: number; ease: string; blend: number; from: View; to?: View; lines: Line[] }
/**
 * Something that happens at a time. A "moment" is told to scripts, an "own-sound" is a file of the mod's; the rest the
 * game's event does, and this script only when there is none: a "flag", a "number", or what to "add" to one. `live`: the number
 * is one of the game's as the cutscene begins (`rupees`).
 */
export interface Cue { at: number; do: string; name: string; value?: number; live?: string }
/** A place and the way someone there faces, in degrees (0 is +z, 90 is +x). */
export interface Pose extends Point { yaw: number }
/** What it reads of the game as it begins, for what is written in braces: a mod without any does not give it. */
export interface Reads {
  numbers?: () => Record<string, number>; link?: () => Pose | null;
  cast?: (file: string) => readonly Someone[]; bones?: (key: string) => readonly Bone[] | null;
}
export interface Angles { yaw: number; pitch: number; roll: number }
export interface Someone { key: string; position: Point | null; rotation: Angles | null; scale: Point | null }
export interface Bone { name: string; index: number; parent: number; rotation: Angles; translation: Point; scale: Point }
/** What a frame goes with or looks at: someone (a bone of theirs), or a point of the scene: when, x, y, z and the way it faces. */
export interface Target { who?: string; bone?: string; height?: number; keys?: number[][]; in?: number }
/** A node whose place is known in the game only: its keys are when, its own place and turn, and how far it follows, turns and looks. What is `in` it, by its number from 1, is in its space. */
export interface Frame { keys: number[][]; in?: number; follow?: Target; look?: Target; steady: number }
/** Who that is: the actor's file (none: Link), where the map has them (near) and where the scene does (at). */
export interface Person { file: string; made?: boolean; at: Pose; near: Point }
/**
 * `event`: the mod's own event of the game, which says the lines in the game's text box and moves who is in it. It starts while the flag `go` is on,
 * and counts `cue` up as it goes: 1 as the first line's box opens, 2 as it closes, 3 as the second opens... and once more at the end.
 * `live` has the flags that numbers of the game's are put into first, for its lines and flags to show and copy.
 * `around`: where Link is in its points. They are moved and turned to where he is as it begins.
 */
export interface Scene {
  map: string; bars: boolean; skip: boolean; event?: GameEvent; around?: Pose; shots: Shot[];
  // One made in Godot's Animation panel has these in place of shots; its lines' `at` is from the cutscene's start.
  seconds?: number; blend?: number; camera?: number[][]; lines?: Line[]; cues?: Cue[];
  frames?: Frame[]; people?: Record<string, Person>;
}
/**
 * The game's event behind one, and the mod's flags between the two: `go` asks for it, and `cue` is how far it is.
 * `cuts`: when the view jumps to another angle, which only the event can set. It counts them in the flag as it does.
 */
interface GameEvent { go: string; cue: string; live?: Record<string, string>; cuts?: { flag: string; at: number[] } }
/** `stopped`: a map load, one of the game's own events or `stop()` ended it. */
export type How = "finished" | "skipped" | "stopped";
export interface Ended { cutscene: string; how: How }
export interface Reached { cutscene: string; moment: string }

const s = styles({
  bar: {
    position: "absolute", size: { width: "100%", height: 130 }, background: "#000000",
    enter: { opacity: 0, duration: 0.4 }, exit: { opacity: 0, duration: 0.4 },
  },
  top: { inset: { left: 0, top: 0 } },
  bottom: { inset: { left: 0, bottom: 0 } },
  hint: { position: "absolute", inset: { right: 48, bottom: 48 }, fontSize: 26, color: "#ffffffa0" },
  said: {
    position: "absolute", inset: { left: 0, bottom: 160 }, size: { width: "100%" }, justifyContent: "center",
    enter: { opacity: 0, duration: 0.2 }, exit: { opacity: 0, duration: 0.2 },
  },
  box: {
    flexDirection: "column", gap: 6, maxSize: { width: 1240 }, padding: { left: 40, right: 40, top: 20, bottom: 24 },
    background: "#000000b8", borderRadius: 18, font: "game",
  },
  who: { color: "#ffd98a", fontSize: 30, fontWeight: "bold" },
  says: { color: "#ffffff", fontSize: 38 },
});

/** The whole screen in the UI's own units: 1920 x 1080, and more across or down on a screen of another shape. */
function whole() {
  const now = screen();
  return { size: now ? { width: now.width / now.scale, height: now.height / now.scale } : { width: 1920, height: 1080 } };
}

function Picture({ scene, line }: { scene: Scene; line: Line | null }) {
  return (
    <Box style={whole()}>
      {scene.bars && <Box key="top" style={[s.bar, s.top]} />}
      {scene.bars && <Box key="bottom" style={[s.bar, s.bottom]} />}
      {scene.skip && <Text key="hint" style={s.hint}>+  Skip</Text>}
      {line && (
        <Box key="said" style={s.said}>
          <Box style={s.box}>
            {line.who !== "" && <Text style={s.who}>{line.who}</Text>}
            <Text style={s.says}>{line.says}</Text>
          </Box>
        </Box>
      )}
    </Box>
  );
}

const between = (a: number, b: number, k: number) => a + (b - a) * k;
const point = (a: Point, b: Point, k: number) => ({ x: between(a.x, b.x, k), y: between(a.y, b.y, k), z: between(a.z, b.z, k) });
const mix = (a: View, b: View, k: number): View =>
  ({ at: point(a.at, b.at, k), look: point(a.look, b.look, k), fov: between(a.fov, b.fov, k), roll: between(a.roll, b.roll, k) });

function eased(ease: string, share: number): number {
  const k = Math.min(1, Math.max(0, share));
  return ease === "even" ? k : ease === "in" ? k * k : ease === "out" ? k * (2 - k) : k * k * (3 - 2 * k);
}

/** The lines in the order they begin, in seconds of the whole cutscene, and how long that is. */
function linesOf(scene: Scene): { all: Line[]; whole: number } {
  const all: Line[] = (scene.lines ?? []).map((one) => ({ ...one }));
  let begins = 0;
  for (const { seconds, lines } of scene.shots) {
    for (const one of lines) all.push({ ...one, at: begins + one.at, on: begins + (one.on ?? one.at) });
    begins += seconds;
  }
  return { all: all.sort((a, b) => a.at - b.at), whole: scene.seconds ?? begins };
}

/** The view at a time. `game`: what the game's own camera saw as it began, which the first view may come over from. */
function viewAt(scene: Scene, time: number, game: View, live: Live | null): View {
  const keys = scene.camera;
  if (keys) {
    const view = (k: number[]): View => ({ at: { x: k[1]!, y: k[2]!, z: k[3]! }, look: { x: k[4]!, y: k[5]!, z: k[6]! }, fov: k[7]!, roll: k[8]! });
    let i = 0;
    while (i + 1 < keys.length && keys[i + 1]![0]! <= time) i++;
    const from = keys[i]!, to = keys[i + 1], blend = scene.blend ?? 0;
    const kept = to && time > from[0]! ? mix(view(from), view(to), (time - from[0]!) / (to[0]! - from[0]!)) : view(from);
    const now = live && from[9] ? live.seen(kept, from[9], time) : kept;
    return time < blend ? mix(game, now, eased("smooth", time / blend)) : now;
  }
  let before = game, begins = 0;
  for (const [i, shot] of scene.shots.entries()) {
    const t = time - begins;
    if (t < shot.seconds || i === scene.shots.length - 1) {
      const now = shot.to ? mix(shot.from, shot.to, eased(shot.ease, t / shot.seconds)) : shot.from;
      return t < shot.blend ? mix(before, now, eased("smooth", t / shot.blend)) : now;
    }
    before = shot.to ?? shot.from;
    begins += shot.seconds;
  }
  return before;
}

/** The camera's keys of a cutscene around Link, moved and turned from where he is in them to where he is now. */
function moved(keys: number[][], from: Pose, to: Pose): number[][] {
  const turn = (to.yaw - from.yaw) * Math.PI / 180, sin = Math.sin(turn), cos = Math.cos(turn);
  const at = (x: number, y: number, z: number) =>
    [to.x + (x - from.x) * cos + (z - from.z) * sin, to.y + y - from.y, to.z - (x - from.x) * sin + (z - from.z) * cos];
  return keys.map((k) => k[9] ? k : [k[0]!, ...at(k[1]!, k[2]!, k[3]!), ...at(k[4]!, k[5]!, k[6]!), k[7]!, k[8]!]);
}

// ---- what is where someone is in the game ----

/** A rotation as a quaternion: x, y, z, w. */
type Turn = [number, number, number, number];
interface Place { at: Point; turn: Turn }
type Live = ReturnType<typeof liveOf>;

const plus = (a: Point, b: Point): Point => ({ x: a.x + b.x, y: a.y + b.y, z: a.z + b.z });
const less = (a: Point, b: Point): Point => ({ x: a.x - b.x, y: a.y - b.y, z: a.z - b.z });
const times = (a: Point, k: number): Point => ({ x: a.x * k, y: a.y * k, z: a.z * k });
const cross = (a: Point, b: Point): Point => ({ x: a.y * b.z - a.z * b.y, y: a.z * b.x - a.x * b.z, z: a.x * b.y - a.y * b.x });
const dot = (a: Point, b: Point) => a.x * b.x + a.y * b.y + a.z * b.z;
const long = (a: Point) => Math.sqrt(dot(a, a));
const unit = (a: Point): Point => times(a, 1 / (long(a) || 1));

const turnBy = (a: Turn, b: Turn): Turn => [
  a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1], a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
  a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3], a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2],
];
function turned(q: Turn, v: Point): Point {
  const u = { x: q[0], y: q[1], z: q[2] }, t = times(cross(u, v), 2);
  return plus(plus(v, times(t, q[3])), cross(u, t));
}
const about = (x: number, y: number, z: number, degrees: number): Turn => {
  const half = degrees * Math.PI / 360, s = Math.sin(half);
  return [x * s, y * s, z * s, Math.cos(half)];
};
const facing = (yaw: number) => about(0, 1, 0, yaw);
/** The game's yaw, pitch (its front up) and roll. */
const angled = (a: Angles) => turnBy(turnBy(facing(a.yaw), about(1, 0, 0, -a.pitch)), about(0, 0, 1, a.roll));
function turnTo(a: Turn, b: Turn, k: number): Turn {
  let c = a[0] * b[0] + a[1] * b[1] + a[2] * b[2] + a[3] * b[3];
  const sign = c < 0 ? -1 : 1;
  c *= sign;
  const angle = Math.acos(Math.min(1, c)), s = Math.sin(angle);
  const p = s < 1e-4 ? 1 - k : Math.sin((1 - k) * angle) / s, q = (s < 1e-4 ? k : Math.sin(k * angle) / s) * sign;
  const made = [0, 1, 2, 3].map((i) => a[i]! * p + b[i]! * q), size = Math.hypot(...made) || 1;
  return made.map((one) => one / size) as Turn;
}
/** What is right of and above someone who looks along a direction without leaning. */
function level(ahead: Point): { right: Point; up: Point } {
  const right = unit(cross(ahead, Math.abs(ahead.y) > 0.999 ? { x: 0, y: 0, z: -1 } : { x: 0, y: 1, z: 0 }));
  return { right, up: cross(right, ahead) };
}
/** The turn whose -z is along a direction, as a camera's is. */
function toward(ahead: Point): Turn {
  const { right: x, up: y } = level(ahead), z = times(ahead, -1), trace = x.x + y.y + z.z;
  if (trace > 0) { const s = Math.sqrt(trace + 1) * 2; return [(y.z - z.y) / s, (z.x - x.z) / s, (x.y - y.x) / s, s / 4]; }
  if (x.x > y.y && x.x > z.z) { const s = Math.sqrt(1 + x.x - y.y - z.z) * 2; return [s / 4, (y.x + x.y) / s, (z.x + x.z) / s, (y.z - z.y) / s]; }
  if (y.y > z.z) { const s = Math.sqrt(1 + y.y - x.x - z.z) * 2; return [(y.x + x.y) / s, s / 4, (z.y + y.z) / s, (z.x - x.z) / s]; }
  const s = Math.sqrt(1 + z.z - x.x - y.y) * 2;
  return [(z.x + x.z) / s, (z.y + y.z) / s, s / 4, (x.y - y.x) / s];
}

/** A row of keys at a time: the first number of each is when. */
function rowAt(keys: number[][], time: number): number[] {
  let i = 0;
  while (i + 1 < keys.length && keys[i + 1]![0]! <= time) i++;
  const from = keys[i]!, to = keys[i + 1];
  if (!to || time <= from[0]!) return from;
  const k = (time - from[0]!) / (to[0]! - from[0]!);
  return from.map((value, at) => between(value, to[at]!, k));
}

/** Works out a scene's frames from where its people are in the game now. `origin`: where the scene's own zero is. */
function liveOf(frames: Frame[], people: Record<string, Person>, reads: Reads, origin: () => Place) {
  const known = new Map<string, string>(), last = new Map<string, Someone>(), steadied = new Map<Target, Point>();
  // (one the game is to make is none of those that are there already)
  const there = new Set(Object.values(people).filter((one) => one.made).flatMap((one) => (reads.cast?.(one.file) ?? []).map((found) => found.key)));
  let step = 0, inside = 0;

  function look(id: string): Someone | null {
    const who = people[id]!, key = known.get(id);
    const all = (reads.cast?.(who.file) ?? []).filter((one) => one.position);
    let found = key === undefined ? undefined : all.find((one) => one.key === key);
    if (!found && key === undefined) {
      const free = all.filter((one) => ![...known.values()].includes(one.key) && !(who.made && there.has(one.key)));
      const far = (one: Someone) => long(less(one.position!, who.near));
      found = free.sort((a, b) => far(a) - far(b))[0];
      if (found) known.set(id, found.key);
    }
    if (found) last.set(id, found);
    return found ?? last.get(id) ?? null;
  }
  /** Where someone stands. When the game does not have them, where the scene does. */
  function stands(id: string): Place {
    const now = look(id);
    if (now?.position) return { at: now.position, turn: facing(now.rotation?.yaw ?? 0) };
    const { at } = people[id]!, zero = origin();
    return { at: plus(zero.at, turned(zero.turn, at)), turn: turnBy(zero.turn, facing(at.yaw)) };
  }
  /** Where a bone is from where they stand. */
  function boneOf(id: string, target: Target): Point {
    const now = look(id), bones = now ? reads.bones?.(now.key) : null;
    let bone = bones?.find((one) => one.name === target.bone);
    if (!now || !bones || !bone) return { x: 0, y: target.height ?? 1, z: 0 };
    let at: Point = { x: 0, y: 0, z: 0 };
    for (let deep = 0; bone && deep < 64; deep++) {
      const { rotation, translation, scale, parent }: Bone = bone;
      at = plus(translation, turned(angled(rotation), { x: at.x * scale.x, y: at.y * scale.y, z: at.z * scale.z }));
      bone = bones.find((one) => one.index === parent);
    }
    const size = now.scale ?? { x: 1, y: 1, z: 1 };
    return turned(now.rotation ? angled(now.rotation) : [0, 0, 0, 1], { x: at.x * size.x, y: at.y * size.y, z: at.z * size.z });
  }
  function placeOf(target: Target, time: number, steady: number): Place {
    if (target.who === undefined) {
      const [, x, y, z, yaw] = rowAt(target.keys!, time) as [number, number, number, number, number], over = target.in ? frame(target.in, time) : origin();
      const ahead = turned(over.turn, turned(facing(yaw), { x: 0, y: 0, z: 1 }));
      return { at: plus(over.at, turned(over.turn, { x, y, z })), turn: facing(Math.atan2(ahead.x, ahead.z) * 180 / Math.PI) };
    }
    const place = stands(target.who);
    if (target.bone === undefined) return place;
    // Only the bone's own movement is evened out: what follows someone who walks does not fall behind.
    const now = boneOf(target.who, target), was = steadied.get(target);
    const even = was && steady > 0 ? point(was, now, 1 - Math.exp(-step / steady)) : now;
    steadied.set(target, even);
    return { at: plus(place.at, even), turn: place.turn };
  }
  function frame(number: number, time: number): Place {
    if (inside > 16) throw new Error("the cutscene's live nodes go round in a circle");
    inside++;
    try {
      const { keys, in: over, follow, look, steady } = frames[number - 1]!, k = rowAt(keys, time), base = over ? frame(over, time) : origin();
      let at = plus(base.at, turned(base.turn, { x: k[1]!, y: k[2]!, z: k[3]! }));
      const turns = follow && k[9]! > 0, target = follow ? placeOf(follow, time, steady) : null;
      if (target) at = point(at, target.at, k[8]!);
      const size = Math.hypot(k[4]!, k[5]!, k[6]!, k[7]!) || 1;
      let turn = turnBy(base.turn, [k[4]! / size, k[5]! / size, k[6]! / size, k[7]! / size]);
      if (turns && target) turn = turnTo(turn, target.turn, k[9]!);
      if (look) {
        const way = less(placeOf(look, time, steady).at, at);
        if (long(way) > 0.01) turn = turnTo(turn, toward(unit(way)), k[10]!);
      }
      return { at, turn };
    } finally { inside--; }
  }
  // (a skeleton is looked for as it is first asked for, and found a frame later)
  for (const one of frames) for (const target of [one.follow, one.look]) if (target?.who !== undefined && target.bone !== undefined) boneOf(target.who, target);

  let shown = 0;
  return {
    tick(dt: number) { step = dt; },
    /** A view that is kept in a frame's space, in the map's. */
    seen(view: View, number: number, time: number): View {
      if (number !== shown) steadied.clear(); // (a cut does not drift in)
      shown = number;
      const place = frame(number, time), ahead = unit(less(view.look, view.at)), { right, up } = level(ahead), lean = -view.roll * Math.PI / 180;
      const side = turned(place.turn, plus(times(right, Math.cos(lean)), times(up, Math.sin(lean)))), flat = level(turned(place.turn, ahead));
      return {
        at: plus(place.at, turned(place.turn, view.at)), look: plus(place.at, turned(place.turn, view.look)), fov: view.fov,
        roll: -Math.atan2(dot(side, flat.up), dot(side, flat.right)) * 180 / Math.PI,
      };
    },
  };
}

/** Sets a flag of the game's. True when it is set, or never can be (the log says why). */
function setFlag(cue: Cue): boolean {
  try {
    const value = cue.do === "add" ? flags.get(cue.name) + (cue.value ?? 0) : cue.value ?? 0;
    return flags.set(cue.name, value);
  } catch (err) {
    log.warn(`The flag ${cue.name} was not set: ${err}`);
    return true;
  }
}

/** Sets it once the game takes it: a flag can be set in play only. */
function setSoon(cue: Cue) {
  if (setFlag(cue)) return;
  const later = update.on(() => { if (setFlag(cue)) later.off(); });
}

/** Takes a request for an event back. A flag can only be set in play, so elsewhere it is tried until it can be. */
const takeBack = (go: string) => setSoon({ at: 0, do: "flag", name: go, value: 0 });

/** `load`: loads a sound file of the mod's; only a mod with sounds in its cutscenes gives it. */
export function player(scenes: Record<string, Scene>, load?: (file: string) => { play(): unknown }, reads: Reads = {}) {
  const listeners: Array<(e: Ended) => void> = [], hearers: Array<(e: Reached) => void> = [];
  const sounds = new Map<string, { play(): unknown }>();
  if (load) {
    for (const scene of Object.values(scenes)) {
      for (const cue of scene.cues ?? []) if (cue.do === "own-sound" && !sounds.has(cue.name)) sounds.set(cue.name, load(cue.name));
    }
  }
  // The one that plays, or waits for the game to be in play; and the one that plays.
  let asked: string | null = null, playing: string | null = null;
  let halt = (_how: How) => {};

  /** Plays a cutscene once the game is in play. Answers how it ended, or "refused" when it did not begin (the log says why). */
  function play(name: string): Promise<How | "refused"> {
    const refuse = (why: string) => {
      log.warn(`The cutscene ${name} was not played: ${why}`);
      return "refused" as const;
    };
    const id = Object.keys(scenes).find((known) => known.toLowerCase() === String(name).trim().toLowerCase());
    if (id === undefined) return Promise.resolve(refuse("there is none of that name."));
    if (asked !== null) return Promise.resolve(refuse(`${asked} is playing.`));
    asked = id;
    return new Promise((answer) => {
      // A rule may ask while the map still loads: it begins with play, or not at all after ten seconds.
      let waited = 0;
      const refused = (why: string) => { wait.off(); asked = null; answer(refuse(why)); };
      const wait = update.on((f) => {
        waited += f.dt;
        if (state().mode !== "play" || !camera.state()) {
          if (waited > 10) refused("the game was not in play.");
          return;
        }
        const scene = scenes[id]!;
        if (scene.map !== "" && state().map !== scene.map) return refused(`it is of the map ${scene.map}.`);
        try {
          begin(id, scene, answer);
          wait.off();
        } catch (err) {
          refused(`${err}`);
        }
      });
    });
  }

  function begin(name: string, written: Scene, answer: (how: How) => void) {
    // The numbers in braces are what they are now, and one around Link is where he is now.
    const numbers = Object.fromEntries(Object.entries(reads.numbers?.() ?? {}).map(([key, value]) => [key, Math.floor(value)]));
    const scene: Scene = { ...written, cues: written.cues?.map((cue) => cue.live ? { ...cue, value: numbers[cue.live] ?? 0 } : cue) };
    let zero: Place = { at: { x: 0, y: 0, z: 0 }, turn: [0, 0, 0, 1] };
    const live = scene.frames ? liveOf(scene.frames, scene.people ?? {}, reads, () => zero) : null;
    const aim = () => {
      if (!written.around || !written.camera) return;
      const me = reads.link?.();
      if (!me) throw new Error("it is around Link, and where he is cannot be read");
      scene.camera = moved(written.camera, written.around, me);
      const turn = facing(me.yaw - written.around.yaw);
      zero = { at: less(me, turned(turn, written.around)), turn };
    };
    aim();
    // What it takes, each with what gives it back: all of it is given back however the cutscene ends.
    const back: Array<() => void> = [];
    const giveBack = () => {
      for (const undo of back.splice(0).reverse()) {
        try { undo(); } catch (err) { log.warn(`After the cutscene ${name}: ${err}`); }
      }
    };
    const game = camera.state()!;
    const fov = scene.camera?.[0]?.[7] ?? scene.shots[0]?.from.fov ?? 50;
    const before: View = { at: game.position, look: game.target, fov: game.fov ?? fov, roll: 0 };
    let time = 0, skip = false, armed = false;
    let line: Line | null = null;
    // With an event of the game: "asked" until it starts, then "on". "none": the mod shows the lines itself.
    let event: "none" | "asked" | "on" = scene.event ? "asked" : "none";
    let waited = 0, wanted = false, clean = false, ran = false, away = 0, cue = 0, until = 0, speed = 1, cut = 0;
    const { all, whole } = linesOf(scene);
    for (const one of all) one.says = one.says.replace(/\{(\w+:\w+)\}/g, (hole, key: string) => key in numbers ? `${numbers[key]}` : hole);
    // (the game shows one at a time, so one ends as the next begins)
    const said = all.map((one, i) => {
      const to = Math.min(one.at + one.seconds, all[i + 1]?.at ?? whole);
      // `until`: the time it stands at while the box is open. Beside a line that is a frame before its end, so that a cut there waits too.
      return one.meanwhile ? { from: one.at, to, until: Math.max(one.at, to - 1 / 30) } : { from: one.at, to: one.on ?? one.at, until: one.at };
    });
    const cues = [...scene.cues ?? []].sort((a, b) => a.at - b.at);
    /** Does what is due by a time: what only a script can, and the event's part too when there is no event. */
    const happen = (until: number, flagsToo: boolean) => {
      while (cues.length > 0 && cues[0]!.at <= until) {
        const cue = cues.shift()!;
        if (cue.do === "moment") {
          for (const run of [...hearers]) {
            try { run({ cutscene: name, moment: cue.name }); } catch (err) { log.error(`At ${cue.name} of the cutscene ${name}: ${err}`); }
          }
        } else if (cue.do === "own-sound") sounds.get(cue.name)?.play();
        else if (flagsToo) setSoon(cue);
      }
    };
    try {
      const view = camera.override({ fov });
      back.push(() => view.release());
      // Nothing hurts Link while he cannot be moved.
      const safe = damageTaken.add({ scale: 0, last: true });
      back.push(() => remove(safe));
      const hold = pad.intercept((d) => {
        // (a + already held as it begins is let go of first)
        if (!d.buttons.plus) armed = true;
        else if (armed && scene.skip) skip = true;
        d.cancel();
      }, { exclusive: true });
      back.push(() => hold.off());

      // The picture the mod draws itself. Not over an event: hiding the game's 2D hides its text box too.
      let picture: ReturnType<typeof mount> | null = null;
      const ownPicture = () => {
        event = "none";
        const hud = hideGameHud();
        back.push(() => hud.release());
        const shown = picture = mount(<Picture scene={scene} line={null} />, { surface: "hud", stack: false, hideWithGame: false });
        back.push(() => shown.unmount());
      };
      if (scene.event) {
        back.push(() => { if (event === "asked") takeBack(scene.event!.go); });
        try {
          flags.set(scene.event.cue, 0);
          if (scene.event.cuts) flags.set(scene.event.cuts.flag, 0);
          for (const [key, flag] of Object.entries(scene.event.live ?? {})) flags.set(flag, numbers[key] ?? 0);
          if (!flags.set(scene.event.go, 1)) throw new Error("the game is not in play");
        } catch (err) {
          log.warn(`The cutscene ${name} shows its lines itself: its event cannot be asked for (${err}). A mod's new events and lines are there after the game is restarted.`);
          ownPicture();
        }
      } else ownPicture();

      let drawn = before;
      const draw = () => {
        const now = viewAt(scene, time, before, live);
        // (the camera may not be on the point it looks at, on the way to the new view either)
        if (long(less(now.at, drawn.look)) < 0.02) { view.setTarget(now.look); view.setPosition(now.at); }
        else { view.setPosition(now.at); view.setTarget(now.look); }
        drawn = now;
        view.setFov(now.fov);
        view.setRoll(now.roll);
        if (!picture) return;
        // Of the lines that are on, the one that began last.
        let saying: Line | null = null;
        for (const one of all) if (one.at <= time && time < one.at + one.seconds) saying = one;
        if (saying !== line) picture.update(<Picture scene={scene} line={line = saying} />);
      };
      draw();

      const end = (how: How) => {
        // The story's flags are set however little of it was seen; one stopped leaves them.
        const left = how === "stopped" ? [] : cues.splice(0).filter((cue) => event !== "on" || how === "skipped");
        giveBack();
        for (const cue of left) if (cue.do !== "moment" && cue.do !== "own-sound") setSoon(cue);
        asked = playing = null;
        halt = () => {};
        log.info(`The cutscene ${name} ${how === "finished" ? "finished" : how === "skipped" ? "was skipped" : "was stopped"}.`);
        answer(how);
        for (const run of [...listeners]) {
          try { run({ cutscene: name, how }); } catch (err) { log.error(`After the cutscene ${name}: ${err}`); }
        }
      };
      const loads = mapLoading.on(() => end("stopped"));
      back.push(() => loads.off());

      /** Waits for the event to start. After three seconds without it the mod shows the lines itself. */
      const waitForEvent = (dt: number, mode: string) => {
        // Its first step takes the flag back. (a flag set reads so a frame later: the count may still be the last time's)
        const go = flags.get(scene.event!.go) !== 0, count = flags.get(scene.event!.cue);
        if (go) wanted = true;
        if (count === 0) clean = true;
        if ((wanted && !go) || (clean && count > 0)) {
          event = "on";
          until = said[0]?.from ?? whole;
          try { aim(); } catch { /* (it stays aimed as it was asked for) */ } // (the event keeps where he is as it starts)
          hold.off(); // (the game holds Link now, and A is its text box's)
        } else if ((waited += dt) > 3) {
          if (mode !== "play") return end("stopped"); // (another event of the game's is in its way)
          log.warn(`The cutscene ${name} shows its lines itself: its event did not start.`);
          flags.set(scene.event!.go, 0);
          ownPicture();
        }
      };
      /**
       * The time while the event runs: it stands still at a line until the player goes on. Beside one that the rest goes on
       * with, it waits at the line's end, and goes faster to the next one when they went on early. Answers how the event ended, once it has.
       */
      const follow = (dt: number, mode: string): How | null => {
        const heard = flags.get(scene.event!.cue);
        if (heard !== cue) {
          cue = heard;
          away = 0;
          const at = said[(cue - 1) >> 1];
          if (!at) { happen(whole, false); return "finished"; }
          if (cue % 2 === 1) { time = Math.max(time, at.from); until = at.until; speed = 1; }
          else {
            until = said[cue / 2]?.from ?? whole;
            if (!all[(cue - 1) >> 1]!.meanwhile) time = Math.max(time, at.to);
            const gap = until - at.to;
            if (gap > 0) speed = Math.max(1, (until - time) / gap); else time = until;
          }
        }
        time = Math.min(until, time + dt * speed);
        const cuts = scene.event!.cuts;
        if (cuts) {
          // The rest of the view jumps as the event has the angle jump, neither before nor after.
          const done = flags.get(cuts.flag);
          if (done > cut) time = Math.max(time, cuts.at[(cut = done) - 1] ?? 0);
          time = Math.min(time, (cuts.at[cut] ?? Infinity) - 0.001);
        }
        // Back in play without the last cue: the event was cut short. (one the game never told as one is given a minute a line)
        if (mode !== "play") ran = true;
        away = mode === "play" ? away + dt : 0;
        return away > (ran ? 0.5 : 60) ? "skipped" : null;
      };

      const frames = update.on((f) => {
        const mode = state().mode;
        if (mode === "paused") return;
        live?.tick(f.dt);
        if (event === "asked") return waitForEvent(f.dt, mode);
        if (event === "on") {
          const how = follow(f.dt, mode);
          if (how) return end(how);
        }
        else {
          if (mode !== "play") return end("stopped");
          if (skip) return end("skipped");
          time += f.dt;
        }
        happen(time, event !== "on");
        if (time >= whole && event !== "on") return end("finished"); // (the event's last count ends one with an event)
        try { draw(); } catch (err) {
          log.warn(`In the cutscene ${name}: ${err}`);
          end("stopped");
        }
      });
      back.push(() => frames.off());
      halt = end;
      playing = name;
    } catch (err) {
      giveBack();
      throw err;
    }
  }

  return {
    play,
    /** Ends the one that plays. */
    stop: () => halt("stopped"),
    /** The name of the one that plays, or null. */
    playing: () => playing,
    /** Runs your function each time one ends: `e.cutscene` is its name, `e.how` finished, skipped or stopped. */
    ended: { on(run: (e: Ended) => void) { listeners.push(run); } },
    /** Runs your function at each moment named in one's timeline: `e.cutscene` is its name, `e.moment` the moment's. */
    reached: { on(run: (e: Reached) => void) { hearers.push(run); } },
  };
}
