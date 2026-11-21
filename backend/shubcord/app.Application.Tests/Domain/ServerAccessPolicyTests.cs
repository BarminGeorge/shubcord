using app.Domain.Errors;
using app.Domain.Messages;
using app.Domain.Servers;
using NUnit.Framework;

namespace app.Application.Tests.Domain;

[TestFixture]
public class ServerAccessPolicyTests
{
    private readonly Guid serverId = Guid.NewGuid();
    private readonly Guid userId = Guid.NewGuid();
    private readonly Guid ownerId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void EnsureMember_WhenMembershipMissing_ReturnsMembershipRequired()
    {
        var result = ServerAccessPolicy.EnsureMember(null, serverId);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public void EnsureMember_WhenMembershipBelongsToAnotherServer_ReturnsMembershipRequired()
    {
        var membership = ServerMember.Create(Guid.NewGuid(), userId, now);

        var result = ServerAccessPolicy.EnsureMember(membership, serverId);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public void EnsureMember_WhenMembershipMatchesServer_ReturnsOk()
    {
        var membership = ServerMember.Create(serverId, userId, now);

        var result = ServerAccessPolicy.EnsureMember(membership, serverId);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void EnsureOwner_WhenCallerIsNotOwner_ReturnsOwnerRequired()
    {
        var server = Server.Create(serverId, ownerId, "Server", now);

        var result = ServerAccessPolicy.EnsureOwner(server, userId);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.OwnerRequired));
    }

    [Test]
    public void EnsureOwner_WhenCallerIsOwner_ReturnsOk()
    {
        var server = Server.Create(serverId, ownerId, "Server", now);

        var result = ServerAccessPolicy.EnsureOwner(server, ownerId);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void EnsureCanModifyMessage_WhenNotMember_ReturnsMembershipRequired()
    {
        var message = Message.Create(Guid.NewGuid(), serverId, Guid.NewGuid(), userId, "Hello", now);

        var result = ServerAccessPolicy.EnsureCanModifyMessage(message, null);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public void EnsureCanModifyMessage_WhenNotAuthor_ReturnsMessageNotAuthor()
    {
        var message = Message.Create(Guid.NewGuid(), serverId, Guid.NewGuid(), ownerId, "Hello", now);
        var membership = ServerMember.Create(serverId, userId, now);

        var result = ServerAccessPolicy.EnsureCanModifyMessage(message, membership);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageNotAuthor));
    }

    [Test]
    public void EnsureCanModifyMessage_WhenAuthorAndMember_ReturnsOk()
    {
        var message = Message.Create(Guid.NewGuid(), serverId, Guid.NewGuid(), userId, "Hello", now);
        var membership = ServerMember.Create(serverId, userId, now);

        var result = ServerAccessPolicy.EnsureCanModifyMessage(message, membership);

        Assert.That(result.IsSuccess, Is.True);
    }
}
