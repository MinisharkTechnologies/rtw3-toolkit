# RTW3 Shipyard — live reflection into Rule the Waves III

A local web app that accepts **decimal ship specifications** — speed, armour, gun calibres and a multi-calibre AA battery — quantises them to what Rule the Waves III can store, and **writes compiled values into the open Ship design screen**. The backend is ASP.NET Core; the frontend is HTML/CSS/JS with a PWA shell.

If RTW3 is not open, compiled values are still available as indented JSON (designer units and raw `.tdf` field values) for manual entry.

## Run it

Requires the **.NET 8 SDK** to build/run from source, and the **.NET 8 runtime** to run the prebuilt launcher. Live reflection also requires **Windows PowerShell 5.1** and the RTW3 game. There are no npm package dependencies.

The toolkit is designed to live inside the game folder as `Rule The Waves III\rtw3-toolkit`. Game-data lookup automatically detects that parent folder, as well as the older sibling layout where `rtw3-toolkit` sat next to `Rule The Waves III`.

```powershell
cd rtw3-toolkit
dotnet run --project Rtw3.Server/Rtw3.Server.csproj
# optional npm wrappers: npm start / npm test
```

The default listener is `http://127.0.0.1:0`: Windows assigns an available ephemeral port. Open the **exact URL printed in the terminal**; each launch may use a different port. The server binds only to loopback.

For a stable installed-PWA origin, set a loopback URL explicitly:

```powershell
$env:RTW3_URL = "http://127.0.0.1:5713"
dotnet run --project Rtw3.Server/Rtw3.Server.csproj
```

## One-click launcher

Run `RTW3 Shipyard.exe` in the toolkit folder. It starts the Release server, prints the assigned port and URL, and opens that exact URL in a new Brave tab. Press **Q then Enter**, or **Ctrl+C**, to stop the server.

`RTW3 Shipyard.exe --check` verifies server startup without opening Brave. Set `BRAVE_PATH` if Brave is installed somewhere non-standard.

The local `.exe` is generated and ignored by Git. Rebuild it with:

```powershell
dotnet build Rtw3.Server/Rtw3.Server.csproj -c Release
dotnet publish Rtw3.Launcher/Rtw3.Launcher.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
Copy-Item dist\RTW3 Shipyard.exe .
```

It is a small framework-dependent single-file launcher and uses the installed .NET 8 runtime.

If automatic detection is inconvenient, set `RTW3_GAME_DIR` to the folder containing `RTW3.exe`.

Keep the terminal open while designing; closing it stops the server.

## Tests and report

```powershell
dotnet run --project Rtw3.Server.Tests/Rtw3.Server.Tests.csproj
dotnet run --project Rtw3.Server/Rtw3.Server.csproj -- --report B3A0.tdf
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

- The browser is the **client**. Browser sandboxing prevents it from spawning PowerShell or driving the game window.
- The ASP.NET Core process is the **server**. It serves the frontend and API, and is the only part that launches the PowerShell UI-Automation helper.
- The helper is embedded in `Rtw3.Server/Reflection/ReflectScript.cs`; `ProcessStartInfo` launches it with hidden-window flags. There is no standalone `.ps1` file to maintain.
- HTTP uses `127.0.0.1:<port>`. A `file://` page cannot perform live reflection; JSON export alone can still be used manually.
- `Rtw3.Launcher` starts the Release server, forwards its console output, waits for the printed listening URL, and opens it with `brave.exe --new-tab`.

## PWA

`public/manifest.webmanifest`, `public/sw.js`, and PNG icons provide an installable app shell. The service worker caches only static shell files; **`/api/*` requests are never cached**, because live reflection needs the running server.

Port `0` is ideal for the normal terminal workflow. An installed PWA has an origin that includes its port, so use `RTW3_URL` with a fixed loopback port if you want the installed app to reopen at the same address after a restart.

**Verified PWA audit:** Lighthouse 11.7.1 in real Brave, desktop preset, PWA category = **100%**; installable manifest and service worker pass. The mobile-only `content-width` check is not applicable in the desktop preset.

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
Rtw3.Server/                 ASP.NET Core server and ported core logic
Rtw3.Server/Core/            quantiser, resolver, AA compiler, TDF editor
Rtw3.Server/Reflection/      embedded PowerShell helper + ProcessStartInfo wrapper
Rtw3.Server.Tests/           C# self-tests
Rtw3.Launcher/               one-click launcher that starts the server and opens Brave
public/                      HTML/CSS/JS, manifest, service worker and icons
research/                    local-only notes and extracted resources (gitignored)
out/                         local logs, reports and generated designs (gitignored)
dist/                        local launcher publish output (gitignored)
RTW3 Shipyard.exe            local prebuilt launcher (gitignored)
```

## Local-only material

`out/`, `research/`, `dist/`, generated binaries, and game `.tdf`/`.ttp` files are ignored by Git.

## License

This project is licensed under **AGPL-3.0-only**. See [LICENSE](LICENSE) for the full terms.

## Verification status

- **C# self-tests:** 14/14 checks pass from the nested game-folder layout.
- **HTTP smoke tests:** metadata, 1,230 base designs, base loading, compile/save, and PWA assets pass.
- **Port 0:** the actual bound loopback URL is printed; simultaneous instances can use different ephemeral ports.
- **Game-open reflection:** the C# wrapper applied a temporary design with 17/17 readback fields matching, then restored the original values exactly.
- **Launcher:** `RTW3 Shipyard.exe --check` starts the server, prints its URL, and exits cleanly; a normal launch opened the UI as a new active Brave tab and stopped its server on `q`.
- **PWA:** Lighthouse 11.7.1 with real Brave, desktop preset, PWA category = **100%**; installable manifest and service worker pass, with no failed audits.
