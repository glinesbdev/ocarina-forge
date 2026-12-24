import camera from "longshot/camera";
import { flags, mapLoading, state, update } from "longshot/game";
import { pad } from "longshot/input";
import log from "longshot/log";
import { damageTaken, remove } from "longshot/rules";
import { Box, Text, hideGameHud, mount, screen, styles } from "longshot/ui";

export interface Point { x: number; y: number; z: number }
/** Where the camera is, the point it looks at, how wide it sees (degrees, top to bottom) and how far it leans (degrees). */
export interface View { at: Point; look: Point; fov: number; roll: number }
/** Something said: by whom, how long after the shot begins, and for how long. */
export interface Line { who: string; says: string; at: number; seconds: number }
/** `blend`: the seconds it takes to come over from the view before it (0: a cut). No `to`: the camera stands still. */
export interface Shot { seconds: number; ease: string; blend: number; from: View; to?: View; lines: Line[] }
/**
 * `event`: the mod's own event of the game, which says the lines in the game's text box. It starts while the flag `go` is on,
 * and counts `cue` up as it goes: 1 as the first line's box opens, 2 as it closes, 3 as the second opens... and once more at the end.
 */
export interface Scene { map: string; bars: boolean; skip: boolean; event?: { go: string; cue: string }; shots: Shot[] }
/** `stopped`: a map load, one of the game's own events or `stop()` ended it. */
export type How = "finished" | "skipped" | "stopped";
export interface Ended { cutscene: string; how: How }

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

/** The lines in the order they begin, in seconds of the whole cutscene. The game shows one at a time, so one ends as the next begins. */
function inOrder(scene: Scene): { from: number; to: number }[] {
  const all: { from: number; to: number }[] = [];
  let begins = 0;
  for (const { seconds, lines } of scene.shots) {
    for (const one of lines) all.push({ from: begins + one.at, to: begins + one.at + one.seconds });
    begins += seconds;
  }
  all.sort((a, b) => a.from - b.from);
  return all.map((one, i) => ({ from: one.from, to: Math.min(one.to, all[i + 1]?.from ?? begins) }));
}

/** Takes a request for an event back. A flag can only be set in play, so elsewhere it is tried until it can be. */
function takeBack(go: string) {
  if (flags.set(go, 0)) return;
  const later = update.on(() => { if (flags.set(go, 0)) later.off(); });
}

export function player(scenes: Record<string, Scene>) {
  const listeners: Array<(e: Ended) => void> = [];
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

  function begin(name: string, scene: Scene, answer: (how: How) => void) {
    // What it takes, each with what gives it back: all of it is given back however the cutscene ends.
    const back: Array<() => void> = [];
    const giveBack = () => {
      for (const undo of back.splice(0).reverse()) {
        try { undo(); } catch (err) { log.warn(`After the cutscene ${name}: ${err}`); }
      }
    };
    const game = camera.state()!;
    let before: View = { at: game.position, look: game.target, fov: game.fov ?? scene.shots[0]!.from.fov, roll: 0 };
    let at = 0, begun = 0, time = 0, skip = false, armed = false;
    let line: Line | null = null;
    // With an event of the game: "asked" until it starts, then "on". "none": the mod shows the lines itself.
    let event: "none" | "asked" | "on" = scene.event ? "asked" : "none";
    let waited = 0, wanted = false, clean = false, ran = false, away = 0, cue = 0, until = 0, speed = 1;
    const said = inOrder(scene), whole = scene.shots.reduce((sum, shot) => sum + shot.seconds, 0);
    try {
      const view = camera.override({ fov: scene.shots[0]!.from.fov });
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
          if (!flags.set(scene.event.go, 1)) throw new Error("the game is not in play");
        } catch (err) {
          log.warn(`The cutscene ${name} shows its lines itself: its event cannot be asked for (${err}). A mod's new events and lines are there after the game is restarted.`);
          ownPicture();
        }
      } else ownPicture();

      const draw = () => {
        const shot = scene.shots[at]!, t = time - begun;
        let now = shot.to ? mix(shot.from, shot.to, eased(shot.ease, t / shot.seconds)) : shot.from;
        if (t < shot.blend) now = mix(before, now, eased("smooth", t / shot.blend));
        view.setPosition(now.at);
        view.setTarget(now.look);
        view.setFov(now.fov);
        view.setRoll(now.roll);
        if (!picture) return;
        // Of the lines that are on, the one that began last.
        let saying: Line | null = null, latest = -1, from = 0;
        for (const { seconds, lines } of scene.shots) {
          for (const one of lines) {
            const starts = from + one.at;
            if (starts <= time && time < starts + one.seconds && starts >= latest) { saying = one; latest = starts; }
          }
          from += seconds;
        }
        if (saying !== line) picture.update(<Picture scene={scene} line={line = saying} />);
      };
      draw();

      const end = (how: How) => {
        giveBack();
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
          until = said[0]!.from;
          hold.off(); // (the game holds Link now, and A is its text box's)
        } else if ((waited += dt) > 3) {
          if (mode !== "play") return end("stopped"); // (another event of the game's is in its way)
          log.warn(`The cutscene ${name} shows its lines itself: its event did not start.`);
          flags.set(scene.event!.go, 0);
          ownPicture();
        }
      };
      /**
       * The time while the event runs: it waits at the end of a line until the player goes on, and goes faster to the next
       * one when they went on early. Answers how the event ended, once it has.
       */
      const follow = (dt: number, mode: string): How | null => {
        const heard = flags.get(scene.event!.cue);
        if (heard !== cue) {
          cue = heard;
          away = 0;
          const at = said[(cue - 1) >> 1];
          if (!at) return "finished";
          if (cue % 2 === 1) { time = Math.max(time, at.from); until = at.to; speed = 1; }
          else {
            until = said[cue / 2]?.from ?? whole;
            const gap = until - at.to;
            if (gap > 0) speed = Math.max(1, (until - time) / gap); else time = until;
          }
        }
        time = Math.min(until, time + dt * speed);
        // Back in play without the last cue: the event was cut short. (one the game never told as one is given a minute a line)
        if (mode !== "play") ran = true;
        away = mode === "play" ? away + dt : 0;
        return away > (ran ? 0.5 : 60) ? "skipped" : null;
      };

      const frames = update.on((f) => {
        const mode = state().mode;
        if (mode === "paused") return;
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
        while (time - begun >= scene.shots[at]!.seconds) {
          const shot = scene.shots[at]!;
          if (at === scene.shots.length - 1) {
            if (event === "on") break; // (the event's last cue ends it)
            return end("finished");
          }
          before = shot.to ?? shot.from;
          begun += shot.seconds;
          at++;
        }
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
  };
}
