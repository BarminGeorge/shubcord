using app.Application.Contracts.Events;
using worker.Application.Projections;
using worker.Application.State;

namespace worker.Application.Tests.Projections;

[TestFixture]
public class UpdateReadModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);

    private RecordingProjectionStore store = null!;
    private UpdateReadModel projections = null!;

    [SetUp]
    public void SetUp()
    {
        store = new RecordingProjectionStore();
        projections = new UpdateReadModel(store);
    }

    [Test]
    public async Task ServerCreated_ProjectsOwnerMembershipChannelAndJournal()
    {
        var eventId = Guid.NewGuid();
        var server = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var channel = Guid.NewGuid();
        var message = new ServerCreated(eventId, 1, Now, owner, server, "Server", Now)
        {
            DefaultChannelId = channel,
            ChannelName = "general",
            ActorDisplayName = "Owner"
        };

        await projections.ServerCreatedAsync(message, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(store.Transactions, Is.EqualTo(1));
            Assert.That(store.Writer.Memberships, Has.Count.EqualTo(1));
            Assert.That(store.Writer.FilledServerNames, Is.EqualTo(new[] { (server, "Server") }));
            Assert.That(store.Writer.Channels, Has.Count.EqualTo(1));
            Assert.That(store.Writer.Journal, Has.Count.EqualTo(1));
        });

        var membership = store.Writer.Memberships[0];
        Assert.Multiple(() =>
        {
            Assert.That(membership.ServerId, Is.EqualTo(server));
            Assert.That(membership.UserId, Is.EqualTo(owner));
            Assert.That(membership.ServerName, Is.EqualTo("Server"));
            Assert.That(membership.DisplayName, Is.EqualTo("Owner"));
            Assert.That(membership.IsOwner, Is.True);
            Assert.That(membership.IsMember, Is.True);
            Assert.That(membership.OccurredAt, Is.EqualTo(Now));
            Assert.That(membership.EventId, Is.EqualTo(eventId));
        });

        var projectedChannel = store.Writer.Channels[0];
        Assert.Multiple(() =>
        {
            Assert.That(projectedChannel.Id, Is.EqualTo(channel));
            Assert.That(projectedChannel.ServerId, Is.EqualTo(server));
            Assert.That(projectedChannel.Name, Is.EqualTo("general"));
            Assert.That(projectedChannel.CreatedAt, Is.EqualTo(Now));
        });

        var journal = store.Writer.Journal[0];
        Assert.Multiple(() =>
        {
            Assert.That(journal.EventId, Is.EqualTo(eventId));
            Assert.That(journal.Type, Is.EqualTo(JournalEventType.ServerCreated));
            Assert.That(journal.ActorId, Is.EqualTo(owner));
            Assert.That(journal.ActorDisplayName, Is.EqualTo("Owner"));
            Assert.That(journal.Payload, Is.EqualTo(new NameJournalPayload("Server")));
        });
    }

    [TestCase(null, null)]
    [TestCase("channel", null)]
    [TestCase(null, "general")]
    public async Task ServerCreated_CreatesDefaultChannelOnlyWhenComplete(string? channel, string? channelName)
    {
        var message = new ServerCreated(Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), "Server", Now)
        {
            DefaultChannelId = channel is null ? null : Guid.NewGuid(),
            ChannelName = channelName,
            ActorDisplayName = "Owner"
        };

        await projections.ServerCreatedAsync(message, CancellationToken.None);

        Assert.That(store.Writer.Channels, Is.Empty);
    }

    [Test]
    public async Task ChannelCreated_ProjectsChannelAndJournal()
    {
        var eventId = Guid.NewGuid();
        var channelId = Guid.NewGuid();
        var server = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var message = new ChannelCreated(eventId, 1, Now, actor, channelId, server, "general", Now)
        {
            ActorDisplayName = "Actor"
        };

        await projections.ChannelCreatedAsync(message, CancellationToken.None);

        var channel = store.Writer.Channels.Single();
        Assert.Multiple(() =>
        {
            Assert.That(channel.Id, Is.EqualTo(channelId));
            Assert.That(channel.ServerId, Is.EqualTo(server));
            Assert.That(channel.Name, Is.EqualTo("general"));
            Assert.That(channel.CreatedAt, Is.EqualTo(Now));
        });

        var journal = store.Writer.Journal.Single();
        Assert.Multiple(() =>
        {
            Assert.That(journal.Type, Is.EqualTo(JournalEventType.ChannelCreated));
            Assert.That(journal.ChannelId, Is.EqualTo(channelId));
            Assert.That(journal.ChannelName, Is.EqualTo("general"));
            Assert.That(journal.Payload, Is.EqualTo(new NameJournalPayload("general")));
        });
    }

    [Test]
    public async Task InviteCreated_ProjectsInviteAndJournal()
    {
        var eventId = Guid.NewGuid();
        var inviteId = Guid.NewGuid();
        var server = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var expiresAt = Now.AddDays(7);
        var message = new InviteCreated(eventId, 1, Now, actor, inviteId, server, "code", Now, expiresAt)
        {
            ActorDisplayName = "Actor"
        };

        await projections.InviteCreatedAsync(message, CancellationToken.None);

        var invite = store.Writer.Invites.Single();
        Assert.Multiple(() =>
        {
            Assert.That(invite.Id, Is.EqualTo(inviteId));
            Assert.That(invite.ServerId, Is.EqualTo(server));
            Assert.That(invite.CreatedBy, Is.EqualTo(actor));
            Assert.That(invite.CreatorDisplayName, Is.EqualTo("Actor"));
            Assert.That(invite.CreatedAt, Is.EqualTo(Now));
            Assert.That(invite.ExpiresAt, Is.EqualTo(expiresAt));
        });

        var journal = store.Writer.Journal.Single();
        Assert.Multiple(() =>
        {
            Assert.That(journal.Type, Is.EqualTo(JournalEventType.InviteCreated));
            Assert.That(journal.Payload, Is.EqualTo(new InviteJournalPayload("code", expiresAt)));
        });
    }

    [Test]
    public async Task MemberJoined_ProjectsMembershipAndJournalBeforeMutation()
    {
        var eventId = Guid.NewGuid();
        var server = Guid.NewGuid();
        var user = Guid.NewGuid();
        var joinedAt = Now.AddMinutes(1);
        var message = new MemberJoined(eventId, 1, Now, user, server, "invite", joinedAt)
        {
            ServerName = "Server",
            UserDisplayName = "User",
            ActorDisplayName = "Actor"
        };

        await projections.MemberJoinedAsync(message, CancellationToken.None);

        var membership = store.Writer.Memberships.Single();
        Assert.Multiple(() =>
        {
            Assert.That(membership.ServerId, Is.EqualTo(server));
            Assert.That(membership.UserId, Is.EqualTo(user));
            Assert.That(membership.ServerName, Is.EqualTo("Server"));
            Assert.That(membership.DisplayName, Is.EqualTo("User"));
            Assert.That(membership.IsOwner, Is.False);
            Assert.That(membership.IsMember, Is.True);
            Assert.That(membership.OccurredAt, Is.EqualTo(joinedAt));
            Assert.That(membership.EventId, Is.EqualTo(eventId));
        });

        var journal = store.Writer.Journal.Single();
        Assert.Multiple(() =>
        {
            Assert.That(journal.Type, Is.EqualTo(JournalEventType.MemberJoined));
            Assert.That(journal.ActorId, Is.EqualTo(user));
            Assert.That(journal.ActorDisplayName, Is.EqualTo("User"));
            Assert.That(journal.Payload, Is.EqualTo(new MemberJoinedJournalPayload("invite")));
            Assert.That(store.Writer.Operations, Is.EqualTo(new[]
            {
                nameof(IProjectionWriter.AppendJournalAsync),
                nameof(IProjectionWriter.GetMembershipStateForUpdateAsync),
                nameof(IProjectionWriter.RecordMembershipAsync)
            }));
        });
    }

    [Test]
    public async Task MemberJoined_FallsBackToActorDisplayName()
    {
        var message = new MemberJoined(Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), null, Now)
        {
            ActorDisplayName = "Actor"
        };

        await projections.MemberJoinedAsync(message, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(store.Writer.Memberships.Single().DisplayName, Is.EqualTo("Actor"));
            Assert.That(store.Writer.Memberships.Single().IsOwner, Is.True);
            Assert.That(store.Writer.Journal.Single().ActorDisplayName, Is.EqualTo("Actor"));
        });
    }

    [Test]
    public async Task MemberJoined_StaleEventStillWritesJournalWithoutChangingMembership()
    {
        var joinedAt = Now.AddMinutes(1);
        store.Writer.Membership = new MembershipState(Guid.NewGuid(), joinedAt.AddMinutes(1), true);
        var message = new MemberJoined(Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), "invite", joinedAt);

        await projections.MemberJoinedAsync(message, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(store.Writer.Memberships, Is.Empty);
            Assert.That(store.Writer.Journal, Has.Count.EqualTo(1));
            Assert.That(store.Writer.Operations, Is.EqualTo(new[]
            {
                nameof(IProjectionWriter.AppendJournalAsync),
                nameof(IProjectionWriter.GetMembershipStateForUpdateAsync)
            }));
        });
    }

    [Test]
    public async Task MemberJoined_DuplicateEventIsIgnored()
    {
        var eventId = Guid.NewGuid();
        store.Writer.Membership = new MembershipState(eventId, Now, true);
        var message = new MemberJoined(eventId, 1, Now, Guid.NewGuid(), Guid.NewGuid(), "invite", Now);

        await projections.MemberJoinedAsync(message, CancellationToken.None);

        Assert.That(store.Writer.Memberships, Is.Empty);
    }

    [Test]
    public async Task MemberLeft_AppendsJournalBeforeDeletingMembership()
    {
        var eventId = Guid.NewGuid();
        var server = Guid.NewGuid();
        var user = Guid.NewGuid();
        var message = new MemberLeft(eventId, 1, Now, user, server)
        {
            UserDisplayName = "User",
            ActorDisplayName = "Actor"
        };

        await projections.MemberLeftAsync(message, CancellationToken.None);

        var membership = store.Writer.Memberships.Single();
        Assert.Multiple(() =>
        {
            Assert.That(membership.ServerId, Is.EqualTo(server));
            Assert.That(membership.UserId, Is.EqualTo(user));
            Assert.That(membership.DisplayName, Is.EqualTo("User"));
            Assert.That(membership.IsOwner, Is.False);
            Assert.That(membership.IsMember, Is.False);
            Assert.That(membership.OccurredAt, Is.EqualTo(Now));
            Assert.That(membership.EventId, Is.EqualTo(eventId));
        });

        var journal = store.Writer.Journal.Single();
        Assert.Multiple(() =>
        {
            Assert.That(journal.Type, Is.EqualTo(JournalEventType.MemberLeft));
            Assert.That(journal.ActorDisplayName, Is.EqualTo("User"));
            Assert.That(journal.Payload, Is.EqualTo(new EmptyJournalPayload()));
            Assert.That(store.Writer.Operations, Is.EqualTo(new[]
            {
                nameof(IProjectionWriter.AppendJournalAsync),
                nameof(IProjectionWriter.GetMembershipStateForUpdateAsync),
                nameof(IProjectionWriter.RecordMembershipAsync)
            }));
        });
    }

    [Test]
    public async Task MemberLeft_StaleEventStillWritesJournal()
    {
        store.Writer.Membership = new MembershipState(Guid.NewGuid(), Now.AddMinutes(1), true);
        var message = new MemberLeft(Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid());

        await projections.MemberLeftAsync(message, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(store.Writer.Memberships, Is.Empty);
            Assert.That(store.Writer.Journal, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task MessageCreated_FirstActiveMessageChangesTotalAndActiveCounters()
    {
        var eventId = Guid.NewGuid();
        var message = new MessageCreated(
            eventId, 1, Now, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Hello", Now, null, null, 1)
        {
            AuthorDisplayName = "Author",
            ChannelName = "general"
        };

        await projections.MessageCreatedAsync(message, CancellationToken.None);

        var (projection, change) = store.Writer.Messages.Single();
        Assert.Multiple(() =>
        {
            Assert.That(change, Is.EqualTo(new CounterChange(1, 1)));
            Assert.That(projection.Body, Is.EqualTo("Hello"));
            Assert.That(projection.Revision, Is.EqualTo(1));
            Assert.That(projection.AuthorDisplayName, Is.EqualTo("Author"));
            Assert.That(store.Writer.Journal, Is.Empty);
            Assert.That(store.Writer.Operations, Is.EqualTo(new[]
            {
                nameof(IProjectionWriter.GetMessageStateForUpdateAsync),
                nameof(IProjectionWriter.RecordMessageAsync)
            }));
        });
    }

    [Test]
    public async Task MessageCreated_FirstDeletedMessageCountsOnlyTotal()
    {
        var message = new MessageCreated(
            Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Hello", Now, null, Now, 1)
        {
            AuthorDisplayName = "Author"
        };

        await projections.MessageCreatedAsync(message, CancellationToken.None);

        Assert.That(store.Writer.Messages.Single().Change, Is.EqualTo(new CounterChange(1, 0)));
    }

    [Test]
    public async Task MessageCreated_FallsBackToActorDisplayNameAndIgnoresDuplicates()
    {
        var message = new MessageCreated(
            Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Hello", Now, null, null, 1)
        {
            ActorDisplayName = "Actor"
        };
        store.Writer.Message = new MessageState(1, false);

        await projections.MessageCreatedAsync(message, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(store.Writer.Messages, Is.Empty);
            Assert.That(store.Writer.Journal, Is.Empty);
        });
    }

    [Test]
    public async Task MessageEdited_ProjectsBodyAndJournal()
    {
        var messageId = Guid.NewGuid();
        var channelId = Guid.NewGuid();
        var editedAt = Now.AddMinutes(1);
        var message = new MessageEdited(
            Guid.NewGuid(), 1, editedAt, Guid.NewGuid(), messageId, Guid.NewGuid(), channelId,
            "Edited", Now, editedAt, 2)
        {
            AuthorDisplayName = "Author",
            ChannelName = "general"
        };
        store.Writer.Message = new MessageState(1, false);

        await projections.MessageEditedAsync(message, CancellationToken.None);

        var (projection, change) = store.Writer.Messages.Single();
        Assert.Multiple(() =>
        {
            Assert.That(change, Is.EqualTo(new CounterChange(0, 0)));
            Assert.That(projection.Body, Is.EqualTo("Edited"));
            Assert.That(projection.EditedAt, Is.EqualTo(editedAt));
            Assert.That(projection.DeletedAt, Is.Null);
            Assert.That(projection.Revision, Is.EqualTo(2));
        });

        var journal = store.Writer.Journal.Single();
        Assert.Multiple(() =>
        {
            Assert.That(journal.Type, Is.EqualTo(JournalEventType.MessageEdited));
            Assert.That(journal.ChannelId, Is.EqualTo(channelId));
            Assert.That(journal.ChannelName, Is.EqualTo("general"));
            Assert.That(journal.ActorDisplayName, Is.EqualTo("Author"));
            Assert.That(journal.Payload, Is.EqualTo(new MessageRevisionJournalPayload(messageId, 2)));
        });
    }

    [Test]
    public async Task MessageEdited_StaleRevisionStillWritesJournal()
    {
        store.Writer.Message = new MessageState(2, false);
        var message = new MessageEdited(
            Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Edited", Now, Now, 2);

        await projections.MessageEditedAsync(message, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(store.Writer.Messages, Is.Empty);
            Assert.That(store.Writer.Journal, Has.Count.EqualTo(1));
            Assert.That(store.Writer.Operations, Is.EqualTo(new[]
            {
                nameof(IProjectionWriter.GetMessageStateForUpdateAsync),
                nameof(IProjectionWriter.AppendJournalAsync)
            }));
        });
    }

    [Test]
    public async Task MessageDeleted_FirstDeleteCountsTotalOnly()
    {
        var message = new MessageDeleted(
            Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Now, null, Now, 1);

        await projections.MessageDeletedAsync(message, CancellationToken.None);

        Assert.That(store.Writer.Messages.Single().Change, Is.EqualTo(new CounterChange(1, 0)));
    }

    [Test]
    public async Task MessageDeleted_DecrementsActiveCountAndWritesJournal()
    {
        var messageId = Guid.NewGuid();
        var deletedAt = Now.AddMinutes(1);
        var message = new MessageDeleted(
            Guid.NewGuid(), 1, deletedAt, Guid.NewGuid(), messageId, Guid.NewGuid(), Guid.NewGuid(),
            Now, null, deletedAt, 2)
        {
            AuthorDisplayName = "Author",
            ChannelName = "general"
        };
        store.Writer.Message = new MessageState(1, false);

        await projections.MessageDeletedAsync(message, CancellationToken.None);

        var (projection, change) = store.Writer.Messages.Single();
        Assert.Multiple(() =>
        {
            Assert.That(change, Is.EqualTo(new CounterChange(0, -1)));
            Assert.That(projection.Body, Is.Null);
            Assert.That(projection.DeletedAt, Is.EqualTo(deletedAt));
            Assert.That(projection.Revision, Is.EqualTo(2));
        });

        var journal = store.Writer.Journal.Single();
        Assert.Multiple(() =>
        {
            Assert.That(journal.Type, Is.EqualTo(JournalEventType.MessageDeleted));
            Assert.That(journal.Payload, Is.EqualTo(new MessageRevisionJournalPayload(messageId, 2)));
        });
    }

    [Test]
    public async Task MessageDeleted_RepeatedDeleteDoesNotDecrementActiveCountTwice()
    {
        store.Writer.Message = new MessageState(2, true);
        var message = new MessageDeleted(
            Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Now, null, Now, 3);

        await projections.MessageDeletedAsync(message, CancellationToken.None);

        Assert.That(store.Writer.Messages.Single().Change, Is.EqualTo(new CounterChange(0, 0)));
    }

    [Test]
    public async Task MessageDeleted_StaleRevisionStillWritesJournal()
    {
        store.Writer.Message = new MessageState(3, true);
        var message = new MessageDeleted(
            Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Now, null, Now, 2);

        await projections.MessageDeletedAsync(message, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(store.Writer.Messages, Is.Empty);
            Assert.That(store.Writer.Journal, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task EventsPassCancellationTokenToTheStore()
    {
        using var cts = new CancellationTokenSource();
        var message = new ServerCreated(Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), "Server", Now);

        await projections.ServerCreatedAsync(message, cts.Token);

        Assert.That(store.LastToken, Is.EqualTo(cts.Token));
    }
}
