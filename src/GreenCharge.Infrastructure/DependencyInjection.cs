using GreenCharge.Infrastructure.CarbonIntensity;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GreenCharge.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddCarbonIntensity(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<CarbonIntensityOptions>(configuration.GetSection(CarbonIntensityOptions.SectionName));
        services.AddMemoryCache();
        services.TryAddSingleton(TimeProvider.System);

        services
            .AddHttpClient<CarbonIntensityClient>((sp, http) =>
            {
                http.BaseAddress = sp.GetRequiredService<IOptions<CarbonIntensityOptions>>().Value.BaseUrl;
                http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            })
            // Retry with backoff, 10 s per-attempt timeout, circuit breaker and a total timeout.
            .AddStandardResilienceHandler(resilience =>
            {
                TimeSpan attemptTimeout = configuration
                    .GetSection(CarbonIntensityOptions.SectionName)
                    .GetValue(nameof(CarbonIntensityOptions.AttemptTimeout), new CarbonIntensityOptions().AttemptTimeout);

                resilience.AttemptTimeout.Timeout = attemptTimeout;
                // Validation requires the breaker's sampling window to be at least twice the attempt timeout.
                if (resilience.CircuitBreaker.SamplingDuration < attemptTimeout * 2)
                {
                    resilience.CircuitBreaker.SamplingDuration = attemptTimeout * 2;
                }
            });

        services.AddTransient<EnergyIntervalsProvider>();

        return services;
    }
}
