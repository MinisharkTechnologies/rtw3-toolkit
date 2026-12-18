import { readFileSync, readdirSync } from "node:fs";
import { join } from "node:path";
import { ShipDesign, quantise } from "./tdf.ts";

const dir = "C:\\Users\\Minishark\\Desktop\\Gensokyo\\Rule The Waves III\\Data\\IDes";
const wanted = process.argv.slice(2);
const files = wanted.length
  ? wanted
  : readdirSync(dir).filter((f) => /\.tdf$/i.test(f)).slice(0, 3);

for (const f of files) {
  const d = new ShipDesign(f, readFileSync(join(dir, f), "latin1"));
  const a = d.armour();
  const g = d.guns();
  const aa = d.aa();
  const w = d.weights();
  const line = "-".repeat(58);
  process.stdout.write(
    `\n${f}   ${d.type}  ${d.tons} t  ${d.year}  ${d.speed} kn (hp ${d.hp})\n` +
    line + "\n" +
    a.map((s) => `  ${s.label.padEnd(18)} ${s.inches.toString().padStart(5)} in`).join("\n") + "\n" +
    `  ${"-".repeat(30)}\n` +
    `  main ${g.main}" x ${g.mainBarrels}   secondary ${g.secondary}" x ${g.secBarrels}   tertiary ${g.tertiary}" x ${g.terBarrels}\n` +
    `  AA: light ${aa.light}, medium ${aa.medium}\n` +
    `  turrets: ${d.turrets().map((t) => `${t.pos}${t.guns}`).join(" ")} |||\n` +
    `  weights: hull ${w.hull}  armour ${w.armour}  engines ${w.engines}  total ${w.total}\n` +
    `  cost ${d.cost}  upkeep ${d.upkeep}\n`
  );
}
