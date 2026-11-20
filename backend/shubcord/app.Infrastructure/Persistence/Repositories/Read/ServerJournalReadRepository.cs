using System.Text.Json;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Application.Pagination;
using app.Infrastructure.Persistence.ReadModels;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.Repositories;

internal sealed class ServerJournalReadRepository(ReadModelDbContext dbContext)
    : IServerJournalReadRepository
{
    public async Task<IReadOnlyList<ServerJournalRecord>> GetByServerIdAsync(
        Guid serverId,
        CursorPageQuery page)
    {
        var events = await dbContext.ServerEvents
            .AsNoTracking()
            .Where(serverEvent => serverEvent.ServerId == serverId)
            .ApplyCursorPage(page, serverEvent => serverEvent.OccurredAt, serverEvent => serverEvent.EventId)
            .Select(serverEvent => new
            {
                serverEvent.EventId,
                serverEvent.ServerId,
                serverEvent.Type,
                serverEvent.ActorId,
                serverEvent.OccurredAt,
                serverEvent.ActorDisplayName,
                serverEvent.ChannelName,
                serverEvent.Payload
            })
            .ToListAsync(page.Token);

        return events
            .Select(serverEvent => new ServerJournalRecord(
                serverEvent.EventId,
                serverEvent.ServerId,
                serverEvent.Type,
                serverEvent.ActorId,
                serverEvent.OccurredAt,
                ParsePayload(serverEvent.Payload),
                serverEvent.ActorDisplayName,
                serverEvent.ChannelName))
            .ToArray();
    }

    private static JsonElement? ParsePayload(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
            return null;

        try
        {
            using var document = JsonDocument.Parse(payload);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
