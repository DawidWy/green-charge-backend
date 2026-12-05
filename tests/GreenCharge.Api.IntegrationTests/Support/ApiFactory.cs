using GreenCharge.Infrastructure;
using GreenCharge.Infrastructure.CarbonIntensity;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace GreenCharge.Api.IntegrationTests.Support;

/// <summary>
/// Runs the API in memory with a fake clock (2026-12-05 10:00Z, as the fixture) and a fake Carbon API.
/// Pass a connection string to use a real PostgreSQL database (see <see cref="PostgresFixture"/>).
/// </summary>
public sealed class ApiFactory(string? connectionString = null) : WebApplicationFactory<Program>
{
    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero));

    public FakeCarbonApiHandler CarbonApi { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        if (connectionString is not null)
        {
            builder.UseSetting($"ConnectionStrings:{DependencyInjection.ConnectionStringName}", connectionString);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Time);
            services.AddHttpClient<CarbonIntensityClient>()
                .ConfigurePrimaryHttpMessageHandler(() => CarbonApi);
        });
    }
}
