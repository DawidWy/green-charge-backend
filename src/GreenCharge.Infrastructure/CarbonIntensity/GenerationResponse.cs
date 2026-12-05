namespace GreenCharge.Infrastructure.CarbonIntensity;

// Shape of GET /generation/{from}/{to}. Dates stay strings: the API uses "2026-12-05T00:00Z" (no seconds),
// which is parsed explicitly instead of relying on System.Text.Json's ISO 8601 profile.
internal sealed record GenerationResponse(List<GenerationItem>? Data);

internal sealed record GenerationItem(string? From, string? To, List<GenerationMixItem>? GenerationMix);

internal sealed record GenerationMixItem(string? Fuel, double Perc);
