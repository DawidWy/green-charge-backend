namespace GreenCharge.Domain.Energy;

/// <summary>Fuels returned by the Carbon Intensity API (the <c>generationmix[].fuel</c> field).</summary>
public enum FuelType
{
    Biomass,
    Coal,
    Imports,
    Gas,
    Nuclear,
    Other,
    Hydro,
    Solar,
    Wind,
}

public static class FuelTypes
{
    public static IReadOnlyList<FuelType> All { get; } = Enum.GetValues<FuelType>();

    /// <summary>Clean sources: biomass, nuclear, hydro, wind, solar.</summary>
    public static IReadOnlySet<FuelType> Clean { get; } = new HashSet<FuelType>
    {
        FuelType.Biomass,
        FuelType.Nuclear,
        FuelType.Hydro,
        FuelType.Wind,
        FuelType.Solar,
    };

    public static bool IsClean(this FuelType fuel) => Clean.Contains(fuel);

    /// <summary>Fuel name in API format (lowercase).</summary>
    public static string ToApiName(this FuelType fuel) => fuel.ToString().ToLowerInvariant();

    public static bool TryParse(string? apiName, out FuelType fuel) =>
        Enum.TryParse(apiName, ignoreCase: true, out fuel) && Enum.IsDefined(fuel);
}
