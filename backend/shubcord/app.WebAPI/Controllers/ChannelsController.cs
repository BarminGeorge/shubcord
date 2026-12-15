using System.ComponentModel.DataAnnotations;
using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Queries;
using Microsoft.AspNetCore.Mvc;

namespace app.WebAPI.Controllers;

[ApiController]
[Route("api/v1/servers/{serverId:guid}/channels")]
public class ChannelsController(
    IChannelCommands channelCommands,
    IChannelQueries channelQueries) : ApiControllerBase
{
    public record CreateChannelBody([Required, MaxLength(100)] string Name);

    [HttpGet]
    public async Task<IActionResult> GetByServer(Guid serverId, CancellationToken cancellationToken)
    {
        var result = await channelQueries.GetByServerIdAsync(serverId, cancellationToken);

        return ToOk(result);
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        Guid serverId,
        [FromBody] CreateChannelBody request,
        CancellationToken cancellationToken)
    {
        var result = await channelCommands.CreateAsync(serverId, request.Name, cancellationToken);

        return ToOk(result, channel => new
        {
            channel.Id,
            channel.ServerId,
            channel.Name,
            channel.CreatedBy,
            channel.CreatedAt
        });
    }
}
