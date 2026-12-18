# RTW3 Shipyard — live reflection into Rule the Waves III

A zero-dependency local web app that accepts **decimal ship specifications** — speed,
armour, gun calibres and a multi-calibre AA battery — quantises them to what Rule the
Waves III can actually store, and **writes the compiled values straight into the open
Ship design screen**. No stock `.tdf` needs to be chosen, no template file is baked.

If RTW3 is not open, the same compiled values are still available as indented JSON
(both designer units and the raw `.tdf` field values) to plug in by hand.

## Run it

Requires Node 22 (tested on v22.23.1) and Windows PowerShell (UIAutomation). No npm
packages, no build step.

```powershell
cd rtw3-toolkit
npm start            # → http://127.0.0.1:<automatically assigned port>
npm test             # core self-tests
```

Keep the terminal open while designing; closing it stops the local server.
The server listens on port 0, so Windows chooses an available ephemeral port.
Open the exact URL printed in the terminal; each launch may use a different port.
It binds only to `127.0.0.1` (loopback), never to the network.

## Use it

1. **Open RTW3** on the **Ship design** screen with the **Guns** tab visible (the
   groups for Main guns, Secondary guns, Tertiary guns and AA must be on screen).
2. **Read from designer** — the Shipyard reads the live controls and fills the fields.
3. **Edit** speed, armour, calibres, counts, class name and AA battery in decimals.
   The preview table shows every `requested → stored` value as you type.
4. **Compile & reflect** — the compiled integers are written into the designer (spin
   boxes via real input, armour combos via combo messages), then read back and compared
   field by field. You get `18/18 fields read back identically` when all is well.
5. **Download JSON** — the same compiled values, indented, for manual entry or scripting.

What reflection touches: speed, the nine armour slots, main/secondary/tertiary calibre,
secondary/tertiary gun counts, LAA, MAA and the class-name box. Everything else in the
designer (displacement, turrets, hull, graphics, fire control, directors …) is left
exactly as you set it in-game.

## Why a local server and a port? (the short version)

- The page in your browser is the **client**; it may not spawn processes or send input
  to another program — that is the browser sandbox. The Node process is the **server**
  and is the only part allowed to run the PowerShell UI-Automation helper that reads
  and writes the RTW3 window.
- They talk over HTTP on `127.0.0.1:<port>`: a port is just the loopback address of
  that one small local conversation. `127.0.0.1` is reachable only from this machine,
  so being the only user is exactly why loopback is enough.
- The server binds port 0 on loopback; Windows assigns a free ephemeral port. The
  actual URL is printed to the terminal, and each launch may choose a different port.
- Why not plain files? A `file://` HTML page cannot run PowerShell or drive the game
  window at all. The JSON export by itself *could* be a plain client-side page, but
  reflection cannot.

## Quantiser (bounds from the executable's own form, v1.00.78)

| Field | Game storage | Input accepted here | Example |
|---|---|---|---|
| Speed | integer knots, 0–40 | 1 decimal place | `27.5 → 28 kn (+0.5)` |
| Armour | 0.5 in steps, stored as index | 2 decimal places | `1.37 → 1.5 in (+0.13)` |
| Main calibre | integer inches, 2–20 | 1 decimal place | `14.7 → 15 in` |
| Secondary calibre | integer inches, 2–16 | 1 decimal place | `4.7 → 5 in` |
| Tertiary calibre | integer inches, 2–6 | 1 decimal place | `3.5 → 4 in` |
| Secondary/Tertiary count | whole guns, 0–24 | integer | `20` |
| AA | LAA / MAA barrel counts, 0–1000 | integer mm + mounts × barrels | see below |

Armour maxima: belt 20, belt extended 16, upper belt 16, deck 16, deck extended 16,
conning tower 21, turrets 26, turret top 16, secondary 16 in. Out-of-range values are
clamped and reported. Rounding policy: nearest (ties up), always up, always down.

## AA battery compiler

RTW3 stores no AA calibre — only two counters, `LAA` (light) and `MAA` (medium),
counting gun barrels. The compiler restores granularity inside that model:

- Each row is a bore diameter in **integer millimetres, 12–40**.
- **Light 12–26 mm → LAA · Medium 27–40 mm → MAA** (our midpoint contract; the game
  itself does not define a cutoff). Over 40 mm is rejected — use Secondary/Tertiary.
- One row per calibre; duplicates are refused. Within a row there are as many **mount
  types** as needed (`mounts × barrels/mount`), e.g. Yamato's 25 mm: `52×3 + 6×1`.
- Barrels are summed per band: `52×3 + 6×1 + 2×2 = 170 LAA`.
- 127 mm guns are out of scope: model them as 5-inch dual-purpose guns in Secondary.
- If no rows are declared and **Keep the designer's current AA** is ticked, the LAA/MAA
  already present in the open designer are preserved unchanged. Untick to zero them.

## Known limits

- **AA is tech-gated in-game.** Stock designs carry no AA before 1919; a 1890 designer
  does not have the AA group at all. The helper reports `AA controls not available`
  and only writes AA if the controls exist (verified in a 1935 game).
- **Reflection needs the Guns tab active** and the RTW3 window on the same desktop.
  The helper uses real mouse/SendKeys for spin edits and class name (so it briefly
  takes foreground), and Win32 combo messages for armour. Do not touch the game while
  it is reflecting (~9 s).
- **Derived values are the game's job.** Reflection changes only inputs; the game
  recalculates weight/cost/Hp as you edit. You may end up overweight — raise
  Displacement in the designer or start from a suitable hull.
- Secondary/tertiary counts changed by reflection keep the existing mount positions.
- No editing of main turret counts/layout, superstructure, hull shape or graphics.
- The older `.tdf` template APIs still exist (`/api/compile`, `/api/save`) and
  `out\Test Ship.tdf` is a sample; the UI no longer uses them.

## Files

```
src/schema.ts      bounds from the executable's DFM
src/quantise.ts    lattice rounding with reported loss
src/aa.ts          AA battery compiler
src/resolve.ts     shared resolver + JSON export builder
src/tdf.ts         .tdf/.ttp parser + line-preserving writer
src/compile.ts     legacy .tdf template compiler
src/reflect.ps1    Windows UIAutomation helper (read / apply / readback)
src/reflect.ts     Node wrapper + readback verification
src/server.ts      node:http server, live APIs + port-0 startup
src/selftest.ts    12 core assertions (npm test)
src/report.ts      CLI ship-card reader
public/            index.html, app.js, style.css
research/dfm/      local-only extracted definitions (gitignored)
research/FINDINGS.md  local-only notes (gitignored)
out/               local logs and samples (gitignored)
```

## Local-only material

`out/`, `research/dfm/`, `research/FINDINGS.md`, and game `.tdf`/`.ttp` files are ignored by Git. Review game-related documentation and redistribution rights before making this repository public.

## Verification status

- `npm test`: 12/12 core checks pass.
- 1935 Germany game, Ship design screen, live API: `/api/reflect` wrote speed 28,
  nine armour values, calibres 15/5/4, counts 16/8, LAA 166, MAA 20 and class name;
  **18/18 readback fields matched** after fixing stale UIA readback.
- Headless-Edge UI run: Read filled fields from the designer (speed 28, belt 13.5,
  main 15, counts 16/8, LAA 166/MAA 20 kept); editing to 33.7 kn, 12.34 in, 15.5/4.2 in,
  20/10 guns, 25 mm 20×2 + 40 mm 5×4 reflected to 34 kn, 12.5 in, 16/4 in, 20/10,
  LAA 40 / MAA 20 — `Reflected into the designer — 18/18 fields read back identically`.
- Port 0: the server prints the actual bound loopback URL; simultaneous instances
  can use different ephemeral ports.
