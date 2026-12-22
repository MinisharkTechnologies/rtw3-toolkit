# RTW3 Shipyard — live reflection into Rule the Waves III

A single desktop executable that accepts **decimal ship specifications** — speed, armour, gun calibres and a multi-calibre AA battery — quantises them to what Rule the Waves III can store, and **writes compiled values into the open Ship design screen**. The backend is ASP.NET Core fused in-process behind a Photino.NET window; the frontend is HTML/CSS/JS.

If RTW3 is not open, compiled values are still available as indented JSON (designer units and raw `.tdf` field values) for manual entry.

The app version lives in `Directory.Build.props` (`<Version>0.3.0</Version>`). It is shown by the **About** button and compared by **Check for Updates**.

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

The listener binds loopback only (`http://127.0.0.1:0`, ephemeral port chosen by Windows). `RTW3_URL` may change the loopback address or port (e.g. `http://127.0.0.1:5713`); non-loopback values are refused at startup. Close the window to stop everything.

`RTW3 Shipyard.exe --report [files...]` prints the quantiser report to the attached console instead of opening the window.

If the WebView2 runtime is missing, the exe downloads and silently runs the Evergreen bootstrapper once before opening the window.

## Tests and report

```powershell
dotnet run --project Rtw3.Server.Tests/Rtw3.Server.Tests.csproj
dotnet run --project Rtw3.Shipyard/Rtw3.Shipyard.csproj -- --report B3A0.tdf
```

The self-tests cover quantisation, AA compilation, validation, TDF round trips, SemVer precedence, the update checker (check/download/checksum), JSON unknown-member rejection, Host/Origin/Sec-Fetch-Site/content-type guards, embedded static assets, the 1024-character class-name limit and the absence of a `wwwroot` folder. The TDF integration checks use the local game fixture when it is available.

## Use it

1. **Open RTW3** on the **Ship design** screen with the **Guns** tab visible (Main, Secondary, Tertiary and AA groups on screen).
2. **Read from designer** — the Shipyard reads the live controls and fills the fields.
3. **Edit** speed, armour, calibres, counts, class name and AA battery in decimals. The preview shows every `requested → stored` value.
4. **Compile & reflect** — compiled integers are written into the designer, then read back and compared field by field.
5. **Download JSON** — the same compiled values, indented, for manual entry or scripting.
6. **About** / **Check for Updates…** — the version and updater in the top bar (see below).

Reflection touches speed, nine armour slots, main/secondary/tertiary calibre, secondary/tertiary counts, LAA, MAA and the class-name box. Other designer fields are left unchanged.

## Check for Updates

The top bar carries an **About** button and a **Check for Updates…** button. The flow is borrowed from DeepSeek Harness's desktop updater (MIT; see `THIRD-PARTY-NOTICES.md`): check → compare versions → confirm → download → install.

- **Check** (`GET /api/update/check`) asks the public GitHub Releases API for the latest release of `MinisharkTechnologies/rtw3-toolkit` (`https://api.github.com/repos/MinisharkTechnologies/rtw3-toolkit/releases/latest`), validates `tag_name` as a version and compares it with the running build using SemVer precedence (prereleases sort below their release). The feed URL is a constant; no caller-supplied URL is ever fetched.
- **Up to date** → "You're up to date!" with `Current version: X`.
- **Update available** → "New version available: X", the release notes and a **Download update** button.
- **Download** (`POST /api/update/download`) picks the release's `RTW3Shipyard-Setup-*.exe` asset, streams it while emitting NDJSON progress lines (`downloading` with `received`/`total`, then `verifying`), verifies the SHA-256 against GitHub's asset `digest`, and saves the installer in `%LOCALAPPDATA%\RTW3 Shipyard\Updates`. A checksum mismatch discards the file.
- **Install** (`POST /api/update/install`) only launches an installer already present in that folder and only accepts a version string, never a path. The Inno Setup installer asks to close the running Shipyard before replacing its files.
- **Failures** show "Update Check Failed" / "Update Failed", a **View technical details** section and a **Retry update** button.

The update check and download are the only outbound requests the Shipyard's own code makes. GitHub's unauthenticated API allows 60 requests per hour per IP.

## Security notes

RTW3 Shipyard is a local, single-user helper with no accounts, cookies, sessions or secrets. Even so, the server and UI are hardened against the usual web classes:

- **Loopback only + Host allow-list.** Kestrel binds `http://127.0.0.1:0` by default. `RTW3_URL` is validated before Kestrel binds: it may only name a loopback address (`127.0.0.0/8`, `::1`, `localhost`); wildcard (`0.0.0.0`, `::`, `*`, `+`), LAN and malformed values are refused at startup with an `InvalidOperationException` (the same stance DeepSeek Harness takes for wildcard webserver hosts). Middleware rejects any request whose `Host` is not `127.0.0.1`, `localhost`, `[::1]` or the configured loopback address (403), which also defeats DNS-rebinding.
- **CSRF / cross-site requests.** Every request carrying an `Origin` must be same-origin (403 otherwise; the opaque `null` origin is refused). Every POST requires `Content-Type: application/json` (415 otherwise), and any request carrying `Sec-Fetch-Site: cross-site` or `same-site` is rejected (403). No CORS headers are emitted, so cross-origin browsers cannot read responses either. There are no cookies or ambient credentials to ride on. The Host/Origin/Sec-Fetch-Site fence follows the same confused-deputy model as DeepSeek Harness's `isTrustedApiRequest` fence (`dsh-client-connection`).
- **JSON contracts.** Request bodies are deserialised with `JsonUnmappedMemberHandling.Disallow`: unknown fields (`bogus`, `baseText`, …) bounce with 400 instead of being ignored. `CompileInput.BaseText` is `[JsonIgnore]`d and is only ever filled server-side from `Data\IDes`; the HTTP wire type is `CompileRequest`. Request bodies are capped at 1 MiB (Kestrel and `ReadBody`).
- **XSS.** The frontend builds DOM with `createElement`/`textContent` only — no `innerHTML` ever receives data. Responses carry `Content-Security-Policy: default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self'; connect-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'`, plus `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer` and `Cross-Origin-Resource-Policy: same-origin`.
- **Static files / path traversal.** `/`, `/app.js`, `/style.css` and the two icons are served from resources embedded in `Rtw3.Server.dll` (`StaticAssets`). The route → resource mapping is a constant allow-list; no request value reaches `Path.Combine`, `File.*` or `Results.File`. Unknown paths (including `/icons/..%2Findex.html`) are plain 404s. There is no `wwwroot` folder and no `UseStaticFiles` middleware.
- **File features.** `/api/base` and `/api/compile`/`/api/save` only look up `baseFile` by equality against the real `Data\IDes\*.tdf` list. Output names go through `DesignCompiler.SanitizeFileBase` (`[A-Za-z0-9 _.-]`, leading/trailing dots and spaces stripped, 48-character cap) and are written inside `out/`.
- **Broken auth / IDOR.** There is no login to break: no accounts, sessions, roles, cookies or API keys. References are never trusted: `baseFile` is matched against the server's own list, and the installer endpoint accepts a validated version and launches only a file the server downloaded into its own update folder.
- **SSRF.** No endpoint fetches a caller-supplied URL. The update checker contacts only the constant GitHub API feed, and only downloads an asset from that release whose URL is `https://github.com/MinisharkTechnologies/rtw3-toolkit/releases/download/…`.
- **Devtools disabled.** The Photino window sets `SetDevToolsEnabled(false)` (WebView2 `AreDevToolsEnabled = false`), `SetContextMenuEnabled(false)`, and turns off browser permissions, file-system access, JS clipboard access and notifications.
- **Input lengths.** The class-name input has `maxlength="1024"` and the backend enforces the same `Schema.MaxClassNameLength` (1024). Control characters are rejected so a name cannot inject lines into a `.tdf`.
- **Transport.** Loopback HTTP only — there is no network hop to encrypt. Every response is `Cache-Control: no-store`.
- **Secrets in JSON.** There are none: no API keys, tokens, passwords or cookies are read, stored or serialised. `/api/meta` exposes the version and schema constants; update responses contain only public GitHub release metadata and local download paths.

## Architecture

- The Shipyard window (Photino.NET, the OS WebView2 control) **is** the client and the only window. It talks to the in-process ASP.NET Core server over loopback TCP — same exe, same process.
- The ASP.NET Core server serves the frontend from embedded resources and the API, and is the only part that launches the PowerShell UI-Automation helper or contacts the update feed.
- The helper is embedded in `Rtw3.Server/Reflection/ReflectScript.cs`; `ProcessStartInfo` launches it with hidden-window flags. There is no standalone `.ps1` file to maintain.
- HTTP uses `127.0.0.1:<port>`. Live reflection needs the running server; closing the window stops it with the app.
- `Rtw3.Server/Updates/UpdateService.cs` performs the GitHub release check, installer download/checksum and installer launch; `Core/SemanticVersion.cs` holds version precedence; `Core/AppInfo.cs` resolves the version.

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
- **Check for Updates needs internet access** to `api.github.com` (60 unauthenticated requests/hour per IP).
- **`RTW3_URL` is loopback-only.** Non-loopback bindings are refused at startup because the API has no authentication; remote access would need the token/cookie layer DeepSeek Harness uses, which this single-window desktop app does not need.
- The older `.tdf` APIs (`/api/compile` and `/api/save`) remain available; the current UI uses live resolution and reflection.

## API endpoints

- `GET /`, `/index.html`, `/app.js`, `/style.css`, `/icons/icon-192.png`, `/icons/icon-512.png` — frontend from embedded resources; `GET /favicon.ico` → 204.
- `GET /api/meta` — schema constants, `version`.
- `GET /api/bases`, `GET /api/base?file=…` — the game's stock/base designs.
- `GET /api/live/read` — read the open RTW3 Ship design screen.
- `POST /api/resolve` — quantise + preview JSON export.
- `POST /api/reflect` — compile, write into the designer, read back and verify.
- `POST /api/compile`, `POST /api/save` — older `.tdf` template path.
- `GET /api/update/check`, `POST /api/update/download` (NDJSON progress), `POST /api/update/install`.

## Files

```
Directory.Build.props        app version/product metadata (Version 0.3.0)
THIRD-PARTY-NOTICES.md       DeepSeek Harness MIT attribution for the update flow
Rtw3.Shipyard/              Photino.NET host: fused window + server entry point
Rtw3.Server/                ASP.NET Core server and core logic (library)
Rtw3.Server/StaticAssets.cs embedded frontend route allow-list
Rtw3.Server/Core/           quantiser, resolver, AA compiler, TDF editor, AppInfo, SemanticVersion
Rtw3.Server/Updates/        GitHub release check, installer download/checksum, installer launch
Rtw3.Server/Reflection/     embedded PowerShell helper + ProcessStartInfo wrapper
Rtw3.Server.Tests/          C# self-tests
public/                     HTML/CSS/JS frontend source (embedded into the server at build time); icons kept
research/                   local-only notes and extracted resources (gitignored)
out/                        local logs, reports and generated designs (gitignored)
dist/                       local publish output (gitignored)
```

## Local-only material

`out/`, `research/`, `dist/`, generated binaries, and game `.tdf`/`.ttp` files are ignored by Git.

## License

This project is licensed under **AGPL-3.0-only**. See [LICENSE](LICENSE) for the full terms. The update check flow is adapted from DeepSeek Harness (MIT); see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Verification status

- **C# self-tests:** 32/32 checks pass from the nested game-folder layout (`dotnet run --project Rtw3.Server.Tests/Rtw3.Server.Tests.csproj`), including the update checker, checksum verification, JSON unknown-member rejection, Host/Origin/Sec-Fetch-Site/content-type guards, loopback-only `RTW3_URL`, embedded static assets, 1024-character class-name limit and no-`wwwroot` checks.
- **Fused smoke:** single-file bundle starts server + Photino window in one process; `/api/meta` answers and `/` serves the frontend over loopback; closing the window stops the server.
- **Report mode:** `--report` prints to the attached console and exits cleanly.
- **Live update check:** `/api/update/check` against the real GitHub release `v0.2.0` returned `updateAvailable: false` for the 0.3.0 build; a simulated 0.1.0 client got `updateAvailable: true`, downloaded `RTW3Shipyard-Setup-0.2.0.exe` (2,354,836 bytes) and its SHA-256 matched the release digest `5cc0f7b13aab6c0d5bc599e8e2b47d84c1c9212d6c9b37bf0895ab6182e90365`.
- **Game-open reflection:** endpoints unchanged from the previous architecture; re-verify with the game open before relying on readback numbers.
