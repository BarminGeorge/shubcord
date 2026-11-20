using app.Domain.Errors;
using app.Domain.Events;
using app.Domain.Messages;
using NUnit.Framework;

namespace app.Application.Tests.Domain;

[TestFixture]
public class MessageTests
{
    private readonly Guid _id = Guid.NewGuid();
    private readonly Guid _serverId = Guid.NewGuid();
    private readonly Guid _channelId = Guid.NewGuid();
    private readonly Guid _authorId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void Create_RaisesMessageCreatedWithInitialRevision()
    {
        var message = Message.Create(_id, _serverId, _channelId, _authorId, "Hello", _now);

        Assert.That(message.Revision, Is.EqualTo(1));
        Assert.That(message.DomainEvents, Has.Count.EqualTo(1));
        Assert.That(message.DomainEvents.Single(), Is.TypeOf<MessageCreated>());
    }

    [Test]
    public void Edit_WhenRevisionDoesNotMatch_ReturnsVersionConflict()
    {
        var message = Message.Create(_id, _serverId, _channelId, _authorId, "Hello", _now);

        var result = message.Edit(2, "Edited", _now);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageVersionConflict));
        Assert.That(message.Body, Is.EqualTo("Hello"));
        Assert.That(message.Revision, Is.EqualTo(1));
    }

    [Test]
    public void Edit_WhenMessageDeleted_ReturnsMessageDeleted()
    {
        var message = Message.Create(_id, _serverId, _channelId, _authorId, "Hello", _now);
        message.Delete(1, _now);

        var result = message.Edit(2, "Edited", _now);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.MessageDeleted));
    }

    [Test]
    public void Edit_WhenBodyIsUnchanged_ReturnsOkWithoutNewEvent()
    {
        var message = Message.Create(_id, _serverId, _channelId, _authorId, "Hello", _now);

        var result = message.Edit(1, "Hello", _now.AddMinutes(1));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(message.Revision, Is.EqualTo(1));
        Assert.That(message.EditedAt, Is.Null);
        Assert.That(message.DomainEvents, Has.Count.EqualTo(1));
    }

    [Test]
    public void Edit_WhenValid_UpdatesMessageAndRaisesMessageEdited()
    {
        var message = Message.Create(_id, _serverId, _channelId, _authorId, "Hello", _now);

        var result = message.Edit(1, "Edited", _now.AddMinutes(1));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(message.Body, Is.EqualTo("Edited"));
        Assert.That(message.EditedAt, Is.EqualTo(_now.AddMinutes(1)));
        Assert.That(message.Revision, Is.EqualTo(2));
        Assert.That(message.DomainEvents.Last(), Is.TypeOf<MessageEdited>());
    }

    [Test]
    public void Delete_WhenValid_SoftDeletesAndRaisesMessageDeleted()
    {
        var message = Message.Create(_id, _serverId, _channelId, _authorId, "Hello", _now);

        var result = message.Delete(1, _now.AddMinutes(1));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(message.IsDeleted, Is.True);
        Assert.That(message.Body, Is.Null);
        Assert.That(message.DeletedAt, Is.EqualTo(_now.AddMinutes(1)));
        Assert.That(message.Revision, Is.EqualTo(2));

        var deleted = message.DomainEvents.Last() as MessageDeleted;
        Assert.That(deleted, Is.Not.Null);
    }

    [Test]
    public void Delete_WhenAlreadyDeletedWithDifferentRevision_ReturnsOkWithoutNewEvent()
    {
        var message = Message.Create(_id, _serverId, _channelId, _authorId, "Hello", _now);
        message.Delete(1, _now);

        var result = message.Delete(99, _now.AddMinutes(1));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(message.Revision, Is.EqualTo(2));
        Assert.That(message.DomainEvents, Has.Count.EqualTo(2));
    }

    [Test]
    public void Delete_WhenAlreadyDeletedWithSameRevision_ReturnsOkWithoutNewEvent()
    {
        var message = Message.Create(_id, _serverId, _channelId, _authorId, "Hello", _now);
        message.Delete(1, _now);

        var result = message.Delete(2, _now.AddMinutes(1));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(message.Revision, Is.EqualTo(2));
        Assert.That(message.DomainEvents, Has.Count.EqualTo(2));
    }
}
