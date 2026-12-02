using System.Net;
using System.Text.Json;
using realtime.Host.Health;

namespace realtime.Host.Integrations;

internal sealed class AppUserDirectory(
    IHttpClientFactory clients,
    IConfiguration configuration,
    RealtimeHealth health,
    ILogger<AppUserDirectory> logger)
{
    public async Task<Guid?> ResolveAsync(string issuer, string subject, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Post, "/internal/v1/users/resolve");
        request.Content = JsonContent.Create(new { iss = issuer, sub = subject });

        using var response = await SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();
        var result = await ReadPayloadAsync<ResolvedUser>(response.Content, cancellationToken);
        if (result is null || result.UserId == Guid.Empty)
            throw new JsonException("Internal app API returned an invalid user ID.");

        return result.UserId;
    }

    public async Task<bool> IsMemberAsync(Guid userId, Guid serverId, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, $"/internal/v1/servers/{serverId}/members/{userId}");
        using var response = await SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await ReadPayloadAsync<Membership>(response.Content, cancellationToken);
        return result?.IsMember ?? throw new JsonException("Internal app API returned an invalid membership.");
    }

    public async Task<Guid[]> GetServersAsync(Guid userId, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, $"/internal/v1/users/{userId}/servers");
        using var response = await SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await ReadPayloadAsync<UserServers>(response.Content, cancellationToken);
        return result?.ServerIds ?? throw new JsonException("Internal app API returned an invalid server list.");
    }

    public async Task<bool> ChannelExistsAsync(Guid serverId, Guid channelId, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, $"/internal/v1/servers/{serverId}/channels/{channelId}");
        using var response = await SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return false;
        response.EnsureSuccessStatusCode();
        var result = await ReadPayloadAsync<Channel>(response.Content, cancellationToken);
        if (result is null || result.ServerId != serverId || result.ChannelId != channelId)
            throw new JsonException("Internal app API returned an invalid channel.");
        return true;
    }

    public async Task CheckAsync(CancellationToken cancellationToken)
    {
        var observedFailure = health.AppAuthorizationFailure;
        using var request = CreateRequest(HttpMethod.Get, "/internal/v1/ready");
        using var response = await SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        if (response.StatusCode != HttpStatusCode.NoContent)
            throw new HttpRequestException("Internal app readiness must return HTTP 204.");
        health.ClearAppAuthorizationFailure(observedFailure);
    }

    public static bool IsUnavailable(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException or JsonException ||
        exception is OperationCanceledException && !cancellationToken.IsCancellationRequested;

    private static async Task<T?> ReadPayloadAsync<T>(HttpContent content, CancellationToken cancellationToken)
    {
        var mediaType = content.Headers.ContentType?.MediaType;
        if (mediaType is null || !(mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase) ||
            mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase)))
            throw new JsonException("Internal app API did not return JSON.");

        try
        {
            return await content.ReadFromJsonAsync<T>(cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException)
        {
            throw new JsonException("Internal app API returned an unreadable JSON response.", exception);
        }
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path)
    {
        var key = configuration["InternalApi:Key"];
        if (string.IsNullOrWhiteSpace(key))
            throw new HttpRequestException("Internal app API is unconfigured.");

        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-Internal-Api-Key", key);
        return request;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var client = clients.CreateClient(nameof(AppUserDirectory));
        if (client.BaseAddress is null)
            throw new HttpRequestException("Internal app API is unconfigured.");

        var response = await client.SendAsync(request, cancellationToken);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden &&
            health.MarkAppAuthorizationFailure())
        {
            logger.LogWarning("Internal app API rejected realtime authorization (HTTP {StatusCode}). Check the internal API key and configuration.",
                (int)response.StatusCode);
        }
        return response;
    }

    private sealed record ResolvedUser(Guid UserId);
    private sealed record Membership(bool? IsMember);
    private sealed record UserServers(Guid[] ServerIds);
    private sealed record Channel(Guid ChannelId, Guid ServerId);
}
