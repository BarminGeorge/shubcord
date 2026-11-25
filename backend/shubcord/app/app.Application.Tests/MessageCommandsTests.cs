using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Commands;
using app.Application.Errors;
using app.Domain.Errors;
using app.Domain.Messages;
using FakeItEasy;
using FluentResults;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class MessageCommandsTests
{
    private IMessageRepository messages = null!;
    private IAccessService access = null!;
    private ICurrentUserProfile currentUser = null!;
    private TimeProvider timeProvider = null!;
    private IUnitOfWork unitOfWork = null!;
    private MessageCommands commands = null!;

    private readonly Guid userId = Guid.NewGuid();
    private readonly Guid serverId = Guid.NewGuid();
    private readonly Guid channelId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        messages = A.Fake<IMessageRepository>();
        access = A.Fake<IAccessService>();
        currentUser = new StubCurrentUserProfile(userId);
        timeProvider = A.Fake<TimeProvider>();
        unitOfWork = A.Fake<IUnitOfWork>();

        A.CallTo(() => timeProvider.GetUtcNow()).Returns(now);

        commands = new MessageCommands(
            messages,
            access,
            currentUser,
            timeProvider,
            unitOfWork);
    }

    [Test]
    public async Task SendAsync_WhenChannelNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => access.EnsureChannelMemberAsync(serverId, channelId, A<CancellationToken>._))
            .Returns(Result.Fail(ApplicationErrors.ResourceNotFound));

        var result = await commands.SendAsync(serverId, channelId, "Hello", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.ResourceNotFound));
        A.CallTo(() => messages.Add(A<Message>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task SendAsync_WhenUserIsNotMember_ReturnsMembershipRequired()
    {
        A.CallTo(() => access.EnsureChannelMemberAsync(serverId, channelId, A<CancellationToken>._))
            .Returns(Result.Fail(DomainErrors.MembershipRequired));

        var result = await commands.SendAsync(serverId, channelId, "Hello", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MembershipRequired));
        A.CallTo(() => messages.Add(A<Message>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task SendAsync_WhenCurrentUserFails_ReturnsUserError()
    {
        A.CallTo(() => access.EnsureChannelMemberAsync(serverId, channelId, A<CancellationToken>._))
            .Returns(Result.Ok());

        var failingCommands = new MessageCommands(
            messages,
            access,
            StubCurrentUserProfile.Failed(ApplicationErrors.UserProfileCreationConflict),
            timeProvider,
            unitOfWork);

        var result = await failingCommands.SendAsync(serverId, channelId, "Hello", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.UserProfileCreationConflict));
        A.CallTo(() => messages.Add(A<Message>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task SendAsync_WhenMember_TrimsBodyCreatesAndSaves()
    {
        A.CallTo(() => access.EnsureChannelMemberAsync(serverId, channelId, A<CancellationToken>._))
            .Returns(Result.Ok());
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).Returns(Result.Ok());

        var result = await commands.SendAsync(serverId, channelId, " Hello ", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Body, Is.EqualTo("Hello"));
        Assert.That(result.Value.AuthorId, Is.EqualTo(userId));
        A.CallTo(() => messages.Add(A<Message>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task SendAsync_WhenBodyIsNull_NormalizesToEmptyString()
    {
        A.CallTo(() => access.EnsureChannelMemberAsync(serverId, channelId, A<CancellationToken>._))
            .Returns(Result.Ok());
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).Returns(Result.Ok());

        var result = await commands.SendAsync(serverId, channelId, null!, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Body, Is.EqualTo(string.Empty));
    }

    [Test]
    public async Task EditAsync_WhenMessageNotFound_ReturnsResourceNotFound()
    {
        var messageId = Guid.NewGuid();
        A.CallTo(() => access.GetMessageForModificationAsync(
                serverId, channelId, messageId, A<CancellationToken>._))
            .Returns(Result.Fail<Message>(ApplicationErrors.ResourceNotFound));

        var result = await commands.EditAsync(
            serverId,
            channelId,
            messageId,
            1,
            "Edited",
            CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.ResourceNotFound));
    }

    [Test]
    public async Task EditAsync_WhenRevisionDoesNotMatch_ReturnsVersionConflictWithoutUpdatingRepository()
    {
        var message = Message.Create(Guid.NewGuid(), serverId, channelId, userId, "Hello", now);
        A.CallTo(() => access.GetMessageForModificationAsync(
                serverId, channelId, message.Id, A<CancellationToken>._))
            .Returns(Result.Ok(message));

        var result = await commands.EditAsync(
            serverId,
            channelId,
            message.Id,
            expectedRevision: 99,
            "Edited",
            CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageVersionConflict));
        A.CallTo(() => messages.Update(A<Message>._, A<int>._)).MustNotHaveHappened();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task EditAsync_WhenCallerIsAuthorAndMember_UpdatesAndSaves()
    {
        var message = Message.Create(
            Guid.NewGuid(),
            serverId,
            channelId,
            userId,
            "Hello",
            now);

        A.CallTo(() => access.GetMessageForModificationAsync(
                serverId, channelId, message.Id, A<CancellationToken>._))
            .Returns(Result.Ok(message));
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._))
            .Returns(Result.Ok());

        var result = await commands.EditAsync(
            serverId,
            channelId,
            message.Id,
            1,
            "  Edited  ",
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Body, Is.EqualTo("Edited"));
        A.CallTo(() => messages.Update(message, 1)).MustHaveHappenedOnceExactly();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task EditAsync_WhenBodyIsNull_NormalizesToEmptyString()
    {
        var message = Message.Create(Guid.NewGuid(), serverId, channelId, userId, "Hello", now);

        A.CallTo(() => access.GetMessageForModificationAsync(
                serverId, channelId, message.Id, A<CancellationToken>._))
            .Returns(Result.Ok(message));
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._))
            .Returns(Result.Ok());

        var result = await commands.EditAsync(
            serverId,
            channelId,
            message.Id,
            1,
            null!,
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Body, Is.EqualTo(string.Empty));
    }

    [Test]
    public async Task EditAsync_WhenSaveConflicts_ReturnsVersionConflict()
    {
        var message = Message.Create(Guid.NewGuid(), serverId, channelId, userId, "Hello", now);

        A.CallTo(() => access.GetMessageForModificationAsync(
                serverId, channelId, message.Id, A<CancellationToken>._))
            .Returns(Result.Ok(message));
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._))
            .Returns(Result.Fail(new ConcurrencyConflictError()));

        var result = await commands.EditAsync(
            serverId,
            channelId,
            message.Id,
            1,
            "Edited",
            CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageVersionConflict));
    }

    [Test]
    public async Task EditAsync_WhenBodyIsUnchanged_DoesNotUpdateOrSave()
    {
        var message = Message.Create(Guid.NewGuid(), serverId, channelId, userId, "Hello", now);

        A.CallTo(() => access.GetMessageForModificationAsync(
                serverId, channelId, message.Id, A<CancellationToken>._))
            .Returns(Result.Ok(message));

        var result = await commands.EditAsync(
            serverId,
            channelId,
            message.Id,
            1,
            "Hello",
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Revision, Is.EqualTo(1));
        A.CallTo(() => messages.Update(A<Message>._, A<int>._)).MustNotHaveHappened();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task DeleteAsync_WhenAccessFails_ReturnsAccessError()
    {
        var messageId = Guid.NewGuid();
        A.CallTo(() => access.GetMessageForModificationAsync(
                serverId, channelId, messageId, A<CancellationToken>._))
            .Returns(Result.Fail<Message>(DomainErrors.MessageNotAuthor));

        var result = await commands.DeleteAsync(
            serverId,
            channelId,
            messageId,
            1,
            CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageNotAuthor));
        A.CallTo(() => messages.Update(A<Message>._, A<int>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task DeleteAsync_WhenRevisionDoesNotMatch_ReturnsVersionConflictWithoutUpdatingRepository()
    {
        var message = Message.Create(Guid.NewGuid(), serverId, channelId, userId, "Hello", now);
        A.CallTo(() => access.GetMessageForModificationAsync(
                serverId, channelId, message.Id, A<CancellationToken>._))
            .Returns(Result.Ok(message));

        var result = await commands.DeleteAsync(
            serverId,
            channelId,
            message.Id,
            expectedRevision: 99,
            CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageVersionConflict));
        A.CallTo(() => messages.Update(A<Message>._, A<int>._)).MustNotHaveHappened();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task DeleteAsync_WhenAuthorAndMember_DeletesAndSaves()
    {
        var message = Message.Create(Guid.NewGuid(), serverId, channelId, userId, "Hello", now);

        A.CallTo(() => access.GetMessageForModificationAsync(
                serverId, channelId, message.Id, A<CancellationToken>._))
            .Returns(Result.Ok(message));
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._))
            .Returns(Result.Ok());

        var result = await commands.DeleteAsync(
            serverId,
            channelId,
            message.Id,
            1,
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(message.IsDeleted, Is.True);
        A.CallTo(() => messages.Update(message, 1)).MustHaveHappenedOnceExactly();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task DeleteAsync_WhenSaveConflicts_ReturnsVersionConflict()
    {
        var message = Message.Create(Guid.NewGuid(), serverId, channelId, userId, "Hello", now);

        A.CallTo(() => access.GetMessageForModificationAsync(
                serverId, channelId, message.Id, A<CancellationToken>._))
            .Returns(Result.Ok(message));
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._))
            .Returns(Result.Fail(new ConcurrencyConflictError()));

        var result = await commands.DeleteAsync(
            serverId,
            channelId,
            message.Id,
            1,
            CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageVersionConflict));
    }

    [Test]
    public async Task DeleteAsync_WhenAlreadyDeleted_DoesNotUpdateOrSave()
    {
        var message = Message.Create(Guid.NewGuid(), serverId, channelId, userId, "Hello", now);
        message.Delete(1, now);

        A.CallTo(() => access.GetMessageForModificationAsync(
                serverId, channelId, message.Id, A<CancellationToken>._))
            .Returns(Result.Ok(message));

        var result = await commands.DeleteAsync(
            serverId,
            channelId,
            message.Id,
            1,
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(message.Revision, Is.EqualTo(2));
        A.CallTo(() => messages.Update(A<Message>._, A<int>._)).MustNotHaveHappened();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustNotHaveHappened();
    }
}
