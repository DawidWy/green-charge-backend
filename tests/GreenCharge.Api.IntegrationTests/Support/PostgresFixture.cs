using GreenCharge.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

using Testcontainers.PostgreSql;

namespace GreenCharge.Api.IntegrationTests.Support;

/// <summary>One PostgreSQL 17 container per test class, migrated once (the same migration as in Development).</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17").Build();

    public string ConnectionString => _container.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        await using AppDbContext db = CreateDbContext();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    public AppDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ConnectionString).Options);

    public async Task ResetAsync()
    {
        await using AppDbContext db = CreateDbContext();
        await db.Database.ExecuteSqlRawAsync("DELETE FROM reservations");
    }
}
