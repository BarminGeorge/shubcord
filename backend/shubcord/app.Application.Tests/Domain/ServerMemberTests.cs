using app.Domain.Errors;
using app.Domain.Events;
using app.Domain.Invites;
using app.Domain.Servers;
using NUnit.Framework;

namespace app.Application.Tests.Domain;

[TestFixture]
public class ServerMemberTests
{
    private readonly Guid _serverId = Guid.NewGuid();
    private readonly Guid _ownerId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void Join_WhenInviteExpired_ReturnsInviteExpired()
    {
        var invite = Invite.Create(Guid.NewGuid(), _serverId, _ownerId, "EXPIRED123", _now.AddDays(-8));

        var result = ServerMember.Join(invite, _userId, _now);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.InviteExpired));
    }

    [Test]
    public void Join_WhenInviteValid_CreatesMemberAndRaisesMemberJoined()
    {
        var invite = Invite.Create(Guid.NewGuid(), _serverId, _ownerId, "VALID12345", _now);

        var result = ServerMember.Join(invite, _userId, _now);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.ServerId, Is.EqualTo(_serverId));
        Assert.That(result.Value.UserId, Is.EqualTo(_userId));
        Assert.That(result.Value.DomainEvents.Single(), Is.TypeOf<MemberJoined>());
    }

    [Test]
    public void Leave_WhenOwner_ReturnsOwnerCannotLeaveWithoutEvent()
    {
        var server = Server.Create(_serverId, _ownerId, "Server", Guid.NewGuid(), _now).Server;
        var ownerMembership = ServerMember.Create(_serverId, _ownerId, _now);
        ownerMembership.ClearDomainEvents();

        var result = ownerMembership.Leave(server, _now);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.OwnerCannotLeave));
        Assert.That(ownerMembership.DomainEvents, Is.Empty);
    }

    [Test]
    public void Leave_WhenRegularMember_RaisesMemberLeft()
    {
        var server = Server.Create(_serverId, _ownerId, "Server", Guid.NewGuid(), _now).Server;
        var member = ServerMember.Create(_serverId, _userId, _now);
        member.ClearDomainEvents();

        var result = member.Leave(server, _now.AddMinutes(1));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(member.DomainEvents.Single(), Is.TypeOf<MemberLeft>());
    }
}
