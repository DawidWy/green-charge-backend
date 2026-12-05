namespace GreenCharge.Domain.Energy;

/// <summary>Paliwa zwracane przez Carbon Intensity API (pole <c>generationmix[].fuel</c>)</summary>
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

    /// <summary>Czyste źródła: biomass, nuclear, hydro, wind, solar</summary>
    public static IReadOnlySet<FuelType> Clean { get; } = new HashSet<FuelType>
    {
        FuelType.Biomass,
        FuelType.Nuclear,
        FuelType.Hydro,
        FuelType.Wind,
        FuelType.Solar,
    };

    public static bool IsClean(this FuelType fuel) => Clean.Contains(fuel);

    /// <summary>Nazwa paliwa w formacie API (małe litery)</summary>
    public static string ToApiName(this FuelType fuel) => fuel.ToString().ToLowerInvariant();

    public static bool TryParse(string? apiName, out FuelType fuel) =>
        Enum.TryParse(apiName, ignoreCase: true, out fuel) && Enum.IsDefined(fuel);
}
