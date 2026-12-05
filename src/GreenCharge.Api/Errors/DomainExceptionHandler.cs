using GreenCharge.Api.Endpoints;
using GreenCharge.Domain;
using GreenCharge.Domain.Reservations;

using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace GreenCharge.Api.Errors;

/// <summary>
/// Maps <see cref="DomainException"/> (and malformed requests) to ProblemDetails with a machine-readable
/// <c>code</c> field. Anything else falls through to the default 500 ProblemDetails.
/// </summary>
public sealed class DomainExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<DomainExceptionHandler> logger) : IExceptionHandler
{
    public const string BadRequestCode = "BAD_REQUEST";

    private static readonly Dictionary<string, (int Status, string Title)> Mappings = new()
    {
        [ErrorCodes.InvalidDuration] = (StatusCodes.Status400BadRequest, "Invalid duration"),
        [ErrorCodes.StartInPast] = (StatusCodes.Status400BadRequest, "Start in the past"),
        [ErrorCodes.StartNotAligned] = (StatusCodes.Status400BadRequest, "Start not aligned"),
        [ErrorCodes.ChargingWindowNotFound] = (StatusCodes.Status404NotFound, "Charging window not found"),
        [ErrorCodes.CarbonApiUnavailable] = (StatusCodes.Status503ServiceUnavailable, "Carbon Intensity API unavailable"),
        [ErrorCodes.MissingClientId] = (StatusCodes.Status400BadRequest, "Missing client id"),
        [ErrorCodes.InvalidClientId] = (StatusCodes.Status400BadRequest, "Invalid client id"),
        [ErrorCodes.InvalidRange] = (StatusCodes.Status400BadRequest, "Invalid range"),
        [ErrorCodes.ChargerNotFound] = (StatusCodes.Status404NotFound, "Charger not found"),
        [ErrorCodes.ReservationNotFound] = (StatusCodes.Status404NotFound, "Reservation not found"),
        [ErrorCodes.ReservationConflict] = (StatusCodes.Status409Conflict, "Reservation conflict"),
        [ErrorCodes.ReservationAlreadyStarted] = (StatusCodes.Status409Conflict, "Reservation already started"),
    };

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        (int status, string title, string code, string detail)? problem = exception switch
        {
            DomainException domain => Map(domain),
            BadHttpRequestException badRequest =>
                (badRequest.StatusCode, "Bad request", BadRequestCode, badRequest.Message),
            _ => null,
        };

        if (problem is not { } p)
        {
            return false;
        }

        if (p.status >= StatusCodes.Status500InternalServerError)
        {
            logger.LogWarning(exception, "Request failed with {Code}.", p.code);
        }

        httpContext.Response.StatusCode = p.status;

        ProblemDetails details = new()
        {
            Status = p.status,
            Title = p.title,
            Detail = p.detail,
            Extensions = { ["code"] = p.code },
        };

        AddDetails(details, exception);

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = details,
        });
    }

    /// <summary>Extra fields the client needs to react: every broken rule, or the conflicts and the next free start.</summary>
    private static void AddDetails(ProblemDetails details, Exception exception)
    {
        switch (exception)
        {
            case ReservationValidationException validation:
                details.Extensions["errors"] = validation.Errors;
                break;

            case ReservationConflictException conflict:
                details.Extensions["conflicts"] = conflict.Conflicts
                    .Select(r => new ConflictResponse(r.Start, r.End))
                    .ToList();
                details.Extensions["nextFreeStart"] = conflict.NextFreeStart;
                break;
        }
    }

    private static (int, string, string, string) Map(DomainException exception)
    {
        (int status, string title) = Mappings.GetValueOrDefault(
            exception.Code,
            (StatusCodes.Status400BadRequest, "Business rule violation"));

        return (status, title, exception.Code, exception.Message);
    }
}
