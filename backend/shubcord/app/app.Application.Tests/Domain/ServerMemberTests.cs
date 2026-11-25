using app.Domain.Errors;
using app.Domain.Events;
using app.Domain.Invites;
using app.Domain.Servers;
using NUnit.Framework;

namespace app.Application.Tests.Domain;

[TestFixture]
public class ServerMemberTests
{
    private readonly Guid serverId = Guid.NewGuid();
    private readonly Guid ownerId = Guid.NewGuid();
    private readonly Guid userId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void Join_WhenInviteExpired_ReturnsInviteExpired()
    {
        var invite = Invite.Create(Guid.NewGuid(), serverId, ownerId, "EXPIRED123", now.AddDays(-8));

        var result = ServerMember.Join(invite, userId, now);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.InviteExpired));
    }

    [Test]
    public void Join_WhenInviteValid_CreatesMemberAndRaisesMemberJoined()
    {
        var invite = Invite.Create(Guid.NewGuid(), serverId, ownerId, "VALID12345", now);

        var result = ServerMember.Join(invite, userId, now);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.ServerId, Is.EqualTo(serverId));
        Assert.That(result.Value.UserId, Is.EqualTo(userId));
        Assert.That(result.Value.JoinedAt, Is.EqualTo(now));

        var joined = result.Value.DomainEvents.OfType<MemberJoined>().Single();
        Assert.That(joined.InviteCode, Is.EqualTo("VALID12345"));
    }

    [Test]
    public void Leave_WhenOwner_ReturnsOwnerCannotLeaveWithoutEvent()
    {
        var server = Server.Create(serverId, ownerId, "Server", now);
        var ownerMembership = ServerMember.Create(serverId, ownerId, now);
        ownerMembership.ClearDomainEvents();

        var result = ownerMembership.Leave(server, now);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.OwnerCannotLeave));
        Assert.That(ownerMembership.DomainEvents, Is.Empty);
    }

    [Test]
    public void Leave_WhenRegularMember_RaisesMemberLeft()
    {
        var server = Server.Create(serverId, ownerId, "Server", now);
        var member = ServerMember.Create(serverId, userId, now);
        member.ClearDomainEvents();

        var result = member.Leave(server, now.AddMinutes(1));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(member.DomainEvents.Single(), Is.TypeOf<MemberLeft>());
    }
}
