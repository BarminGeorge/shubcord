using System.ComponentModel.DataAnnotations;
using app.Application.Abstractions.Commands;
using app.Application.Abstractions.Queries;
using Microsoft.AspNetCore.Mvc;

namespace app.WebAPI.Controllers;

[ApiController]
[Route("api/v1")]
public class InvitesController(
    IInviteCommands inviteCommands,
    IInviteQueries inviteQueries) : ApiControllerBase
{
    public record JoinInviteRequest([Required, MaxLength(255)] string Code);

    [HttpGet("servers/{serverId:guid}/invites")]
    public async Task<IActionResult> GetByServer(Guid serverId, CancellationToken cancellationToken)
    {
        var result = await inviteQueries.GetByServerIdAsync(serverId, cancellationToken);

        return ToOk(result, invites => invites.Select(invite => new
        {
            invite.Id,
            invite.ServerId,
            invite.CreatedBy,
            invite.CreatorDisplayName,
            invite.CreatedAt,
            invite.ExpiresAt
        }));
    }

    [HttpPost("servers/{serverId:guid}/invites")]
    public async Task<IActionResult> Create(Guid serverId, CancellationToken cancellationToken)
    {
        var result = await inviteCommands.CreateAsync(serverId, cancellationToken);

        return ToOk(result, invite => new
        {
            invite.Id,
            invite.ServerId,
            invite.CreatedBy,
            invite.Code,
            invite.CreatedAt,
            invite.ExpiresAt
        });
    }

    [HttpPost("invites/join")]
    public async Task<IActionResult> Join(
        [FromBody] JoinInviteRequest request,
        CancellationToken cancellationToken)
    {
        var result = await inviteCommands.JoinAsync(request.Code, cancellationToken);

        return ToOk(result, member => new
        {
            member.ServerId,
            member.UserId,
            member.JoinedAt
        });
    }
}
