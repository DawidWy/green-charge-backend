using GreenCharge.Domain;

namespace GreenCharge.Infrastructure.CarbonIntensity;

/// <summary>The Carbon Intensity API failed and no recent enough cached data is available (mapped to 503).</summary>
public sealed class CarbonApiUnavailableException(string message, Exception? innerException = null)
    : DomainException(ErrorCodes.CarbonApiUnavailable, message, innerException);
