# <img src="src/ScreenTime.App/Assets/app-icon.svg" alt="Screen Time app icon: a clock on a dark tile" width="40" height="40" align="absmiddle"> Screen Time (native)

[![CI](https://github.com/naimulnashid/screen-time-native/actions/workflows/ci.yml/badge.svg)](https://github.com/naimulnashid/screen-time-native/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/naimulnashid/screen-time-native)](https://github.com/naimulnashid/screen-time-native/releases/latest)
[![MIT license](https://img.shields.io/github/license/naimulnashid/screen-time-native)](LICENSE)
[![Website](https://img.shields.io/badge/website-live-8B5CF6)](https://screen-time-native-site.vercel.app/)

A native Windows app that keeps a **permanent history of which app you were
using on this PC, and for how long**. Windows keeps no lasting record of it,
and a Windows reset would erase one if it did. This app records the
foreground window every two seconds into a database on another drive, so the
history survives. **It never records window titles**: which app, and for how
long, nothing more.

Built with WinUI 3 on .NET 10. Local only: no server, no account, and no
network calls unless you connect Android phones. For those, this repository
also holds **Screen Time Reporter**, a small Android app that sends a phone's
own screen time here through an encrypted cloud inbox.

> **Status:** in active development, built for my own setup. Updates can change the database format, so back up the data folder before updating. It needs a data folder off the Windows drive (by default `D:\PersistentData\screen-time-native`).

## Tour and screenshots

[![Watch the tour: the overview with today's screen time, the daily average and the daily trend, under a play button](docs/tour.webp)](https://screen-time-native-site.vercel.app/#tour)

**[Watch the tour](https://screen-time-native-site.vercel.app/#tour)** (1:50, narrated, with captions).

Every page, top to bottom, on an invented history (`screentime demo-data`) -
an invented laptop and phone, nobody's real usage, as in the tour. App logos are not shipped: the demo borrows the ones
you have added (or those in a `--logos` folder), for its own apps only, and a fresh install shows each
app's colour swatch until you add some. Each image follows your GitHub theme.

<details open>
<summary><b>Overview</b> - today, trend, activity, shape of the day, by day of week and by month, apps by day as time or opens, where the time went</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/overview-light.webp">
  <img src="docs/screenshots/overview.webp" alt="The overview, top to bottom: today, the daily average and the all-history total; the daily trend; a six-month activity heat map; active time by hour of day; the average day by day of week and by month, side by side; apps by day as a stacked area with logos in its legend, a Time and Opens switch and a 30-day range menu; and where the time went as a donut of active, locked, unattributed and asleep time beside a legend">
</picture>

</details>

<details>
<summary><b>Activity</b> - the full history as a heat map, in 26-week blocks</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/activity-light.webp">
  <img src="docs/screenshots/activity.webp" alt="The Activity page: every recorded day as a heat map in 26-week blocks on one colour scale, with outlined days that were never recorded">
</picture>

</details>

<details>
<summary><b>By App</b> - top apps and most opened side by side, and every app as a table or a grid, with a search</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/by-app-light.webp">
  <img src="docs/screenshots/by-app.webp" alt="The By App page: the eight apps with the most time and the eight opened most as bar charts side by side, above a search box and a table of every app with its logo, time, opens and active days, and the Table and Grid switch">
</picture>

</details>

<details>
<summary><b>App detail</b> - daily trend, activity, shape of the day; time or opens; by day of week and by month; sessions; merged paths</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/app-detail-light.webp">
  <img src="docs/screenshots/app-detail.webp" alt="VS Code's page: total time, opens, typical and longest session; time per day with a Time and Opens switch and a 30-day range menu; its six-month activity heat map; time by hour of day with the same switch; its average day by day of week and by month; and the recorded path the app resolved from">
</picture>

</details>

<details>
<summary><b>Sync Status</b> - the sampler, recent errors, the run history, and its task</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/sync-status-light.webp">
  <img src="docs/screenshots/sync-status.webp" alt="The Sync Status page: the sampler running, the last save and what is stored; the week's one failed run and its error; the run history; and the sign-in task">
</picture>

</details>

<details>
<summary><b>A phone's Overview</b> - screen time and unlocks, trend, activity, shape of the day, apps by day, apps against screen-on</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/phone-overview-light.webp">
  <img src="docs/screenshots/phone-overview.webp" alt="A phone's overview in Android green, with the device sidebar listing the laptop and the phone: today, the daily average and the all-history total of screen-on time; unlocks today, per day and in all; the daily trend; the activity heat map; screen-on by hour of day; by day of week and by month; apps by day; and a donut of time in an app against unaccounted screen-on time">
</picture>

</details>

<details>
<summary><b>A phone's Sync Status</b> - how far back the phone remembers, the last upload, every upload</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/phone-sync-status-light.webp">
  <img src="docs/screenshots/phone-sync-status.webp" alt="A phone's Sync Status: how many hours back the phone's events reach, when its last upload was sent and landed, and what is stored; the week's one failed upload and its error; and the run history of uploads through the cloud inbox">
</picture>

</details>

<details>
<summary><b>Screen Time Reporter</b> - the app on the phone: first launch, syncing on its own, and its settings</summary>

Everything shown is invented too.

<p>
  <picture><source media="(prefers-color-scheme: light)" srcset="docs/screenshots/android-reporter-setup-light.webp"><img src="docs/screenshots/android-reporter-setup.webp" width="32%" alt="Screen Time Reporter on first launch: not set up yet, usage access required, a Grant usage access button, and the fields for the PC's address and token"></picture>
  <picture><source media="(prefers-color-scheme: light)" srcset="docs/screenshots/android-reporter-status-light.webp"><img src="docs/screenshots/android-reporter-status.webp" width="32%" alt="Screen Time Reporter working: synced 12 minutes ago through the cloud inbox, every 6 hours on Wi-Fi only, on a phone that keeps ten days, with a Sync now button"></picture>
  <picture><source media="(prefers-color-scheme: light)" srcset="docs/screenshots/android-reporter-inbox-light.webp"><img src="docs/screenshots/android-reporter-inbox.webp" width="32%" alt="Screen Time Reporter's lower half: the cloud inbox on with the PC's key, the background sync interval from 1 hour to daily, the mobile data switch, and Full resync"></picture>
</p>

</details>

## Features

- **Overview**: today (or the latest day), the daily average over days with
  data, and the total over all history; the daily trend, with a point on each
  day well above trend; a six-month activity heat map (Expand for the full
  history); the shape of the day by hour; the average day by day of week and by month (averages over
  recorded days, never totals); the top apps by day, by time or by opens,
  each linked to its page; and **where the time went** - active, locked, unattributed,
  asleep.
- **By App**: the top apps by time and by opens, and every app with its time,
  opens and days, as a table or a grid of cards, with a search over every
  app. Hide an app from this page,
  or merge one app into another. Apps with a minute or more open a detail
  page: time or opens per day and per hour, on one switch, its own activity heat map, its average day by day of week
  and by month, the typical and the longest
  session, every recorded path merged into the app, and the apps you merged
  into it.
- **Sync Status**: whether the sampler is recording right now, the last
  week's errors, the run history, and the scheduled task as Windows reports it.
- **Android phones**, optional: phones running **Screen Time Reporter**
  ([`android/`](android), Android 8.1 or newer, no root, no dependencies)
  upload through an end-to-end encrypted cloud inbox, which this app empties
  every 15 minutes. **Add a phone…** in the settings menu sets one up. A sidebar then lists this PC and each phone, with a warning mark on one that has stopped recording (red) or is late reporting (amber, then red once the phone starts deleting time it has not sent), and a phone
  gets the same pages: screen-on time and unlocks, its apps, how much of
  screen-on any app accounts for, and a Sync Status that says how far back
  the phone's own history reaches. A phone's headline is screen-on time, not
  the sum of its apps, which cover only about three quarters of it.

Every page covers all history. The day-by-day charts and By day of week
each carry their own range menu (7d / 30d / 90d / All), opening on 30 days.

An **open** is a visit, not a focus event: alt-tabbing away and straight back
is one open, and leaving for another app and returning is two.

## Installation and getting started

Windows 10 (version 2004 or later) or Windows 11, x64.

**From a release** (nothing else to install): download
`ScreenTime-<version>-win-x64.zip` from
[Releases](https://github.com/naimulnashid/screen-time-native/releases), extract
it, and in that folder run:

```powershell
powershell -ExecutionPolicy Bypass -File .\Install.ps1
```

**From source**: needs the [.NET 10 SDK](https://dotnet.microsoft.com/download).
In a clone:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\Install.ps1
```

Either way it installs a self-contained build to `%LOCALAPPDATA%\Programs\Screen Time`,
adds **Screen Time** to the Start menu and to **Settings → Apps → Installed
apps**, sets the data folder (`-DataDir`, default
`D:\PersistentData\screen-time-native`; with no `D:` drive the app asks on
first run), registers the sign-in task and starts recording. **No
administrator approval is needed at any step.**

**Keep the data folder off the Windows drive**, ideally in a folder a cloud
client backs up: that is what makes the history survive a reset.

**Uninstall** from Installed apps, or `Install.ps1 -Uninstall`. Your history
is never deleted.

**After a Windows reset**, reinstall with `-DataDir` pointing at the same
folder. Everything recorded before the reset is still there.

### Add an Android phone (optional)

Android keeps about ten days of per-app detail (some phones under six), and only
an app on the phone can read it. **Screen Time Reporter** does, and sends it to
this PC through a **cloud inbox**, so the phone can report from any network and
while the PC is off.

**The inbox cannot read what it holds.** The phone seals each upload to a key
only this PC has (P-256 ECDH, AES-256-GCM) and mixes a token into the key
derivation, so the inbox cannot forge one either. It sees an upload's size, its
time and the phone's random id.

**1. Create the inbox, once.** It is one Edge Function and two tables on
[Supabase](https://supabase.com/)'s free tier. Create a project, run
`supabase/migrations/*.sql` in order in its SQL editor, then deploy the function
with JWT verification off (it checks its own tokens):

```bash
supabase functions deploy inbox --no-verify-jwt
```

**2. Connect this PC, once.** In the app, open the settings menu, **Add a
phone…**, and enter the inbox's address
(`https://<project>.supabase.co/functions/v1/inbox/screen-time`). The app creates
this PC's key and tokens in a folder of their own, then gives you a line of SQL to
run in the same editor; it holds SHA-256 digests only. **Back that folder up**:
without the key, anything still in the inbox cannot be opened.

**3. Set up each phone.** Install the `screen-time-reporter-<version>.apk`
attached to the newest [release](https://github.com/naimulnashid/screen-time-native/releases)
that carries one. In it, press **Grant usage access** (Android never prompts
for it, and without it the app can read nothing), then **Connect to your PC**. With the phone on the same
network as the PC and **Add a phone…** open, enter the address and token it
shows, then press **Set up from the PC** under Cloud inbox. Both screens show the
same key fingerprint. Press **Sync now** once, and leave it: it syncs every 6
hours on unmetered networks, both adjustable, and warns on the phone before
unsent history is due to be deleted.

The window answers the phone only while it is open. If the phone cannot reach
the PC, allow Screen Time through Windows Firewall on **private** networks.

- **Below Android 9** a phone records no screen-on or unlock events, so its
  headline is the time spent in apps, and says so.
- **Xiaomi's MIUI** refuses `adb install` unless Developer options → **Install
  via USB** is on; copying the APK over and opening it in the file manager works.
- **Uninstalling the app** forgets the phone's id, so a reinstalled one appears
  as a second phone. After it has synced once, `screentime merge-phone` lists the
  phones, shows what a merge would do, and folds the old one into the new.

## Configuration

No configuration file is needed; everything below has a default.

**The data folder** (`-DataDir` at install, or the folder chosen on first run)
holds everything that must survive a reset:

| Path | What it is |
|---|---|
| `live\screen-time.db` | The working SQLite database, unless `LiveDir` puts it elsewhere. |
| `screen-time.db` | A consistent backup, rewritten at most hourly. **Restore from this one.** |
| `logos\` | App logos, named after the app (`VS Code.svg`). A phone's are in `logos\<phone>\`, for example `logos\pixel-8\`. |
| `colours.json` | Brand colours beyond the built-in ones, app name to hex. A phone's are `colours.<phone>.json`. |
| `settings.json` | `DeviceLabel` (the name on the overview), set from **This PC…** in the settings menu; `Inbox`, the phones' cloud inbox, set by **Add a phone…**; and `LiveDir`, set by `screentime move-live`. |

**If a sync client watches the data folder**, keep the working database out of
its sight. Nothing is gained by uploading it, and reading it mid-write can only
do harm; the backup is what a sync client should have. Exit the app (the sampler
can stay running), then from a clone:

```powershell
dotnet run --project src\ScreenTime.Cli -- move-live D:\ScreenTimeNative-live
```

It copies the database, checks that every row matches, then switches over and
says where the old copy is. `move-live --default` moves it back.

**A missing working database is restored from the backup**, never started
empty, and a backup is never replaced by a much shorter history.

**The local folder**, `%LOCALAPPDATA%\Screen Time Native`, holds what is cheap
to lose:

| Path | What it is |
|---|---|
| `location.json` | Which data folder to use. `Install.ps1` writes it. |
| `app-settings.json` | Theme, zoom, By App's table or grid, tray and notification choices. |
| `sampler\` | What was recorded since the last save, at most 15 minutes, and the sampler's heartbeat. |
| `logs\` | The sampler's log. |
| `logo-cache\` | Logos at the size they are shown, remade when missing. |

**The phones' key folder** (optional, by default `ScreenTimeNative-keys` at the root
of the data folder's drive) holds `inbox-key.pem` and `inbox-tokens.json`. It is
kept out of the data folder, which is meant to be synced to a cloud, and only
you can read it. An existing key is connected from the CLI:

```powershell
screentime inbox --url https://<project>.supabase.co/functions/v1/inbox/screen-time --key D:\keys\inbox-key.pem
```

Two environment variables move both folders, for demo or test runs:
`SCREENTIME_DATA_DIR` (the data folder) and `SCREENTIME_LOCAL_DIR` (the local
folder). Set both, or a demo run writes into your real preferences.

## Usage

- **Zoom** like a browser: **Ctrl+Plus**, **Ctrl+Minus**, **Ctrl+mouse wheel**,
  **Ctrl+0** to reset (50 % to 200 %, remembered). Also in the settings menu.
- **Sync now** (top bar or tray) saves what the sampler has recorded straight
  away, instead of at its next quarter hour.
- **Tray**: closing the window keeps the app in the notification area, with
  today's time in its tooltip. Right-click it for Sync now, the options and Exit.
  Recording does not depend on it. The icon is a small process of its own
  (15 to 21 MB of private memory on the author's PC, measured 2026-11-11);
  the window is another, which ends when it closes and gives its memory back.
- **Notifications** when recording stops or a save fails (settings or tray).
  They come from the tray icon, so they need it running.
- **Start at login**: settings menu or tray. It starts straight to the tray.
- **Rename an app, or change its colour**: **Rename or recolour…** in the
  "..." beside its name (hover a row or a card; always shown on an app's page).
  Pick a colour or type its hex code; "Default colour" goes back. Both are
  stored with the history.
- **Logos**: **Set logo…** in the same menu, or drop an image on the app's
  name. Files live in the data folder's `logos\`, named after the app
  (`VS Code.svg`); dropping files there works too.
- **Hide an app** from By App: **Hide from this page** in its "..." menu. It
  still counts in every total; **Show N hidden** under the list brings it back.
- **Merge one app into another**: **Merge into…** in its "..." menu. Its time
  and opens then count as the other app's on every page; **Separate** on that
  app's Merged apps card undoes it.
- **Search apps** on By App finds an app by its name, its name before a
  rename, or its key or package, folded and hidden apps included. **/** or
  **Ctrl+F** goes to the box; **Esc** clears it, then leaves it.
- **Table or Grid** on By App (remembered). **Backspace** or **Alt+Left** on an app's page or
  on Activity goes back.
- **Light or dark**: the sun or moon button in the top bar. Settings > Theme can
  follow Windows' setting instead. The phone app has the same button, at its
  top right.
- **Alt+1** opens this PC, **Alt+2** to **Alt+9** the phones, in the sidebar's
  order. Settings > Keyboard shortcuts lists every key.
- **Click a Top apps bar**, a name under Apps by day or a row of the Apps table to
  open that app's page.
- **This PC…** in the settings menu sets the name on the overview.

The app always opens maximised.

## Tech stack and architecture

- **App**: WinUI 3 (Windows App SDK) on .NET 10, built in code rather than XAML,
  on the Onyx design system. H.NotifyIcon for the tray, Svg.Skia for SVG logos,
  Geist for type. One exe runs as separate processes: the sampler (`--sample`),
  the tray icon, which never loads WinUI, and the window (`--dashboard`).
- **Core**: Win32 for the foreground window and the lock state; SQLite
  (Microsoft.Data.Sqlite) for the history.
- **CLI**: `screentime`, for the sampler, a report, phones, the demo history and
  checks.
- **Phone app** (`android/`): Kotlin on Android's public `UsageStatsManager`,
  with no dependencies at all. **Inbox** (`supabase/`): one Edge Function.

```mermaid
flowchart TD
  W["The foreground window and the lock state<br/>every 2 seconds"] --> S["Screen Time Native Sampler<br/>from sign-in, not elevated"]
  S -->|every 15 min| DB[("live\screen-time.db<br/>the working database")]
  DB --> B[("screen-time.db<br/>the backup")]
  DB --> A["The app: pages, charts, tray"]
  P["Screen Time Reporter<br/>on each phone, every 6 hours"] -->|sealed to this PC's key| I["Cloud inbox<br/>cannot read it"]
  I --> S
```

### How recording works

- **Screen Time Native Sampler** starts at every sign-in, and within the hour
  if it ever stops, as you, unelevated and without a window. Every two seconds it asks Windows which window is in
  front and whether the session is locked, and writes each span to a small
  file when the foreground changes. Every 15 minutes it saves those spans into
  the database and, at most hourly, writes a backup beside it.
- **A sleep is not usage.** When the clock jumps (the PC slept), the span
  ends at the last sample and the sleep is recorded as such. If the sampler is
  killed - Windows signs out before hibernating - the next start recovers its
  last span from its heartbeat.
- **Locked is not active.** The lock screen counts as locked, never as an app;
  a moment with no foreground window at all is shown as unattributed rather
  than guessed at.
- Store apps all run inside one host process; the sampler looks past it to the
  app itself, and flags the rare case it cannot.

## Security and privacy

- **Where data lives**: the history, its backup, the logos and the device
  settings are in the data folder you chose; preferences, logs and what is not yet
  saved in `%LOCALAPPDATA%\Screen Time Native`. None of it is encrypted, so anyone
  who can read the data folder can read which apps you used and when.
- **What is recorded**: the app in front, and for how long. Never a window
  title, a keystroke or anything on the screen.
- **Nothing leaves the PC**: the app has no account and sends no telemetry.
  Without phones it makes no network calls at all. With phones, it calls the
  cloud inbox to fetch their uploads, which are sealed to this PC's key
  (ECDH P-256, HKDF-SHA256, AES-256-GCM) so the inbox stores only ciphertext;
  it sends nothing of the PC's. **Add a phone…** also answers phones on your home
  network while it is open: one address, behind a token, giving out only the
  inbox's address and this PC's public key. A cloud client you point at the data
  folder is the only other copy that leaves, and that is your choice.
- **No credentials**: there is nothing to sign in to. The phones' inbox key
  and tokens, when used, live in a folder only you can read, outside the data
  folder. A phone stores the inbox's address, this PC's public key and the token
  in the app's private storage, and no usage.
- **Privileges**: nothing runs as Administrator.
- **Known limitations**: the database is unencrypted, and a screen that turns
  off while the PC stays unlocked still counts as time in the app in front.

To report a vulnerability, see [SECURITY.md](SECURITY.md).

## Development

From the root of a clone, in PowerShell 7 (`pwsh`):

```powershell
dotnet build ScreenTimeNative.slnx
dotnet test --project tests\ScreenTime.Core.Tests\ScreenTime.Core.Tests.csproj
dotnet run --project src\ScreenTime.Cli -- status          # is the sampler recording?
dotnet run --project src\ScreenTime.Cli -- stats --days 7  # totals and top apps
dotnet run --project src\ScreenTime.Cli -- sample --out $env:TEMP\st --seconds 30   # a test run beside the real one
dotnet run --project src\ScreenTime.Cli -- demo-data demo-data --logos <your data folder>\logos   # an invented history
```

**The screenshots** are captured from that demo history with the Debug build:

```powershell
dotnet build src\ScreenTime.App\ScreenTime.App.csproj -c Debug -p:Platform=x64
& scripts\Capture-Views.ps1 -Views 'overview=overview,0' -FullPage 1440
```

`Capture-Views.ps1` writes PNGs to `screenshots\` (git-ignored); the README's
copies are those as WebP (`ffmpeg -i <png> -c:v libwebp -quality 92 <webp>`), in
`docs/screenshots/`, dark and `-light`. The demo's theme is `Theme` in
`demo-data\local\app-settings.json`.

**The phone app** builds from `android\`, with a JDK as `JAVA_HOME` (Android
Studio's bundled one works):

```powershell
cd android; .\gradlew.bat testDebugUnitTest assembleDebug
```

Its unit tests also seal a few envelopes, which the next `dotnet test` opens. A
release build is signed only when `android\keystore.properties` (git-ignored)
names your keystore with `storeFile`, `storePassword`, `keyAlias` and
`keyPassword`; see [`android/app/build.gradle.kts`](android/app/build.gradle.kts).
Its images above come from an emulator, never a real phone:

```powershell
node scripts\Capture-Phone.mjs
```

**The inbox function's tests** run it with its database stubbed:

```powershell
node --test supabase/functions/inbox/index.test.mjs
```

A **release build** is what `scripts\Install.ps1` publishes: a self-contained
`dotnet publish` of `src\ScreenTime.App` in Release.

## Contributing, license and support

Issues and pull requests are welcome; see [CONTRIBUTING.md](CONTRIBUTING.md).
Please leave your own usage data, app lists and device names out of reports.

Released under the [MIT](LICENSE) license. Geist is © Vercel, under the SIL
Open Font License (`src/ScreenTime.App/Assets/Fonts/OFL.txt`). The line icons are
[Lucide](https://lucide.dev)'s (`src/ScreenTime.App/Assets/Lucide-LICENSE.txt`).

Questions and bug reports go to the
[issue tracker](https://github.com/naimulnashid/screen-time-native/issues).
