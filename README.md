# RTW3 Shipyard — live reflection into Rule the Waves III

A single desktop executable that accepts **decimal ship specifications** — speed, armour, gun calibres and a multi-calibre AA battery — quantises them to what Rule the Waves III can store, and **writes compiled values into the open Ship design screen**. The backend is ASP.NET Core fused in-process behind a Photino.NET window; the frontend is HTML/CSS/JS.

If RTW3 is not open, compiled values are still available as indented JSON (designer units and raw `.tdf` field values) for manual entry.

## Run it

Requires the **.NET 8 runtime** to run the prebuilt bundle, the **.NET 8 SDK** to build from source, **Windows PowerShell 5.1** and the RTW3 game for live reflection. There are no npm dependencies.

The toolkit lives inside the game folder as `Rule The Waves III\rtw3-toolkit`. Game-data lookup automatically detects that parent folder, as well as the older sibling layout.

### One executable, one window

Publish (or use a prebuilt) `dist\RTW3 Shipyard.exe` and double-click it: the server and the UI start fused in one process, one window, no console, no browser tab.

```powershell
cd rtw3-toolkit
dotnet publish Rtw3.Shipyard/Rtw3.Shipyard.csproj -c Release --self-contained false -p:PublishSingleFile=true -o dist
dist\RTW3 Shipyard.exe
```

The listener binds loopback only (`http://127.0.0.1:0`, ephemeral port chosen by Windows; override with `RTW3_URL`). Close the window to stop everything.

`RTW3 Shipyard.exe --report [files...]` prints the quantiser report to the attached console instead of opening the window.

If the WebView2 runtime is missing, the exe downloads and silently runs the Evergreen bootstrapper once before opening the window.

## Tests and report

```powershell
dotnet run --project Rtw3.Server.Tests/Rtw3.Server.Tests.csproj
dotnet run --project Rtw3.Shipyard/Rtw3.Shipyard.csproj -- --report B3A0.tdf
```

The self-tests cover quantisation, AA compilation, validation, and TDF round trips. The TDF integration checks use the local game fixture when it is available.

## Use it

1. **Open RTW3** on the **Ship design** screen with the **Guns** tab visible (Main, Secondary, Tertiary and AA groups on screen).
2. **Read from designer** — the Shipyard reads the live controls and fills the fields.
3. **Edit** speed, armour, calibres, counts, class name and AA battery in decimals. The preview shows every `requested → stored` value.
4. **Compile & reflect** — compiled integers are written into the designer, then read back and compared field by field.
5. **Download JSON** — the same compiled values, indented, for manual entry or scripting.

Reflection touches speed, nine armour slots, main/secondary/tertiary calibre, secondary/tertiary counts, LAA, MAA and the class-name box. Other designer fields are left unchanged.

## Architecture

- The Shipyard window (Photino.NET, the OS WebView2 control) **is** the client and the only window. It talks to the in-process ASP.NET Core server over loopback TCP — same exe, same process.
- The ASP.NET Core server serves the frontend and API, and is the only part that launches the PowerShell UI-Automation helper.
- The helper is embedded in `Rtw3.Server/Reflection/ReflectScript.cs`; `ProcessStartInfo` launches it with hidden-window flags. There is no standalone `.ps1` file to maintain.
- HTTP uses `127.0.0.1:<port>`. Live reflection needs the running server; closing the window stops it with the app.

## PWA (retired)

The installable shell is gone — no manifest, no service worker, no browser tab. The icons under `public/icons/` stay: they are the app icon (`shipyard.ico`, built from `icon-192.png`) for both the executable and the window title bar.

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

Armour maxima: belt 20, belt extended 16, upper belt 16, deck 16, deck extended 16, conning tower 21, turrets 26, turret top 16, secondary 16 in. Out-of-range values are clamped and reported.

Rounding policy: **Nearest** uses half-up for speed and armour, but exact `.5` ties for **Main, Secondary and Tertiary calibres round down** (e.g. Orion's 13.5 in main gun → 13 in; 4.5 in secondary → 4 in; 3.5 in tertiary → 3 in). **Always up** and **Always down** still behave as named.

## AA battery compiler

RTW3 stores no AA calibre — only two counters, `LAA` (light) and `MAA` (medium), counting gun barrels.

- Each row is a bore diameter in **integer millimetres, 12–40**.
- **Light 12–26 mm → LAA · Medium 27–40 mm → MAA**. Over 40 mm is rejected; use Secondary/Tertiary.
- One row per calibre; duplicates are refused. A row may contain several mount types (`mounts × barrels/mount`).
- Barrels are summed per band. For example, `52×3 + 6×1 + 2×2 = 170 LAA`.
- 127 mm guns are out of scope; model them as 5-inch dual-purpose guns in Secondary.
- If no rows are declared and **Keep the designer's current AA** is ticked, existing LAA/MAA values are preserved. Untick to zero them.

## Known limits

- **AA is tech-gated in-game.** Older designers may not have the AA group; the helper writes AA only when those controls exist.
- **Reflection needs the Guns tab active** and the RTW3 window on the same desktop. The helper uses mouse/SendKeys and Win32 combo messages, so do not touch the game while it is reflecting.
- **Derived values are the game's job.** Reflection changes inputs; the game recalculates weight/cost/Hp.
- Secondary/tertiary count changes keep existing mount positions. Main turret layout, superstructure, hull and graphics are not edited.
- The older `.tdf` APIs (`/api/compile` and `/api/save`) remain available; the current UI uses live resolution and reflection.

## Files

```
Rtw3.Shipyard/              Photino.NET host: fused window + server entry point
Rtw3.Server/                ASP.NET Core server and core logic (library)
Rtw3.Server/Core/           quantiser, resolver, AA compiler, TDF editor
Rtw3.Server/Reflection/     embedded PowerShell helper + ProcessStartInfo wrapper
Rtw3.Server.Tests/          C# self-tests
public/                     HTML/CSS/JS frontend served by the server; icons kept
research/                   local-only notes and extracted resources (gitignored)
out/                        local logs, reports and generated designs (gitignored)
dist/                       local publish output (gitignored)
```

## Local-only material

`out/`, `research/`, `dist/`, generated binaries, and game `.tdf`/`.ttp` files are ignored by Git.

## License

This project is licensed under **AGPL-3.0-only**. See [LICENSE](LICENSE) for the full terms.

## Verification status

- **C# self-tests:** 14/14 checks pass from the nested game-folder layout.
- **Fused smoke:** single-file bundle starts server + Photino window in one process; `/api/meta` answers and `/` serves the frontend over loopback; closing the window stops the server.
- **Report mode:** `--report` prints to the attached console and exits cleanly.
- **Game-open reflection:** endpoints unchanged from the previous architecture; re-verify with the game open before relying on readback numbers.
