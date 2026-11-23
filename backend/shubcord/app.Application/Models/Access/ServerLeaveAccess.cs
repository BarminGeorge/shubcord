using app.Domain.Servers;

namespace app.Application.Models;

public sealed record ServerLeaveAccess(Server Server, ServerMember Member);
