using System.ComponentModel.DataAnnotations;
using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Queries;
using app.Application.Models;
using Microsoft.AspNetCore.Mvc;

namespace app.WebAPI.Controllers;

[ApiController]
[Route("api/v1/servers")]
public class ServersController(
    IServerCommands serverCommands,
    IServerQueries serverQueries,
    IChannelQueries channelQueries) : ApiControllerBase
{
    public record CreateServerBody([Required, MaxLength(100)] string Name);

    [HttpGet]
    public async Task<IActionResult> GetMine(CancellationToken cancellationToken)
    {
        var result = await serverQueries.GetMineWithChannelsAsync(cancellationToken);

        return ToOk(result, servers => servers.Select(server => new
        {
            server.Id,
            server.Name,
            server.OwnerId,
            server.CreatedAt,
            server.JoinedAt,
            Channels = server.Channels.Select(channel => new { channel.Id, channel.Name })
        }));
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] CreateServerBody request,
        CancellationToken cancellationToken)
    {
        var result = await serverCommands.CreateAsync(request.Name, cancellationToken);
        if (result.IsFailed)
            return ToError(result);

        var server = result.Value;
        var channelsResult = await channelQueries.GetByServerIdAsync(server.Id, cancellationToken);
        var defaultChannel = channelsResult.IsSuccess
            ? channelsResult.Value.FirstOrDefault()
            : null;

        return Ok(new
        {
            server.Id,
            server.Name,
            server.OwnerId,
            server.CreatedAt,
            DefaultChannelId = defaultChannel?.Id,
            DefaultChannelName = defaultChannel?.Name
        });
    }

    [HttpGet("{serverId:guid}")]
    public async Task<IActionResult> GetById(Guid serverId, CancellationToken cancellationToken)
    {
        var result = await serverQueries.GetMineWithChannelsAsync(cancellationToken);
        if (result.IsFailed)
            return ToError(result);

        var server = result.Value.FirstOrDefault(item => item.Id == serverId);
        if (server is null)
            return NotFoundError();

        return Ok(new
        {
            server.Id,
            server.Name,
            server.OwnerId,
            server.CreatedAt,
            server.JoinedAt,
            Channels = server.Channels.Select(channel => new { channel.Id, channel.Name })
        });
    }

    [HttpGet("{serverId:guid}/members")]
    public async Task<IActionResult> GetMembers(Guid serverId, CancellationToken cancellationToken)
    {
        var result = await serverQueries.GetMembersAsync(serverId, cancellationToken);

        return ToOk(result, members => members.Select(member => new
        {
            member.ServerId,
            member.UserId,
            member.DisplayName,
            member.IsOwner,
            member.JoinedAt
        }));
    }

    [HttpDelete("{serverId:guid}/members/me")]
    public async Task<IActionResult> Leave(Guid serverId, CancellationToken cancellationToken)
    {
        var result = await serverCommands.LeaveAsync(serverId, cancellationToken);

        return ToNoContent(result);
    }

    [HttpGet("{serverId:guid}/journal")]
    public async Task<IActionResult> GetJournal(
        Guid serverId,
        [FromQuery] string? cursor,
        [FromQuery, Range(1, 100)] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var result = await serverQueries.GetJournalAsync(serverId, cursor, limit, cancellationToken);

        return ToOk(result, page => new
        {
            items = page.Items.Select(ToJournalItem),
            nextCursor = page.NextCursor,
            hasMore = page.HasMore
        });
    }

    private static object ToJournalItem(ServerJournalRecord entry) => new
    {
        entry.Id,
        entry.ServerId,
        Type = entry.Type.ToString(),
        entry.ActorId,
        entry.OccurredAt,
        entry.Payload,
        entry.ActorDisplayName,
        entry.ChannelName
    };
}
