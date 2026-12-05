namespace GreenCharge.Domain.Chargers;

/// <summary>A charging point that can be reserved.</summary>
public sealed class Charger
{
    public int Id { get; init; }

    public required string Name { get; init; }

    public required string Location { get; init; }

    public decimal PowerKw { get; init; }

    public required string ConnectorType { get; init; }
}
