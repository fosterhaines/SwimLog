using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Workouts.Shared;

namespace SwimLog.Web.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Workout> Workouts => Set<Workout>();
    public DbSet<WorkoutTemplate> Templates => Set<WorkoutTemplate>();
    public DbSet<AppSetting> Settings => Set<AppSetting>();

    /// <summary>
    /// Leave CreatedUtc/UpdatedUtc as they are on save, for rows copied in with their history
    /// (see Features/Seed). Distance, schema version and search text are still recalculated.
    /// </summary>
    internal bool KeepTimestamps { get; set; }

    // A comparer is required so EF notices edits made inside the list.
    private static readonly ValueComparer<List<WorkoutSection>> SectionsComparer = new(
        (a, b) => WorkoutJson.Serialize(a!) == WorkoutJson.Serialize(b!),
        v => WorkoutJson.Serialize(v).GetHashCode(),
        v => WorkoutJson.Deserialize(WorkoutJson.Serialize(v)));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var workout = modelBuilder.Entity<Workout>();

        workout.ToTable("Workouts");
        workout.HasKey(w => w.Id);
        workout.HasIndex(w => w.Date);

        workout.Property(w => w.Course).HasConversion<byte>();
        workout.Property(w => w.Title).HasMaxLength(200);
        workout.Property(w => w.Location).HasMaxLength(200);
        workout.Property(w => w.Notes).HasMaxLength(4000);
        workout.Property(w => w.SearchText).HasDefaultValue("");

        workout.Property(w => w.Duration)
            .HasColumnName("DurationSeconds")
            .HasConversion(
                v => v.HasValue ? (int?)v.Value.TotalSeconds : null,
                v => v.HasValue ? TimeSpan.FromSeconds(v.Value) : null);

        // The whole section/set tree lives in one native SQL Server 2025 json column.
        workout.Property(w => w.Sections)
            .HasColumnType("json")
            .HasConversion(v => WorkoutJson.Serialize(v), v => WorkoutJson.Deserialize(v), SectionsComparer);

        var template = modelBuilder.Entity<WorkoutTemplate>();
        template.ToTable("Templates");
        template.HasKey(t => t.Id);
        template.Property(t => t.Name).HasMaxLength(200);
        template.Property(t => t.Notes).HasMaxLength(4000);
        template.Property(t => t.Sections)
            .HasColumnType("json")
            .HasConversion(v => WorkoutJson.Serialize(v), v => WorkoutJson.Deserialize(v), SectionsComparer);

        var setting = modelBuilder.Entity<AppSetting>();
        setting.ToTable("Settings");
        setting.HasKey(s => s.Key);
        setting.Property(s => s.Key).HasMaxLength(100);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        StampWorkouts();
        return base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges()
    {
        StampWorkouts();
        return base.SaveChanges();
    }

    private void StampWorkouts()
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries<Workout>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified))
                continue;

            var w = entry.Entity;
            var onlySearchText = entry.State == EntityState.Modified
                && entry.Properties.Where(p => p.IsModified).All(p => p.Metadata.Name == nameof(Workout.SearchText));

            w.TotalDistance = w.CalculateTotalDistance();
            w.SchemaVersion = Workout.CurrentSchemaVersion;
            w.SearchText = WorkoutSearchText.For(w);
            if (KeepTimestamps)
                continue;
            if (!onlySearchText)   // a search-text backfill isn't an edit
                w.UpdatedUtc = now;
            if (entry.State == EntityState.Added)
                w.CreatedUtc = now;
        }

        foreach (var entry in ChangeTracker.Entries<WorkoutTemplate>())
        {
            if (KeepTimestamps || entry.State is not (EntityState.Added or EntityState.Modified))
                continue;
            entry.Entity.UpdatedUtc = now;
            if (entry.State == EntityState.Added)
                entry.Entity.CreatedUtc = now;
        }
    }
}
