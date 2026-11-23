using System.Net;
using System.Text.Json;

namespace realtime.Host.Integrations;

internal sealed class AppUserDirectory(HttpClient client, IConfiguration configuration)
{
    public async Task<Guid?> ResolveAsync(string issuer, string subject, CancellationToken cancellationToken)
    {
        var key = configuration["InternalApi:Key"];
        if (client.BaseAddress is null || string.IsNullOrWhiteSpace(key))
            throw new HttpRequestException("Internal app API is unconfigured.");

        using var request = new HttpRequestMessage(HttpMethod.Post, "/internal/v1/users/resolve")
        {
            Content = JsonContent.Create(new { iss = issuer, sub = subject })
        };
        request.Headers.Add("X-Internal-Api-Key", key);

        using var response = await client.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<ResolvedUser>(cancellationToken);
        if (result is null || result.UserId == Guid.Empty)
            throw new JsonException("Internal app API returned an invalid user ID.");

        return result.UserId;
    }

    private sealed record ResolvedUser(Guid UserId);
}
