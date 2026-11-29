using System.Net;
using System.Text.Json;

namespace realtime.Host.Integrations;

internal sealed class AppUserDirectory(HttpClient client, IConfiguration configuration)
{
    public async Task<UserResolution> ResolveAsync(string issuer, string subject, CancellationToken cancellationToken)
    {
        var key = configuration["InternalApi:Key"];
        if (client.BaseAddress is null || string.IsNullOrWhiteSpace(key))
            return new(UserResolutionStatus.Unavailable);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/internal/v1/users/resolve");
        request.Headers.Add("X-Internal-Api-Key", key);
        request.Content = JsonContent.Create(new { iss = issuer, sub = subject });

        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return new(UserResolutionStatus.NotFound);

            return response.IsSuccessStatusCode
                ? await ReadUserAsync(response.Content, cancellationToken)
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

    public async Task<bool> IsMemberAsync(Guid userId, Guid serverId, CancellationToken cancellationToken)
    {
        var key = configuration["InternalApi:Key"];
        if (client.BaseAddress is null || string.IsNullOrWhiteSpace(key))
            throw new HttpRequestException("Internal app API is unconfigured.");

        using var request = new HttpRequestMessage(HttpMethod.Get, $"/internal/v1/servers/{serverId}/members/{userId}");
        request.Headers.Add("X-Internal-Api-Key", key);
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<Membership>(cancellationToken);
        return result?.IsMember ?? throw new JsonException("Internal app API returned an invalid membership.");
    }

    public static bool IsUnavailable(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException or JsonException ||
        exception is OperationCanceledException && !cancellationToken.IsCancellationRequested;

    private static async Task<UserResolution> ReadUserAsync(HttpContent content, CancellationToken cancellationToken)
    {
        try
        {
            var result = await content.ReadFromJsonAsync<ResolvedUser>(cancellationToken);
            return result is not null && result.UserId != Guid.Empty
                ? new(UserResolutionStatus.Found, result.UserId)
                : new(UserResolutionStatus.Unavailable);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return new(UserResolutionStatus.Unavailable);
        }
    }

    private sealed record ResolvedUser(Guid UserId);
    private sealed record Membership(bool? IsMember);
}

internal enum UserResolutionStatus
{
    Found,
    NotFound,
    Unavailable
}

internal readonly record struct UserResolution(UserResolutionStatus Status, Guid UserId = default);
