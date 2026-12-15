using System.ComponentModel.DataAnnotations;
using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Queries;
using app.Application.Models;
using IdempotentAPI.Filters;
using Microsoft.AspNetCore.Mvc;

namespace app.WebAPI.Controllers;

[ApiController]
[Route("api/v1/servers/{serverId:guid}/channels/{channelId:guid}/messages")]
public class MessagesController(
    IMessageCommands messageCommands,
    IMessageQueries messageQueries) : ApiControllerBase
{
    public record SendMessageBody([Required, MaxLength(4000)] string Body);

    public record EditMessageBody([Required, MaxLength(4000)] string Body, [Range(1, int.MaxValue)] int ExpectedRevision);

    [HttpGet]
    public async Task<IActionResult> GetHistory(
        Guid serverId,
        Guid channelId,
        [FromQuery] string? cursor,
        [FromQuery, Range(1, 100)] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var result = await messageQueries.GetHistoryAsync(
            serverId,
            channelId,
            cursor,
            limit,
            cancellationToken);

        return ToOk(result, page => new
        {
            items = page.Items.Select(ToMessage),
            nextCursor = page.NextCursor,
            hasMore = page.HasMore
        });
    }

    [HttpPost]
    [MessageKey, Idempotent(UseIdempotencyOption = true)]
    public async Task<IActionResult> Send(
        Guid serverId,
        Guid channelId,
        [FromBody] SendMessageBody request,
        CancellationToken cancellationToken)
    {
        var result = await messageCommands.SendAsync(
            serverId,
            channelId,
            request.Body,
            cancellationToken);

        return ToOk(result, SentMessage.From);
    }

    [HttpPatch("{messageId:guid}")]
    public async Task<IActionResult> Edit(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        [FromBody] EditMessageBody request,
        CancellationToken cancellationToken)
    {
        var result = await messageCommands.EditAsync(
            serverId,
            channelId,
            messageId,
            request.ExpectedRevision,
            request.Body,
            cancellationToken);

        return ToOk(result, message => new
        {
            message.Id,
            message.ServerId,
            message.ChannelId,
            message.AuthorId,
            message.Body,
            message.CreatedAt,
            message.EditedAt,
            message.Revision
        });
    }

    [HttpDelete("{messageId:guid}")]
    public async Task<IActionResult> Delete(
        Guid serverId,
        Guid channelId,
        Guid messageId,
        [FromQuery, Range(1, int.MaxValue)] int expectedRevision,
        CancellationToken cancellationToken)
    {
        var result = await messageCommands.DeleteAsync(
            serverId,
            channelId,
            messageId,
            expectedRevision,
            cancellationToken);

        return ToNoContent(result);
    }

    private static object ToMessage(ChannelMessageRecord message) => new
    {
        message.Id,
        message.ServerId,
        message.ChannelId,
        message.AuthorId,
        message.AuthorDisplayName,
        message.Body,
        message.CreatedAt,
        message.EditedAt,
        message.DeletedAt,
        message.Revision
    };
}
