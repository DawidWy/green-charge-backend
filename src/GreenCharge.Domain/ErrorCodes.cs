namespace GreenCharge.Domain;


/// <summary>Error codes exposed to the client in the <c>code</c> field of ProblemDetails.</summary>

public static class ErrorCodes

{
    public const string InvalidDuration = "INVALID_DURATION";
    public const string StartInPast = "START_IN_PAST";
    public const string StartNotAligned = "START_NOT_ALIGNED";
    public const string ChargingWindowNotFound = "CHARGING_WINDOW_NOT_FOUND";
    public const string CarbonApiUnavailable = "CARBON_API_UNAVAILABLE";
    public const string MissingClientId = "MISSING_CLIENT_ID";
    public const string InvalidClientId = "INVALID_CLIENT_ID";
    public const string InvalidRange = "INVALID_RANGE";
    public const string ChargerNotFound = "CHARGER_NOT_FOUND";
    public const string ReservationNotFound = "RESERVATION_NOT_FOUND";
    public const string ReservationConflict = "RESERVATION_CONFLICT";
    public const string ReservationAlreadyStarted = "RESERVATION_ALREADY_STARTED";
}
