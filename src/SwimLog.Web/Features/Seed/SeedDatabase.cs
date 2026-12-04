using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;

namespace SwimLog.Web.Features.Seed;

/// <summary>
/// A full copy of the app's data (workouts, templates and settings, with their Ids and created/updated
/// times) that a fresh, empty database is filled from at startup: a new Mac, a wiped Docker volume.
/// Unlike an import, it never merges: a database with anything in it is left alone.
/// </summary>
public static class SeedDatabase
{
    public sealed record Snapshot(
        DateTime CapturedUtc,
        int SchemaVersion,
        IReadOnlyList<Workout> Workouts,
        IReadOnlyList<WorkoutTemplate> Templates,
        IReadOnlyList<AppSetting> Settings);

    public enum Outcome { Seeded, NotEmpty }

    /// <summary>Downloads the current data as a snapshot; <c>./seed.sh</c> saves it as the seed file.</summary>
    public static IEndpointRouteBuilder MapSeedSnapshot(this IEndpointRouteBuilder app)
    {
        app.MapGet("/export/snapshot", async (IDbContextFactory<AppDbContext> dbFactory, CancellationToken ct) =>
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var bytes = System.Text.Encoding.UTF8.GetBytes(Serialize(await CaptureAsync(db, DateTime.UtcNow, ct)));
            return Results.File(bytes, "application/json", "swimlog-seed.json");
        });
        return app;
    }

    public static async Task<Snapshot> CaptureAsync(AppDbContext db, DateTime utcNow, CancellationToken ct = default) => new(
        utcNow,
        Workout.CurrentSchemaVersion,
        await db.Workouts.AsNoTracking().OrderBy(w => w.Date).ThenBy(w => w.CreatedUtc).ToListAsync(ct),
        await db.Templates.AsNoTracking().OrderBy(t => t.CreatedUtc).ToListAsync(ct),
        await db.Settings.AsNoTracking().OrderBy(s => s.Key).ToListAsync(ct));

    public static string Serialize(Snapshot snapshot) => JsonSerializer.Serialize(snapshot, Options);

    /// <exception cref="InvalidDataException">The file isn't a snapshot this version of SwimLog can read.</exception>
    public static Snapshot Deserialize(string json)
    {
        Snapshot? snapshot;
        try
        {
            snapshot = JsonSerializer.Deserialize<Snapshot>(json, Options);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"This isn't a SwimLog snapshot: {ex.Message}", ex);
        }
        if (snapshot?.Workouts is null || snapshot.Templates is null || snapshot.Settings is null)
            throw new InvalidDataException("This isn't a SwimLog snapshot: it needs \"workouts\", \"templates\" and \"settings\" lists.");
        if (snapshot.SchemaVersion > Workout.CurrentSchemaVersion)
            throw new InvalidDataException(
                $"This snapshot comes from a newer SwimLog (format version {snapshot.SchemaVersion}; this one reads up to {Workout.CurrentSchemaVersion}).");
        return snapshot;
    }

    /// <summary>Loads everything in one transaction, but only when the database has no workouts, templates or settings.</summary>
    public static async Task<Outcome> ApplyAsync(AppDbContext db, Snapshot snapshot, CancellationToken ct = default)
    {
        if (await db.Workouts.AnyAsync(ct) || await db.Templates.AnyAsync(ct) || await db.Settings.AnyAsync(ct))
            return Outcome.NotEmpty;

        db.Workouts.AddRange(snapshot.Workouts);
        db.Templates.AddRange(snapshot.Templates);
        db.Settings.AddRange(snapshot.Settings);
        db.KeepTimestamps = true;   // these rows were created and edited back then, not now
        try
        {
            await db.SaveChangesAsync(ct);   // a single SaveChanges is one transaction
        }
        finally
        {
            db.KeepTimestamps = false;
        }
        return Outcome.Seeded;
    }

    /// <summary>Startup: seeds an empty database from <see cref="SeedOptions.File"/> when that file exists.</summary>
    public static async Task RunAtStartupAsync(AppDbContext db, IOptions<SeedOptions> options, ILogger logger, CancellationToken ct = default)
    {
        var path = options.Value.File;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return;

        Snapshot snapshot;
        try
        {
            snapshot = Deserialize(await File.ReadAllTextAsync(path, ct));
        }
        catch (InvalidDataException ex)
        {
            // Stop rather than start empty: the first workout logged would make the database non-empty for good.
            throw new InvalidOperationException($"Can't seed the database from {path}: {ex.Message} Fix or remove the file.", ex);
        }

        if (await ApplyAsync(db, snapshot, ct) == Outcome.Seeded)
            logger.LogInformation(
                "Seeded the empty database from {Path} (captured {Captured:u}): {Workouts} workouts, {Templates} templates, {Settings} settings",
                path, snapshot.CapturedUtc, snapshot.Workouts.Count, snapshot.Templates.Count, snapshot.Settings.Count);
        else
            logger.LogInformation("Seed file {Path} not used: the database already has data", path);
    }

    // ---------------------------------------------------------------- json

    // The export's options, plus CreatedUtc/UpdatedUtc read back in (their setters are internal, so by
    // default they are written but ignored on reading).
    private static readonly JsonSerializerOptions Options = new(WorkoutJson.Options)
    {
        WriteIndented = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { ReadTimestamps } },
    };

    private static void ReadTimestamps(JsonTypeInfo info)
    {
        if (info.Type != typeof(Workout) && info.Type != typeof(WorkoutTemplate)) return;
        foreach (var property in info.Properties)
        {
            if (property.Set is null
                && property.AttributeProvider is PropertyInfo { Name: nameof(Workout.CreatedUtc) or nameof(Workout.UpdatedUtc) } clr)
                property.Set = (target, value) => clr.SetValue(target, value);
        }
    }
}
