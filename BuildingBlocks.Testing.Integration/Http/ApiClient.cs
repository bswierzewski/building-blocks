using System.Net;
using Alba;

namespace BuildingBlocks.Testing.Integration.Http;

/// <summary>
/// Calls the API as one user (or as nobody). Every call checks the status, so a test says only what it is about.
/// </summary>
public class ApiClient(IAlbaHost host, string? token)
{
    /// <summary>GET that answers 200; returns the body.</summary>
    public async Task<T> GetAsync<T>(string url)
        => await (await GetAsync(url)).ReadAsJsonAsync<T>();

    public Task<IScenarioResult> GetAsync(string url, HttpStatusCode expected = HttpStatusCode.OK)
        => SendAsync(s => s.Get.Url(url), expected);

    /// <summary>POST that answers 201; returns the body.</summary>
    public async Task<T> PostAsync<T>(string url, object body)
        => await (await PostAsync(url, body, HttpStatusCode.Created)).ReadAsJsonAsync<T>();

    public Task<IScenarioResult> PostAsync(string url, object body, HttpStatusCode expected = HttpStatusCode.NoContent)
        => SendAsync(s => s.Post.Json(body).ToUrl(url), expected);

    public Task<IScenarioResult> PutAsync(string url, object body, HttpStatusCode expected = HttpStatusCode.NoContent)
        => SendAsync(s => s.Put.Json(body).ToUrl(url), expected);

    public Task<IScenarioResult> DeleteAsync(string url, HttpStatusCode expected = HttpStatusCode.NoContent)
        => SendAsync(s => s.Delete.Url(url), expected);

    /// <summary>Any request, for the tests of headers, of the connection or of an answer whose status may vary.</summary>
    public Task<IScenarioResult> ScenarioAsync(Action<Scenario> configure)
        => host.Scenario(scenario =>
        {
            if (token is not null)
                scenario.WithBearerToken(token);

            configure(scenario);
        });

    private Task<IScenarioResult> SendAsync(Action<Scenario> request, HttpStatusCode expected)
        => ScenarioAsync(scenario =>
        {
            request(scenario);
            scenario.StatusCodeShouldBe(expected);
        });
}
