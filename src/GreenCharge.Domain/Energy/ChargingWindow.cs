namespace GreenCharge.Domain.Energy;

/// <summary>Charging window <c>[StartUtc, EndUtc)</c> with the highest average clean energy share.</summary>
public sealed record ChargingWindow(DateTimeOffset StartUtc, DateTimeOffset EndUtc, double CleanShare)
{
    public int IntervalCount => (int)((EndUtc - StartUtc) / HalfHourInterval.Length);
}
