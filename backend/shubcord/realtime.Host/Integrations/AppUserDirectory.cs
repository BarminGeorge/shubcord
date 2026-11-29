using System.Net;
using System.Text.Json;

namespace realtime.Host.Integrations;

internal sealed class AppUserDirectory(HttpClient client, IConfiguration configuration)
{
    public async Task<Guid?> ResolveAsync(string issuer, string subject, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Post, "/internal/v1/users/resolve");
        request.Content = JsonContent.Create(new { iss = issuer, sub = subject });

        using var response = await client.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<ResolvedUser>(cancellationToken);
        if (result is null || result.UserId == Guid.Empty)
            throw new JsonException("Internal app API returned an invalid user ID.");

        return result.UserId;
    }

    public async Task<bool> IsMemberAsync(Guid userId, Guid serverId, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, $"/internal/v1/servers/{serverId}/members/{userId}");
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<Membership>(cancellationToken);
        return result?.IsMember ?? throw new JsonException("Internal app API returned an invalid membership.");
    }

    public async Task<Guid[]> GetServersAsync(Guid userId, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, $"/internal/v1/users/{userId}/servers");
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<UserServers>(cancellationToken);
        return result?.ServerIds ?? throw new JsonException("Internal app API returned an invalid server list.");
    }

    public static bool IsUnavailable(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException or JsonException ||
        exception is OperationCanceledException && !cancellationToken.IsCancellationRequested;

    private HttpRequestMessage CreateRequest(HttpMethod method, string path)
    {
        var key = configuration["InternalApi:Key"];
        if (client.BaseAddress is null || string.IsNullOrWhiteSpace(key))
            throw new HttpRequestException("Internal app API is unconfigured.");

        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-Internal-Api-Key", key);
        return request;
    }

    private sealed record ResolvedUser(Guid UserId);
    private sealed record Membership(bool? IsMember);
    private sealed record UserServers(Guid[] ServerIds);
}
