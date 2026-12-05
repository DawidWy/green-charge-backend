using GreenCharge.Api.Endpoints;
using GreenCharge.Api.Errors;
using GreenCharge.Domain.Energy;
using GreenCharge.Infrastructure;

using Scalar.AspNetCore;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context =>
        context.ProblemDetails.Extensions.TryAdd("traceId", context.HttpContext.TraceIdentifier));
builder.Services.AddExceptionHandler<DomainExceptionHandler>();

// Malformed query values (e.g. hours=abc) throw BadHttpRequestException, so they get a ProblemDetails with a code too.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ChargingWindowFinder>();
builder.Services.AddCarbonIntensity(builder.Configuration);

WebApplication app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapOpenApi();
app.MapScalarApiReference("/docs");
app.MapHealthChecks("/health");

app.MapEnergyEndpoints();

app.Run();
