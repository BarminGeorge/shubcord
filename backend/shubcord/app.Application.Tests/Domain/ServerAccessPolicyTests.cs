using app.Domain.Errors;
using app.Domain.Messages;
using app.Domain.Servers;
using NUnit.Framework;

namespace app.Application.Tests.Domain;

[TestFixture]
public class ServerAccessPolicyTests
{
    private readonly Guid _serverId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _ownerId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void EnsureMember_WhenMembershipMissing_ReturnsMembershipRequired()
    {
        var result = ServerAccessPolicy.EnsureMember(null, _serverId);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public void EnsureMember_WhenMembershipBelongsToAnotherServer_ReturnsMembershipRequired()
    {
        var membership = ServerMember.Create(Guid.NewGuid(), _userId, _now);

        var result = ServerAccessPolicy.EnsureMember(membership, _serverId);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
    }

    [Test]
    public void EnsureOwner_WhenCallerIsNotOwner_ReturnsOwnerRequired()
    {
        var server = Server.Create(_serverId, _ownerId, "Server", Guid.NewGuid(), _now).Server;

        var result = ServerAccessPolicy.EnsureOwner(server, _userId);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.OwnerRequired));
    }

    [Test]
    public void EnsureCanModifyMessage_WhenNotAuthor_ReturnsMessageNotAuthor()
    {
        var message = Message.Create(Guid.NewGuid(), _serverId, Guid.NewGuid(), _ownerId, "Hello", _now);
        var membership = ServerMember.Create(_serverId, _userId, _now);

        var result = ServerAccessPolicy.EnsureCanModifyMessage(message, membership);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageNotAuthor));
    }

    [Test]
    public void EnsureCanModifyMessage_WhenAuthorAndMember_ReturnsOk()
    {
        var message = Message.Create(Guid.NewGuid(), _serverId, Guid.NewGuid(), _userId, "Hello", _now);
        var membership = ServerMember.Create(_serverId, _userId, _now);

        var result = ServerAccessPolicy.EnsureCanModifyMessage(message, membership);

        Assert.That(result.IsSuccess, Is.True);
    }
}
