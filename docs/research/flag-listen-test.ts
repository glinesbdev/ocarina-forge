// Flag listening test: writes nothing, changes nothing. It only logs.
// Permission needed: state.read.
import { flags, flagChanged, mapLoaded } from "longshot/game";
import log from "longshot/log";

// The first two are documented names. The Shop_ ones are game flags from the Kokiri shop's event tree.
const NAMES = [
  "PlayerStatus.CurrentRupee",
  "PlayerStatus.Life",
  "Shop_IsUpdatableStockNumDisplay",
  "Shop_SelectItemIndex",
  "Shop_SelectItemPrice",
];

const listening = new Set<string>();

function listen(reason: string) {
  for (const name of NAMES) {
    if (listening.has(name)) continue;
    let known = false;
    try {
      known = flags.has(name);
    } catch (e) {
      log.warn(`FLAGTEST ${name}: flags.has failed: ${e}`);
      continue;
    }
    if (!known) {
      log.info(`FLAGTEST ${name}: not known to the game yet (${reason})`);
      continue;
    }
    try {
      flagChanged.on((e) => {
        log.info(`FLAGTEST HEARD ${e.flag}: ${e.previous} -> ${e.value} (frame ${e.frame})`);
      }, { flag: name });
      listening.add(name);
      log.info(`FLAGTEST ${name}: listening, now ${flags.get(name)}`);
    } catch (e) {
      log.warn(`FLAGTEST ${name}: could not listen: ${e}`);
    }
  }
}

log.info("FLAGTEST started");
listen("at start");
mapLoaded.on((e) => {
  log.info(`FLAGTEST map loaded: ${e.map}`);
  listen("at map load");
});
