using System.Net;
using System.Text;

namespace GreenCharge.Api.IntegrationTests.Support;

/// <summary>Stands in for the Carbon Intensity API: records requests and replies with the step 1 fixture by default.</summary>
public sealed class FakeCarbonApiHandler : HttpMessageHandler
{
    public static readonly Uri BaseAddress = new("https://carbon.test/");

    public static string FixtureJson { get; } =
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "generation-3days.json"));

    private readonly List<Uri> _requests = [];

    public IReadOnlyList<Uri> Requests
    {
        get
        {
            lock (_requests)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>Produces the response; replace to simulate failures or other payloads.</summary>
    public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } = _ => Json(FixtureJson);

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public void Fail(HttpStatusCode status = HttpStatusCode.InternalServerError) =>
        Respond = _ => new HttpResponseMessage(status);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (_requests)
        {
            _requests.Add(request.RequestUri!);
        }

        return Task.FromResult(Respond(request));
    }
}
