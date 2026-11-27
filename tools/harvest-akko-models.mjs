// Harvests the ry5088 model table from Akko Cloud Driver v4 into src/Periphery.Core/akko_models.json.
// Usage: node tools/harvest-akko-models.mjs [path to Akko Cloud's resources/app/dist/js/index.*.js]
// The table maps the device id a keyboard answers to command 0x8F with its model (docs/protocols.md).
import { readdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { homedir } from "node:os";

const defaultDir = join(homedir(), "AppData/Local/Programs/Akko Cloud Driver v4/resources/app/dist/js");
const bundle = process.argv[2]
  ?? join(defaultDir, readdirSync(defaultDir).find(f => /^index\.[0-9a-f]+\.js$/.test(f)) ?? "index.js");
const source = readFileSync(bundle, "utf8");

// Entries look like {id:3800,vid:12625,pid:20528,keyLayout:...,name:"ry5088_...",displayName:"5075 V5 HE TMR",...};
// keyLayout and displayName are optional and move around, so read each entry's own fields up to the next entry.
const starts = [...source.matchAll(/\{(?:isBoot:!0,)?id:(-?\d+),vid:(\d+),pid:(\d+),/g)];
const models = {};
starts.forEach((start, i) => {
  const body = source.slice(start.index, starts[i + 1]?.index ?? start.index + 4000);
  const name = body.match(/[{,]name:"([^"]+)"/)?.[1];
  if (!name?.startsWith("ry5088_")) return;
  const [, id, vid, pid] = start;
  const displayName = body.match(/[{,]displayName:"([^"]*)"/)?.[1] ?? null;
  if (models[id] && models[id].name !== name) throw new Error(`id ${id} maps to both ${models[id].name} and ${name}`);
  models[id] = { name, displayName, vid: Number(vid), pid: Number(pid) };
});
const mentioned = new Set([...source.matchAll(/name:"(ry5088_[^"]+)"/g)].map(m => m[1]));
const missed = [...mentioned].filter(n => !Object.values(models).some(m => m.name === n));
if (missed.length) console.warn(`not harvested (no {id,vid,pid} entry): ${missed.join(", ")}`);

const sorted = Object.fromEntries(Object.entries(models).sort(([a], [b]) => Number(a) - Number(b)));
const out = new URL("../src/Periphery.Core/akko_models.json", import.meta.url);
writeFileSync(out, JSON.stringify(sorted, null, 1) + "\n");
console.log(`${Object.keys(sorted).length} ry5088 models from ${bundle}`);
