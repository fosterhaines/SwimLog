using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;

namespace SwimLog.Web.Features.Export;

/// <summary>Every workout as one JSON file: a readable copy that doesn't need SQL Server.</summary>
public static class ExportWorkouts
{
    public sealed record Envelope(DateTime ExportedUtc, int SchemaVersion, IReadOnlyList<Workout> Workouts);

    public static IEndpointRouteBuilder MapExportWorkouts(this IEndpointRouteBuilder app)
    {
        app.MapGet("/export", Download);
        return app;
    }

    public static async Task<Envelope> Handle(AppDbContext db, DateTime utcNow, CancellationToken ct = default)
    {
        var workouts = await db.Workouts.AsNoTracking()
            .OrderBy(w => w.Date).ThenBy(w => w.CreatedUtc)
            .ToListAsync(ct);
        return new Envelope(utcNow, Workout.CurrentSchemaVersion, workouts);
    }

    public static string Serialize(Envelope envelope) =>
        JsonSerializer.Serialize(envelope, new JsonSerializerOptions(WorkoutJson.Options) { WriteIndented = true });

    private static async Task<IResult> Download(IDbContextFactory<AppDbContext> dbFactory, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var envelope = await Handle(db, DateTime.UtcNow, ct);
        var bytes = System.Text.Encoding.UTF8.GetBytes(Serialize(envelope));
        return Results.File(bytes, "application/json", $"swimlog-export-{DateTime.Now:yyyyMMdd}.json");
    }
}
