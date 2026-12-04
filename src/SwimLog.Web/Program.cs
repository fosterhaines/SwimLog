using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SwimLog.Web.Components;
using SwimLog.Web.Data;
using SwimLog.Web.Features.Backup;
using SwimLog.Web.Features.Export;
using SwimLog.Web.Features.Health;
using SwimLog.Web.Features.Seed;
using SwimLog.Web.Features.Workouts.Shared;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException(
        "Connection string 'Default' is missing. Set ConnectionStrings__Default or use dotnet user-secrets.");

builder.Services.AddDbContextFactory<AppDbContext>(options =>
    options.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure()));

builder.Services.Configure<BackupOptions>(builder.Configuration.GetSection("Backup"));
builder.Services.AddHostedService<BackupWorker>();
builder.Services.Configure<SeedOptions>(builder.Configuration.GetSection("Seed"));

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(options =>
        // Pool wifi drops and phones sleep: keep a disconnected session (and the form in it) for 30 minutes, not 3.
        options.DisconnectedCircuitRetentionPeriod = TimeSpan.FromMinutes(30));

var app = builder.Build();

// Single-user app: apply migrations on startup.
await using (var db = await app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync())
{
    await db.Database.MigrateAsync();
    await SeedDatabase.RunAtStartupAsync(db, app.Services.GetRequiredService<IOptions<SeedOptions>>(),
        app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(SeedDatabase)));
    await WorkoutSchema.EnsureReadableAsync(db);
    await WorkoutSearchText.BackfillAsync(db);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

// Local-only over plain HTTP inside Docker, so no HTTPS redirection / HSTS.
app.UseAntiforgery();

app.MapStaticAssets();
app.MapHealthCheck();
app.MapExportWorkouts();
app.MapSeedSnapshot();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
