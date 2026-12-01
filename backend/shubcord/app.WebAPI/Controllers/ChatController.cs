using app.Application.Abstractions;
using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Queries;
using app.Domain.Errors;
using app.WebAPI.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace app.WebAPI.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme + "," + LocalChatAuthenticationHandler.SchemeName)]
[Route("api")]
public class ChatController(
    IServerCommands serverCommands,
    IServerQueries serverQueries,
    IChannelQueries channelQueries,
    IMessageCommands messageCommands,
    IMessageQueries messageQueries,
    ICurrentUserProfile currentUserProfile) : ControllerBase
{
    public record CreateServerRequest(string Name);

    public record SendMessageRequest(string Body, Guid? ChannelId = null);

    private async Task<IActionResult?> GetProfileErrorAsync(CancellationToken cancellationToken)
    {
        var profile = await currentUserProfile.GetUserIdAsync(cancellationToken);
        if (profile.IsSuccess)
            return null;

        var error = profile.Errors.OfType<DomainError>().FirstOrDefault();
        var status = error is null ? StatusCodes.Status500InternalServerError : DomainErrorStatus.For(error.Kind);
        return status == StatusCodes.Status500InternalServerError
            ? Problem(statusCode: status)
            : Problem(statusCode: status, detail: error?.Message);
    }

    [HttpPost("servers")]
    public async Task<IActionResult> CreateServer(
        [FromBody] CreateServerRequest request,
        CancellationToken cancellationToken)
    {
        if (await GetProfileErrorAsync(cancellationToken) is { } profileError)
            return profileError;

        var result = await serverCommands.CreateAsync(request.Name, cancellationToken);
        if (result.IsFailed)
        {
            return BadRequest(result.Errors);
        }

        var server = result.Value;
        var channelsResult = await channelQueries.GetByServerIdAsync(server.Id, cancellationToken);
        var defaultChannel = channelsResult.IsSuccess && channelsResult.Value.Count > 0
            ? channelsResult.Value[0]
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

    [HttpGet("servers")]
    public async Task<IActionResult> GetMyServers(CancellationToken cancellationToken)
    {
        var result = await serverQueries.GetMineWithChannelsAsync(cancellationToken);
        if (result.IsFailed)
        {
            return BadRequest(result.Errors);
        }

        return Ok(result.Value.Select(server => new
        {
            server.Id,
            server.Name,
            server.OwnerId,
            server.CreatedAt,
            Channels = server.Channels.Select(channel => new { channel.Id, channel.Name })
        }));
    }

    [HttpGet("servers/{serverId:guid}/messages")]
    public async Task<IActionResult> GetMessages(
        Guid serverId,
        [FromQuery] Guid? channelId,
        [FromQuery] string? cursor,
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var targetChannelId = channelId;
        if (!targetChannelId.HasValue || targetChannelId.Value == Guid.Empty)
        {
            var channelsResult = await channelQueries.GetByServerIdAsync(serverId, cancellationToken);
            if (channelsResult.IsFailed || channelsResult.Value.Count == 0)
            {
                return Ok(new { items = Array.Empty<object>(), nextCursor = (string?)null, hasMore = false });
            }
            targetChannelId = channelsResult.Value[0].Id;
        }

        var result = await messageQueries.GetHistoryAsync(
            serverId,
            targetChannelId.Value,
            cursor,
            limit,
            cancellationToken);

        if (result.IsFailed)
        {
            return BadRequest(result.Errors);
        }

        var messages = result.Value.Items.Select(m => new
        {
            m.Id,
            m.ServerId,
            m.ChannelId,
            m.AuthorId,
            m.Body,
            m.CreatedAt,
            m.Revision
        });

        return Ok(new
        {
            items = messages,
            nextCursor = result.Value.NextCursor,
            hasMore = result.Value.HasMore
        });
    }

    [HttpGet("servers/{serverId:guid}/channels")]
    public async Task<IActionResult> GetChannels(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var result = await channelQueries.GetByServerIdAsync(serverId, cancellationToken);
        if (result.IsFailed)
        {
            return BadRequest(result.Errors);
        }

        return Ok(result.Value);
    }

    [HttpPost("servers/{serverId:guid}/messages")]
    public async Task<IActionResult> SendServerMessage(
        Guid serverId,
        [FromBody] SendMessageRequest request,
        CancellationToken cancellationToken)
    {
        if (await GetProfileErrorAsync(cancellationToken) is { } profileError)
            return profileError;

        var channelId = request.ChannelId;
        if (!channelId.HasValue || channelId.Value == Guid.Empty)
        {
            var channelsResult = await channelQueries.GetByServerIdAsync(serverId, cancellationToken);
            if (channelsResult.IsFailed || channelsResult.Value.Count == 0)
            {
                return BadRequest("No channels found for server.");
            }

            channelId = channelsResult.Value[0].Id;
        }

        var result = await messageCommands.SendAsync(
            serverId,
            channelId.Value,
            request.Body,
            cancellationToken);

        if (result.IsFailed)
        {
            return BadRequest(result.Errors);
        }

        var msg = result.Value;
        return Ok(new
        {
            msg.Id,
            msg.ServerId,
            msg.ChannelId,
            msg.AuthorId,
            msg.Body,
            msg.CreatedAt,
            msg.Revision
        });
    }

    [HttpPost("servers/{serverId:guid}/channels/{channelId:guid}/messages")]
    public async Task<IActionResult> SendChannelMessage(
        Guid serverId,
        Guid channelId,
        [FromBody] SendMessageRequest request,
        CancellationToken cancellationToken)
    {
        if (await GetProfileErrorAsync(cancellationToken) is { } profileError)
            return profileError;

        var result = await messageCommands.SendAsync(
            serverId,
            channelId,
            request.Body,
            cancellationToken);

        if (result.IsFailed)
        {
            return BadRequest(result.Errors);
        }

        var msg = result.Value;
        return Ok(new
        {
            msg.Id,
            msg.ServerId,
            msg.ChannelId,
            msg.AuthorId,
            msg.Body,
            msg.CreatedAt,
            msg.Revision
        });
    }
}
