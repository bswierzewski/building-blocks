using System.Net.Http.Headers;
using BuildingBlocks.Clerk.Options;
using Microsoft.Extensions.Options;

namespace BuildingBlocks.Clerk.Client.Handlers;

/// <summary>
/// Adds Clerk Backend API bearer authentication to every outgoing Clerk request.
/// </summary>
public sealed class ClerkAuthenticationHandler(IOptions<ClerkOptions> options) : DelegatingHandler
{
    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.SecretKey);

        return base.SendAsync(request, cancellationToken);
    }
}
