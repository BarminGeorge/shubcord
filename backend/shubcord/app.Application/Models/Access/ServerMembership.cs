using app.Domain.Servers;

namespace app.Application.Models;

public sealed record ServerMembership(Server Server, ServerMember? Member);
