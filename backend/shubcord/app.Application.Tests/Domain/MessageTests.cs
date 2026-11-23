using app.Domain.Errors;
using app.Domain.Events;
using app.Domain.Messages;
using NUnit.Framework;

namespace app.Application.Tests.Domain;

[TestFixture]
public class MessageTests
{
    private readonly Guid id = Guid.NewGuid();
    private readonly Guid serverId = Guid.NewGuid();
    private readonly Guid channelId = Guid.NewGuid();
    private readonly Guid authorId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void Create_RaisesMessageCreatedWithInitialRevision()
    {
        var message = Message.Create(id, serverId, channelId, authorId, "Hello", now);

        Assert.That(message.Revision, Is.EqualTo(1));
        Assert.That(message.IsDeleted, Is.False);
        Assert.That(message.DomainEvents, Has.Count.EqualTo(1));
        Assert.That(message.DomainEvents.Single(), Is.TypeOf<MessageCreated>());
    }

    [Test]
    public void Edit_WhenRevisionDoesNotMatch_ReturnsVersionConflict()
    {
        var message = Message.Create(id, serverId, channelId, authorId, "Hello", now);

        var result = message.Edit(2, "Edited", now);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageVersionConflict));
        Assert.That(message.Body, Is.EqualTo("Hello"));
        Assert.That(message.Revision, Is.EqualTo(1));
    }

    [Test]
    public void Edit_WhenMessageDeleted_ReturnsMessageDeleted()
    {
        var message = Message.Create(id, serverId, channelId, authorId, "Hello", now);
        message.Delete(1, now);

        var result = message.Edit(2, "Edited", now);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageDeleted));
    }

    [Test]
    public void Edit_WhenBodyIsUnchanged_ReturnsOkWithoutNewEvent()
    {
        var message = Message.Create(id, serverId, channelId, authorId, "Hello", now);

        var result = message.Edit(1, "Hello", now.AddMinutes(1));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(message.Revision, Is.EqualTo(1));
        Assert.That(message.EditedAt, Is.Null);
        Assert.That(message.DomainEvents, Has.Count.EqualTo(1));
    }

    [Test]
    public void Edit_WhenValid_UpdatesMessageAndRaisesMessageEdited()
    {
        var message = Message.Create(id, serverId, channelId, authorId, "Hello", now);

        var result = message.Edit(1, "Edited", now.AddMinutes(1));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(message.Body, Is.EqualTo("Edited"));
        Assert.That(message.EditedAt, Is.EqualTo(now.AddMinutes(1)));
        Assert.That(message.Revision, Is.EqualTo(2));
        Assert.That(message.DomainEvents.Last(), Is.TypeOf<MessageEdited>());
    }

    [Test]
    public void Delete_WhenRevisionDoesNotMatch_ReturnsVersionConflict()
    {
        var message = Message.Create(id, serverId, channelId, authorId, "Hello", now);

        var result = message.Delete(2, now.AddMinutes(1));

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageVersionConflict));
        Assert.That(message.IsDeleted, Is.False);
        Assert.That(message.Body, Is.EqualTo("Hello"));
        Assert.That(message.Revision, Is.EqualTo(1));
    }

    [Test]
    public void Delete_WhenValid_SoftDeletesAndRaisesMessageDeleted()
    {
        var message = Message.Create(id, serverId, channelId, authorId, "Hello", now);

        var result = message.Delete(1, now.AddMinutes(1));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(message.IsDeleted, Is.True);
        Assert.That(message.Body, Is.Null);
        Assert.That(message.DeletedAt, Is.EqualTo(now.AddMinutes(1)));
        Assert.That(message.Revision, Is.EqualTo(2));

        var deleted = message.DomainEvents.Last() as MessageDeleted;
        Assert.That(deleted, Is.Not.Null);
    }

    [Test]
    public void Delete_WhenAlreadyDeletedWithDifferentRevision_ReturnsOkWithoutNewEvent()
    {
        var message = Message.Create(id, serverId, channelId, authorId, "Hello", now);
        message.Delete(1, now);

        var result = message.Delete(99, now.AddMinutes(1));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(message.Revision, Is.EqualTo(2));
        Assert.That(message.DomainEvents, Has.Count.EqualTo(2));
    }

    [Test]
    public void Delete_WhenAlreadyDeletedWithSameRevision_ReturnsOkWithoutNewEvent()
    {
        var message = Message.Create(id, serverId, channelId, authorId, "Hello", now);
        message.Delete(1, now);

        var result = message.Delete(2, now.AddMinutes(1));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(message.Revision, Is.EqualTo(2));
        Assert.That(message.DomainEvents, Has.Count.EqualTo(2));
    }
}
