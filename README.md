# Screen Time (native)

[![CI](https://github.com/naimulnashid/screen-time-native/actions/workflows/ci.yml/badge.svg)](https://github.com/naimulnashid/screen-time-native/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/naimulnashid/screen-time-native)](https://github.com/naimulnashid/screen-time-native/releases/latest)
[![MIT license](https://img.shields.io/github/license/naimulnashid/screen-time-native)](LICENSE)

A native Windows app that keeps a **permanent history of which app you were
using on this PC, and for how long**. Windows keeps no lasting record of it,
and a Windows reset would erase one if it did. This app records the
foreground window every two seconds into a database on another drive, so the
history survives.

Built with WinUI 3 on .NET 10, on the Onyx design system. A native port of the laptop side of the
[Screen Time Dashboard](https://github.com/naimulnashid/screen-time-tracker)
web app, sharing its design and its rules but no code. Local only: no server,
no account, and no network calls unless you connect Android phones through
their encrypted cloud inbox. **It never records window titles** - which app,
and for how long, nothing more.

> **Status:** in active development, built for my own setup. Updates can change the database format, so back up the data folder before updating. It needs a data folder off the Windows drive (by default `D:\PersistentData\screen-time-native`).

## What it shows

- **Overview**: today (or the latest day), the daily average over days with
  data, and the total over all history; the daily trend, with a point on each
  day well above trend; a six-month activity heat map (Expand for the full
  history); the shape of the day by hour; the average day by day of week and by month (averages over
  recorded days, never totals); the top apps by day and the most opened by
  day; and **where the time went** - active, locked, unattributed,
  asleep.
- **By App**: the top apps by time and by opens, and every app with its time,
  opens and days, as a table or a grid of cards, with a search over every
  app. Hide an app from this page,
  or merge one app into another. Apps with a minute or more open a detail
  page: time or opens per day and per hour, on one switch, its average day by day of week
  and by month, the typical and the longest
  session, every recorded path merged into the app, and the apps you merged
  into it.
- **Sync Status**: whether the sampler is recording right now, the run
  history, and the scheduled task as Windows reports it.
- **Android phones**, optional: phones running the web project's
  [Android reporter](https://github.com/naimulnashid/screen-time-tracker/tree/main/android)
  upload through an end-to-end encrypted cloud inbox, which this app empties
  every 15 minutes. A sidebar then lists this PC and each phone, and a phone
  gets the same pages: screen-on time and unlocks, its apps, how much of
  screen-on any app accounts for, and a Sync Status that says how far back
  the phone's own history reaches. A phone's headline is screen-on time, not
  the sum of its apps, which cover only about three quarters of it.

Every page covers all history. The day-by-day charts and By day of week
each carry their own range menu (7d / 30d / 90d / All), opening on 30 days.

An **open** is a visit, not a focus event: alt-tabbing away and straight back
is one open, and leaving for another app and returning is two.

## Screenshots

Every page, top to bottom, on an invented history (`screentime demo-data`) -
an invented laptop and phone, nobody's real usage. App logos are not shipped: `--logos` borrows the ones
you have added, for the demo's own apps only, and a fresh install shows each
app's colour swatch until you add some. Each image follows your GitHub theme.

<details open>
<summary><b>Overview</b> - today, trend, activity, shape of the day, by day of week and by month, top and most opened apps by day, where the time went</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/overview-light.webp">
  <img src="docs/screenshots/overview.webp" alt="The overview, top to bottom: today, the daily average and the all-history total; the daily trend; a six-month activity heat map; active time by hour of day; the average day by day of week and by month, side by side; top apps by day and most opened by day as stacked areas with logos in their legends and a 30-day range menu; and where the time went as a donut of active, locked, unattributed and asleep time beside a legend">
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
<summary><b>App detail</b> - daily trend, then shape of the day, each as time or opens; by day of week and by month; sessions; merged paths</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/app-detail-light.webp">
  <img src="docs/screenshots/app-detail.webp" alt="VS Code's page: total time, opens, typical and longest session; time per day with a Time and Opens switch and a 30-day range menu; time by hour of day with the same switch; its average day by day of week and by month; and the recorded path the app resolved from">
</picture>

</details>

<details>
<summary><b>Sync Status</b> - the sampler, the run history, and its task</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/sync-status-light.webp">
  <img src="docs/screenshots/sync-status.webp" alt="The Sync Status page: the sampler running, the last save and what is stored; the run history with one failed run and its error; and the sign-in task">
</picture>

</details>

<details>
<summary><b>A phone's Overview</b> - screen time and unlocks, trend, activity, shape of the day, apps by day, apps against screen-on</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/phone-overview-light.webp">
  <img src="docs/screenshots/phone-overview.webp" alt="A phone's overview in Android green, with the device sidebar listing the laptop and the phone: today, the daily average and the all-history total of screen-on time; unlocks today, per day and in all; the daily trend; the activity heat map; screen-on by hour of day; by day of week and by month; top apps and most opened by day, with the launcher left out of opens; and a donut of time in an app against unaccounted screen-on time">
</picture>

</details>

<details>
<summary><b>A phone's Sync Status</b> - how far back the phone remembers, the last upload, every upload</summary>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/screenshots/phone-sync-status-light.webp">
  <img src="docs/screenshots/phone-sync-status.webp" alt="A phone's Sync Status: how many hours back the phone's events reach, when its last upload was sent and landed, and what is stored; and the run history of uploads through the cloud inbox">
</picture>

</details>

## Install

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

**Phones** (optional) need the inbox's address and this PC's key, set once
from the CLI:

```powershell
screentime inbox --url https://<project>.supabase.co/functions/v1/inbox/screen-time --key D:\keys\inbox-key.pem
```

The tokens go in `inbox-tokens.json` beside the key, `{"drainToken": "...",
"ingestToken": "..."}`; keep the key and tokens out of the synced data
folder. `screentime import-android --db <web dashboard database>` copies the
web dashboard's phone history in once. A phone's logos go in
`logos\<phone>\`, for example `logos\pixel-8\`.

## How recording works

- **Screen Time Native Sampler** starts at every sign-in, as you, unelevated
  and without a window. Every two seconds it asks Windows which window is in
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

## Using it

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
  follow Windows' setting instead.
- **Alt+1** opens this PC, **Alt+2** to **Alt+9** the phones, in the sidebar's
  order. Settings > Keyboard shortcuts lists every key.
- **Click a Top apps bar** to open that app's page.
- **This PC…** in the settings menu sets the name on the overview.

The app always opens maximised.

## Development

```powershell
dotnet build ScreenTimeNative.slnx
dotnet test --project tests\ScreenTime.Core.Tests\ScreenTime.Core.Tests.csproj
dotnet run --project src\ScreenTime.Cli -- status          # is the sampler recording?
dotnet run --project src\ScreenTime.Cli -- stats --days 7  # totals and top apps
dotnet run --project src\ScreenTime.Cli -- sample --out $env:TEMP\st --seconds 30   # a test run beside the real one
dotnet run --project src\ScreenTime.Cli -- demo-data demo-data --logos <your data folder>\logos   # an invented history
& scripts\Capture-Views.ps1 -Views 'overview=overview,0' -FullPage 1440
```

The README's images are those captures (PNGs in the git-ignored
`screenshots\`) as WebP (`ffmpeg -i <png> -c:v libwebp -quality 92 <webp>`),
in `docs/screenshots/`, dark and `-light`. The demo's theme is `Theme` in
`demo-data\local\app-settings.json`.

## License

[MIT](LICENSE). Geist is © Vercel, under the SIL Open Font License
(`src/ScreenTime.App/Assets/Fonts/OFL.txt`).
