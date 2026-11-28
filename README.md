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

`{ }` repeats a group of sets, `[ ]` splits each rep into continuous segments, and notes go in quotes.
The parser is `Features/Workouts/Shared/SetShorthand.cs`; `Format` and `Parse` round-trip exactly.

## Backup

```bash
./backup.sh                 # writes backups/SwimLog_<timestamp>.bak
```

## Develop

```bash
dotnet test                 # domain tests + SQL Server tests (Testcontainers, needs Docker)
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
tests/SwimLog.Tests/
```

Notes:
- EF Core is pinned to 10.0.x: 11.x requires the .NET 11 SDK.
- Port 8085 because 5000 is used by macOS AirPlay and 8080 by another local container.
