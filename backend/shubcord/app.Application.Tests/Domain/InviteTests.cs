using app.Domain.Errors;
using app.Domain.Events;
using app.Domain.Invites;
using NUnit.Framework;

namespace app.Application.Tests.Domain;

[TestFixture]
public class InviteTests
{
    private readonly Guid _id = Guid.NewGuid();
    private readonly Guid _serverId = Guid.NewGuid();
    private readonly Guid _createdBy = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void Create_SetsExpirationAndRaisesInviteCreated()
    {
        var invite = Invite.Create(_id, _serverId, _createdBy, "CODE123456", _now);

        Assert.That(invite.ExpiresAt, Is.EqualTo(_now.Add(Invite.Lifetime)));
        Assert.That(invite.DomainEvents.Single(), Is.TypeOf<InviteCreated>());
    }

    [Test]
    public void EnsureUsable_WhenBeforeExpiration_ReturnsOk()
    {
        var invite = Invite.Create(_id, _serverId, _createdBy, "CODE123456", _now);

        var result = invite.EnsureUsable(_now.AddDays(1));

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void EnsureUsable_WhenExpired_ReturnsInviteExpired()
    {
        var invite = Invite.Create(_id, _serverId, _createdBy, "CODE123456", _now);

        var result = invite.EnsureUsable(invite.ExpiresAt);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.InviteExpired));
    }
}
