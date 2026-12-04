# SwimLog

Personal log of completed swim workouts. Blazor Web App (Interactive Server) + EF Core 10 + SQL Server 2025, vertical slice architecture.

## Run

```bash
cp .env.example .env        # then set a strong SA_PASSWORD
docker compose up -d --build
open http://localhost:8085
```

- Health: `http://localhost:8085/health`
- SQL Server from the host: `localhost,14333` (user `sa`, password from `.env`)
- SQL Server runs as `linux/amd64` under Rosetta (Docker Desktop → Settings → General → "Use Rosetta…"). First start takes ~30 s.
- Migrations are applied automatically on app startup.

## Using it from your phone

The app stays local-only: it is reached over Tailscale, never exposed on the LAN or the internet.

```bash
tailscale serve --bg 8085      # https://<this-mac>.<tailnet>.ts.net → localhost:8085, tailnet devices only
tailscale serve status         # show the URL
tailscale serve reset          # turn it off
```

- HTTPS needs MagicDNS and HTTPS certificates turned on in the Tailscale admin console (DNS page).
- The Mac has to be awake: System Settings → Battery → Options → "Prevent automatic sleeping on power
  adapter when the display is off".
- On the phone, open the URL in Safari → Share → **Add to Home Screen** for a full-screen app icon.
- Pool wifi drops: a disconnected session is kept for 30 minutes, so the page picks up where it was.
  The Log page also keeps an unsaved workout in the browser and offers to restore it if the page is
  reloaded or closed before saving.

## Typing a workout

The log and edit forms have a **Builder | Text** switch. The text format is one section heading per line, then one set per line:

```
Warm-up
400 choice easy

Pre-set
10x100 moderate descend @1:30
4x50 kick strong w/ fins :15 rest

Main set
3x{3x300 @4:30 [150 easy / 100 strong / 50 race]} 1:00 rest "Round 3 all out"
```

Only the main set is required. `{ }` repeats a group of sets, `[ ]` splits each rep into continuous segments, and notes go in quotes.
The parser is `Features/Workouts/Shared/SetShorthand.cs`; `Format` and `Parse` round-trip exactly.

## Stats

The Stats page shows distance, time and breakdowns for a chosen period, plus things that don't depend
on it: a **weekly goal** (a distance or a number of swims, Monday to Sunday) with this week's progress,
your streak and the last 12 weeks; a **calendar** of the last 12 months shaded by distance, where each
day links to its workouts; and **records** (longest workout, biggest week and month). The goal is
stored in the `Settings` table.

**Send-off progress** (button on the Stats page, `/progress`) charts the fastest send-off you used each
day for reps you repeat, so you can see intervals coming down. Reps are compared only with the same
kind: same distance, activity, stroke, gear and pool length, on at least two days. A faint line spans
every send-off used that day (ladders), and each dot opens its workout.

## Templates

**Templates** (top bar) keeps sets you swim again and again. Make one from any workout with
**Save as template** (you can trim it before saving), or write one in the text format. On the Log page,
**Start from a template** fills in its sets, names the workout after it and copies its notes; the pool is
the one you used last. Templates never appear in the workout list or stats.

## Importing workouts

`/import` (linked at the bottom of the Stats page) takes a SwimLog export (`.json`) or a text file of
workouts in the typed format, each starting with a header line; `>` lines become the workout's notes:

```
=== 2026-09-16 · SCY · Challenge 50s ===
> challenge was :50
Warm-up
3x{3x50 kick build; 150 build}

Main set
2x{50 @:50; 2x50 @:55; 3x50 @1:00; 4x50 @1:05; 5x50 @1:10}
```

It shows a preview first and saves nothing until you confirm. Workouts already in the app are skipped
(by Id for exports; by date and identical sets for text), so importing the same file twice is safe.
Transcribed history lives in `imports/` (git-ignored).

## Finding past workouts

The search box on the Workouts page looks through titles, locations, notes and each workout in the
text format above, so you search the way you'd type a set: `10x100 @1:30`, `paddles`, `3x300`.
Every word has to match, in any order; `"rec center"` in quotes matches as a phrase, and
`10 x 100` means `10x100`. Dates, pool and a minimum distance narrow it further (behind **Filters**
on a phone). Filters live in the URL, so a search can be bookmarked; **Log again** on a row starts a
new workout from it.

The searched text is stored per workout (`SearchText`, kept current on save; rows from before it
existed are filled in at startup).

## Backup and restore

The app backs up the database on its own: once a day it checks `backups/`, and when the newest
`SwimLog_<timestamp>.bak` is 21 days old or more it takes a new one, then keeps only the 3 newest.
Every backup is checked with `RESTORE VERIFYONLY ... WITH CHECKSUM`; a pass leaves a `.verified` file
beside it (the Stats page says "verified"), and a backup that fails the check is removed and retried.
A backup missed while the Mac was off happens at the next check. The last and next backup dates are
shown at the bottom of the Stats page. Settings are in the `Backup` config section (`IntervalDays`, `Keep`).

```bash
./backup.sh                                     # back up now (e.g. before a risky change); verifies, keeps 3
./restore.sh --verify SwimLog_<timestamp>.bak   # restore into a scratch database and compare counts
./restore.sh SwimLog_<timestamp>.bak            # replace the live data (asks first, backs up current data)
```

`http://localhost:8085/export` (also linked from the Stats page) downloads every workout as JSON,
a readable copy that doesn't need SQL Server.

## Seeding a new database

```bash
./seed.sh        # saves the current workouts, templates and settings as seed/swimlog-seed.json
```

When the app starts against an **empty** database (a new Mac, a wiped `sqldata` volume) and
`seed/swimlog-seed.json` exists, it loads everything from it, keeping Ids and created/updated times;
the log says what it loaded. A database with anything in it is never touched, so the file can stay
there. Re-run `./seed.sh` whenever you want the seed to catch up. The file is personal data and
git-ignored; `/export/snapshot` downloads the same thing. A damaged seed file stops startup (rather
than starting empty) until it is fixed or removed. `./smoke.sh` gives its copy an empty seed folder.

## Develop

```bash
dotnet test                 # domain tests + SQL Server tests (Testcontainers, needs Docker)
./smoke.sh                  # build the image, run it as a throwaway copy, drive it in headless Chrome
dotnet ef migrations add <Name> -p src/SwimLog.Web -o Data/Migrations
```

Running the web project outside Docker needs a connection string:

```bash
dotnet user-secrets --project src/SwimLog.Web set ConnectionStrings:Default \
  "Server=localhost,14333;Database=SwimLog;User Id=sa;Password=<SA_PASSWORD>;TrustServerCertificate=True"
```

## Layout

```
src/SwimLog.Web/
  Domain/      Workout → WorkoutSection → SetItem tree (SwimItem | GroupItem), Segment, WorkoutRules
  Data/        AppDbContext (Sections stored in one native json column), migrations
  Features/    one folder per slice: UI + static handler, using AppDbContext directly
               (Backup/ also has the BackupWorker hosted service)
tests/SwimLog.Tests/
```

`./smoke.sh` is the check that the container actually works in a browser (not just that it renders):
it starts its own compose project on port 8086 with its own database and backup folder, so your data is
never touched, then logs, finds and deletes a workout on a phone-sized page and waits for a verified backup.
The browser tests are in `tests/SwimLog.E2E` (Playwright with your installed Chrome) and are skipped by a
plain `dotnet test`.

Notes:
- The SDK is pinned in `global.json` (10.0.302, patch roll-forward) and the Dockerfile uses the matching
  `sdk:10.0.302` / `aspnet:10.0.10` images; bump all three together.
- EF Core is pinned to 10.0.x: 11.x requires the .NET 11 SDK.
- Port 8085 because 5000 is used by macOS AirPlay and 8080 by another local container.
