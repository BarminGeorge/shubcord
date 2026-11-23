using app.Application.Abstractions.Queries;
using Microsoft.AspNetCore.Mvc;

namespace app.WebAPI.Controllers;

[ApiController]
[Route("api/v1/me")]
public class MeController(IUserProfileQueries userProfiles) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetCurrent(CancellationToken cancellationToken)
    {
        var result = await userProfiles.GetCurrentAsync(cancellationToken);

        return ToOk(result, profile => new
        {
            profile.Id,
            profile.Issuer,
            profile.Subject,
            profile.DisplayName,
            profile.CreatedAt
        });
    }
}
