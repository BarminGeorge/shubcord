using System.Net;
using System.Text.Json;

namespace realtime.Host.Integrations;

internal sealed class AppUserDirectory(HttpClient client, IConfiguration configuration, ILogger<AppUserDirectory> logger)
{
    public async Task<UserResolution> ResolveAsync(string issuer, string subject, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Post, "/internal/v1/users/resolve");
        if (request is null)
            return new(UserResolutionStatus.Unavailable);

        request.Content = JsonContent.Create(new { iss = issuer, sub = subject });

        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return new(UserResolutionStatus.NotFound);

            if (!response.IsSuccessStatusCode)
                return new(UserResolutionStatus.Unavailable);

            var user = await ReadPayloadAsync<ResolvedUser>(response.Content, cancellationToken);
            return user is not null && user.UserId != Guid.Empty
                ? new(UserResolutionStatus.Found, user.UserId)
                : new(UserResolutionStatus.Unavailable);
        }
        catch (HttpRequestException)
        {
            return new(UserResolutionStatus.Unavailable);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(UserResolutionStatus.Unavailable);
        }
    }

    // Null means the membership could not be confirmed or denied.
    public async Task<bool?> IsMemberAsync(Guid userId, Guid serverId, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, $"/internal/v1/servers/{serverId}/members/{userId}");
        if (request is null)
            return null;

        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                logger.LogWarning("App rejected the realtime membership check with status {StatusCode}.", (int)response.StatusCode);

            if (!response.IsSuccessStatusCode)
                return null;

            var membership = await ReadPayloadAsync<Membership>(response.Content, cancellationToken);
            return membership?.IsMember;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    public async Task<Guid[]?> GetServersAsync(Guid userId, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, $"/internal/v1/users/{userId}/servers");
        if (request is null)
            return null;

        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                logger.LogWarning("App rejected the realtime presence load with status {StatusCode}.", (int)response.StatusCode);

            if (!response.IsSuccessStatusCode)
                return null;

            var result = await ReadPayloadAsync<UserServers>(response.Content, cancellationToken);
            return result?.ServerIds;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    public async Task<bool?> ChannelExistsAsync(Guid serverId, Guid channelId, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, $"/internal/v1/servers/{serverId}/channels/{channelId}");
        if (request is null)
            return null;

        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return false;
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                logger.LogWarning("App rejected the realtime channel check with status {StatusCode}.", (int)response.StatusCode);
            if (!response.IsSuccessStatusCode)
                return null;

            var result = await ReadPayloadAsync<Channel>(response.Content, cancellationToken);
            return result is not null && result.ServerId == serverId && result.ChannelId == channelId
                ? true
                : null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private HttpRequestMessage? CreateRequest(HttpMethod method, string path)
    {
        var key = configuration["InternalApi:Key"];
        if (client.BaseAddress is null || string.IsNullOrWhiteSpace(key))
            return null;

        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-Internal-Api-Key", key);
        return request;
    }

    private static async Task<T?> ReadPayloadAsync<T>(HttpContent content, CancellationToken cancellationToken) where T : class
    {
        try
        {
            return await content.ReadFromJsonAsync<T>(cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private sealed record ResolvedUser(Guid UserId);
    private sealed record Membership(bool? IsMember);
    private sealed record UserServers(Guid[]? ServerIds);
    private sealed record Channel(Guid ChannelId, Guid ServerId);
}

internal enum UserResolutionStatus
{
    Found,
    NotFound,
    Unavailable
}

internal readonly record struct UserResolution(UserResolutionStatus Status, Guid UserId = default);
