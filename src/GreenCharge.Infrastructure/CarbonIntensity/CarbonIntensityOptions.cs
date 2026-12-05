namespace GreenCharge.Infrastructure.CarbonIntensity;

public sealed class CarbonIntensityOptions
{
    public const string SectionName = "CarbonIntensity";

    public Uri BaseUrl { get; set; } = new("https://api.carbonintensity.org.uk/");

    /// <summary>How long fetched data is served without asking the API again.</summary>
    public TimeSpan FreshFor { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>How old cached data may be when the API fails (served with <c>isStale = true</c>).</summary>
    public TimeSpan StaleFallbackFor { get; set; } = TimeSpan.FromHours(2);

    /// <summary>Timeout of a single attempt to call the API.</summary>
    public TimeSpan AttemptTimeout { get; set; } = TimeSpan.FromSeconds(10);
}
