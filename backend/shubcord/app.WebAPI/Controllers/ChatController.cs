using app.Application.Abstractions;
using app.Application.Abstractions.Repositories;
using app.Application.Abstractions.Services;
using app.Domain.UserProfiles;
using Microsoft.AspNetCore.Mvc;

namespace app.WebAPI.Controllers;

[ApiController]
[Route("api")]
public class ChatController(
    IServerService serverService,
    IChannelService channelService,
    IMessageService messageService,
    ICurrentUser currentUser,
    IUserProfileRepository userProfileRepository,
    IUnitOfWork unitOfWork) : ControllerBase
{
    public record CreateServerRequest(string Name);

    public record SendMessageRequest(string Body, Guid? ChannelId = null);

    private async Task EnsureUserAsync(CancellationToken cancellationToken)
    {
        var existing = await userProfileRepository.GetByIdAsync(currentUser.UserId, cancellationToken);
        if (existing is null)
        {
            var profile = UserProfile.Create(
                currentUser.UserId,
                currentUser.Issuer,
                currentUser.Subject,
                "Пользователь",
                DateTimeOffset.UtcNow);

            await userProfileRepository.AddOrGetExistingAsync(profile, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    [HttpPost("servers")]
    public async Task<IActionResult> CreateServer(
        [FromBody] CreateServerRequest request,
        CancellationToken cancellationToken)
    {
        await EnsureUserAsync(cancellationToken);

        var result = await serverService.CreateAsync(request.Name, cancellationToken);
        if (result.IsFailed)
        {
            return BadRequest(result.Errors);
        }

        var server = result.Value;
        var channelsResult = await channelService.GetAsync(server.Id, cancellationToken);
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
        var result = await serverService.GetMineAsync(cancellationToken);
        if (result.IsFailed)
        {
            return BadRequest(result.Errors);
        }

        var list = new List<object>();
        foreach (var server in result.Value)
        {
            var channelsResult = await channelService.GetAsync(server.Id, cancellationToken);
            var channels = channelsResult.IsSuccess
                ? channelsResult.Value.Select(c => new { c.Id, c.Name }).ToList()
                : [];

            list.Add(new
            {
                server.Id,
                server.Name,
                server.OwnerId,
                server.CreatedAt,
                Channels = channels
            });
        }

        return Ok(list);
    }

    [HttpGet("servers/{serverId:guid}/messages")]
    public async Task<IActionResult> GetMessages(
        Guid serverId,
        [FromQuery] Guid? channelId,
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var targetChannelId = channelId;
        if (!targetChannelId.HasValue || targetChannelId.Value == Guid.Empty)
        {
            var channelsResult = await channelService.GetAsync(serverId, cancellationToken);
            if (channelsResult.IsFailed || channelsResult.Value.Count == 0)
            {
                return Ok(Array.Empty<object>());
            }
            targetChannelId = channelsResult.Value[0].Id;
        }

        var result = await messageService.GetHistoryAsync(
            serverId,
            targetChannelId.Value,
            null,
            limit,
            cancellationToken);

        if (result.IsFailed)
        {
            return BadRequest(result.Errors);
        }

        var messages = result.Value.Select(m => new
        {
            m.Id,
            m.ServerId,
            m.ChannelId,
            m.AuthorId,
            m.Body,
            m.CreatedAt,
            m.Revision
        });

        return Ok(messages);
    }

    [HttpGet("servers/{serverId:guid}/channels")]
    public async Task<IActionResult> GetChannels(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var result = await channelService.GetAsync(serverId, cancellationToken);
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
        await EnsureUserAsync(cancellationToken);

        var channelId = request.ChannelId;
        if (!channelId.HasValue || channelId.Value == Guid.Empty)
        {
            var channelsResult = await channelService.GetAsync(serverId, cancellationToken);
            if (channelsResult.IsFailed || channelsResult.Value.Count == 0)
            {
                return BadRequest("No channels found for server.");
            }

            channelId = channelsResult.Value[0].Id;
        }

        var result = await messageService.SendAsync(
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
        await EnsureUserAsync(cancellationToken);

        var result = await messageService.SendAsync(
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
