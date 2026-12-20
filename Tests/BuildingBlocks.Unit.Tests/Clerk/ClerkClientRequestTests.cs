using BuildingBlocks.Clerk.Client;
using Refit;
using Xunit;

namespace BuildingBlocks.Unit.Tests.Clerk;

/// <summary>
/// Clerk ignores a filter it does not know and returns every user, so the names of the query parameters matter.
/// </summary>
public sealed class ClerkClientRequestTests
{
    private readonly CapturingHandler _handler = new();
    private readonly IClerkHttpClient _client;

    public ClerkClientRequestTests()
    {
        _client = RestService.For<IClerkHttpClient>(new HttpClient(_handler) { BaseAddress = new Uri("https://api.clerk.com/") });
    }

    [Fact]
    public async Task Users_are_found_by_the_email_address_parameter_with_the_plus_sign_encoded()
    {
        await _client.GetUsersByEmailAsync("user_b+clerk_test@example.com", TestContext.Current.CancellationToken);

        Assert.Equal("?email_address=user_b%2Bclerk_test%40example.com", _handler.Query);
    }

    [Fact]
    public async Task Users_are_found_by_the_user_id_parameter_repeated_for_each_id()
    {
        await _client.GetUsersByIdsAsync(["user_1", "user_2"], 100, TestContext.Current.CancellationToken);

        Assert.Equal("?user_id=user_1&user_id=user_2&limit=100", _handler.Query);
    }

    /// <summary>Answers every request with an empty list and remembers the query string of the last one.</summary>
    private sealed class CapturingHandler : HttpMessageHandler
    {
        public string Query { get; private set; } = string.Empty;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Query = request.RequestUri!.Query;

            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("[]") });
        }
    }
}
