using System.Text.Json.Serialization;

using GreenCharge.Api.Endpoints;
using GreenCharge.Api.Errors;
using GreenCharge.Domain.Energy;
using GreenCharge.Infrastructure;
using GreenCharge.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

using Scalar.AspNetCore;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context =>
        context.ProblemDetails.Extensions.TryAdd("traceId", context.HttpContext.TraceIdentifier));
builder.Services.AddExceptionHandler<DomainExceptionHandler>();

// Malformed query values (e.g. hours=abc) throw BadHttpRequestException, so they get a ProblemDetails with a code too.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

// Web defaults accept numbers as strings, which makes OpenAPI type every number as "integer | string".
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);

builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .AllowAnyHeader()
    .AllowAnyMethod()
    .WithExposedHeaders("Content-Disposition", "Location")));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ChargingWindowFinder>();
builder.Services.AddCarbonIntensity(builder.Configuration);
builder.Services.AddPersistence(builder.Configuration);

WebApplication app = builder.Build();

DependencyInjection.ValidateConnectionString(app.Configuration);

// Production schema is applied from db/init.sql (idempotent script), never by the app itself.
if (app.Environment.IsDevelopment())
{
    await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors();

app.MapOpenApi();
app.MapScalarApiReference("/docs");
app.MapHealthChecks("/health");

// The bare API address leads to the docs instead of a 404.
app.MapGet("/", () => TypedResults.Redirect("/docs")).ExcludeFromDescription();

app.MapEnergyEndpoints();
app.MapChargerEndpoints();
app.MapReservationEndpoints();

await app.RunAsync();
