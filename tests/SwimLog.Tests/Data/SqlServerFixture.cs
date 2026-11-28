using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;
using Testcontainers.MsSql;

namespace SwimLog.Tests.Data;

/// <summary>One throwaway SQL Server 2025 container shared by all database tests.</summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-latest")
        .WithCreateParameterModifier(p => p.Platform = "linux/amd64")
        .Build();

    public AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_container.GetConnectionString())
            .Options);

    /// <summary>A context on a separate database in the same container, for tests that need their own.</summary>
    public AppDbContext CreateContext(string database) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(_container.GetConnectionString())
            {
                InitialCatalog = database,
            }.ConnectionString)
            .Options);

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SqlServer";
}
