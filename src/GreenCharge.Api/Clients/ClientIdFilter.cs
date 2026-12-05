using GreenCharge.Domain;

using Microsoft.OpenApi;

namespace GreenCharge.Api.Clients;

/// <summary>
/// Requires the anonymous client identifier (<c>X-Client-Id</c>, a UUID kept by the browser) and stores it
/// for the handler, which reads it with <see cref="ClientIdExtensions.GetClientId"/>.
/// </summary>
public sealed class ClientIdFilter : IEndpointFilter
{
    public const string HeaderName = "X-Client-Id";

    private static readonly object ItemKey = new();

    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        string? header = context.HttpContext.Request.Headers[HeaderName];

        if (string.IsNullOrWhiteSpace(header))
        {
            throw new DomainException(ErrorCodes.MissingClientId, $"The {HeaderName} header is required.");
        }

        if (!Guid.TryParse(header, out Guid clientId) || clientId == Guid.Empty)
        {
            throw new DomainException(ErrorCodes.InvalidClientId, $"The {HeaderName} header must be a non-empty UUID.");
        }

        context.HttpContext.Items[ItemKey] = clientId;

        return next(context);
    }

    internal static Guid Read(HttpContext httpContext) =>
        httpContext.Items.TryGetValue(ItemKey, out object? value) && value is Guid clientId
            ? clientId
            : throw new InvalidOperationException($"{nameof(ClientIdFilter)} is not applied to this endpoint.");
}

public static class ClientIdExtensions
{
    public static Guid GetClientId(this HttpContext httpContext) => ClientIdFilter.Read(httpContext);

    /// <summary>Adds <see cref="ClientIdFilter"/> and documents the header in OpenAPI, so Scalar shows an input for it.</summary>
    public static TBuilder RequireClientId<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.AddEndpointFilter<TBuilder, ClientIdFilter>();

        builder.AddOpenApiOperationTransformer((operation, _, _) =>
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = ClientIdFilter.HeaderName,
                In = ParameterLocation.Header,
                Required = true,
                Description = "Anonymous client identifier (UUID) generated and stored by the browser.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" },
            });

            return Task.CompletedTask;
        });

        return builder;
    }
}
