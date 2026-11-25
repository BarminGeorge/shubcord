using app.Domain.Errors;
using app.Domain.Events;
using app.Domain.Invites;
using NUnit.Framework;

namespace app.Application.Tests.Domain;

[TestFixture]
public class InviteTests
{
    private readonly Guid id = Guid.NewGuid();
    private readonly Guid serverId = Guid.NewGuid();
    private readonly Guid createdBy = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void Create_SetsExpirationAndRaisesInviteCreated()
    {
        var invite = Invite.Create(id, serverId, createdBy, "CODE123456", now);

        Assert.That(invite.Id, Is.EqualTo(id));
        Assert.That(invite.ServerId, Is.EqualTo(serverId));
        Assert.That(invite.CreatedBy, Is.EqualTo(createdBy));
        Assert.That(invite.Code, Is.EqualTo("CODE123456"));
        Assert.That(invite.CreatedAt, Is.EqualTo(now));
        Assert.That(invite.ExpiresAt, Is.EqualTo(now.Add(Invite.Lifetime)));
        Assert.That(invite.DomainEvents.Single(), Is.TypeOf<InviteCreated>());
    }

    [Test]
    public void EnsureUsable_WhenBeforeExpiration_ReturnsOk()
    {
        var invite = Invite.Create(id, serverId, createdBy, "CODE123456", now);

        var result = invite.EnsureUsable(now.AddDays(1));

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void EnsureUsable_WhenExpired_ReturnsInviteExpired()
    {
        var invite = Invite.Create(id, serverId, createdBy, "CODE123456", now);

        var result = invite.EnsureUsable(invite.ExpiresAt);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.InviteExpired));
    }
}
