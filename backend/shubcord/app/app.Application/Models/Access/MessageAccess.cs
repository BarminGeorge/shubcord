using app.Domain.Messages;
using app.Domain.Servers;

namespace app.Application.Models;

public sealed record MessageAccess(Message? Message, ServerMember? Membership);
