using System.ComponentModel.DataAnnotations;
using app.Application.Abstractions;
using app.Application.Errors;
using app.WebAPI.Services;
using FluentResults;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace app.WebAPI.Controllers;

[ApiController]
[ApiExplorerSettings(IgnoreApi = true)]
[Authorize(AuthenticationSchemes = InternalApiAuthenticationHandler.SchemeName)]
[Route("internal/v1")]
public sealed class InternalApiController(
    IUserDirectory users,
    IServerAccessQueries access,
    IChannelDirectory channels) : ControllerBase
{
    public sealed record ResolveUserRequest([Required] string Iss, [Required] string Sub);

    [HttpGet("ready")]
    public async Task<IActionResult> Ready(CancellationToken cancellationToken)
    {
        var result = await access.GetMemberStatusAsync(Guid.Empty, Guid.Empty, cancellationToken);
        return result.IsSuccess ? NoContent() : StatusCode(StatusCodes.Status503ServiceUnavailable);
    }

    [HttpPost("users/resolve")]
    public async Task<IActionResult> ResolveUser(ResolveUserRequest request, CancellationToken cancellationToken)
    {
        var result = await users.ResolveUserAsync(request.Iss, request.Sub, cancellationToken);
        return result.IsSuccess ? Ok(new { userId = result.Value }) : MapFailure(result);
    }

    [HttpGet("users/{userId:guid}/servers")]
    public async Task<IActionResult> GetUserServers(Guid userId, CancellationToken cancellationToken)
    {
        var result = await users.GetUserServersAsync(userId, cancellationToken);
        return result.IsSuccess ? Ok(new { serverIds = result.Value }) : MapFailure(result);
    }

    [HttpGet("servers/{serverId:guid}/members/{userId:guid}")]
    public async Task<IActionResult> GetMembership(Guid serverId, Guid userId, CancellationToken cancellationToken)
    {
        var result = await access.GetMemberStatusAsync(serverId, userId, cancellationToken);
        return result.IsSuccess ? Ok(new { result.Value.IsMember, result.Value.IsOwner }) : MapFailure(result);
    }

    [HttpGet("servers/{serverId:guid}/channels/{channelId:guid}")]
    public async Task<IActionResult> GetChannel(Guid serverId, Guid channelId, CancellationToken cancellationToken)
    {
        var result = await channels.GetChannelAsync(serverId, channelId, cancellationToken);
        return result.IsSuccess ? Ok(new { channelId = result.Value.Id, result.Value.ServerId }) : MapFailure(result);
    }

    private ObjectResult MapFailure<T>(Result<T> result)
    {
        var notFound = ApplicationErrors.ResourceNotFound;
        if (!result.Errors.Contains(notFound))
            return Problem(statusCode: StatusCodes.Status500InternalServerError);

        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status404NotFound,
            Detail = notFound.Message
        };
        problem.Extensions["code"] = notFound.Code;
        return NotFound(problem);
    }
}
