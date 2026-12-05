namespace GreenCharge.Domain.Reservations;

/// <summary>A single reservation rule violation.</summary>
/// <param name="Code">One of <see cref="ErrorCodes"/>.</param>
/// <param name="Message">Human-readable description (English; the client translates by code).</param>
public sealed record ReservationError(string Code, string Message);
