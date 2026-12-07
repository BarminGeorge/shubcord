using app.Application.Contracts.Events;
using FakeItEasy;
using MassTransit;
using Microsoft.Extensions.Logging.Abstractions;
using worker.Application.Projections;
using worker.Infrastructure.Messaging;

namespace worker.Infrastructure.Tests;

[TestFixture]
public class ProjectionConsumerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task ServerCreated_DelegatesToProjection()
    {
        var consumer = CreateConsumer(out var store);
        var message = new ServerCreated(Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), "Server", Now);

        await consumer.Consume(Context(message));

        AssertProjected(store);
    }

    [Test]
    public async Task ChannelCreated_DelegatesToProjection()
    {
        var consumer = CreateConsumer(out var store);
        var message = new ChannelCreated(Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "general", Now);

        await consumer.Consume(Context(message));

        AssertProjected(store);
    }

    [Test]
    public async Task InviteCreated_DelegatesToProjection()
    {
        var consumer = CreateConsumer(out var store);
        var message = new InviteCreated(
            Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "code", Now, Now.AddDays(1));

        await consumer.Consume(Context(message));

        AssertProjected(store);
    }

    [Test]
    public async Task MemberJoined_DelegatesToProjection()
    {
        var consumer = CreateConsumer(out var store);
        var message = new MemberJoined(Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), "invite", Now);

        await consumer.Consume(Context(message));

        AssertProjected(store);
    }

    [Test]
    public async Task MemberLeft_DelegatesToProjection()
    {
        var consumer = CreateConsumer(out var store);
        var message = new MemberLeft(Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid());

        await consumer.Consume(Context(message));

        AssertProjected(store);
    }

    [Test]
    public async Task MessageCreated_DelegatesToProjection()
    {
        var consumer = CreateConsumer(out var store);
        var message = new MessageCreated(
            Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Hello", Now, null, null, 1);

        await consumer.Consume(Context(message));

        AssertProjected(store);
    }

    [Test]
    public async Task MessageEdited_DelegatesToProjection()
    {
        var consumer = CreateConsumer(out var store);
        var message = new MessageEdited(
            Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Edited", Now, Now, 2);

        await consumer.Consume(Context(message));

        AssertProjected(store);
    }

    [Test]
    public async Task MessageDeleted_DelegatesToProjection()
    {
        var consumer = CreateConsumer(out var store);
        var message = new MessageDeleted(
            Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Now, null, Now, 2);

        await consumer.Consume(Context(message));

        AssertProjected(store);
    }

    [TestCase(0)]
    [TestCase(2)]
    public void UnsupportedEventVersion_IsRejected(int eventVersion)
    {
        var consumer = CreateConsumer(out var store);
        var message = new ServerCreated(Guid.NewGuid(), eventVersion, Now, Guid.NewGuid(), Guid.NewGuid(), "Server", Now);

        Assert.ThrowsAsync<NotSupportedException>(async () => await consumer.Consume(Context(message)));
        A.CallTo(() => store.InTransactionAsync(A<Func<IProjectionWriter, Task>>._, A<CancellationToken>._))
            .MustNotHaveHappened();
    }

    [Test]
    public void EmptyEventId_IsRejected()
    {
        var consumer = CreateConsumer(out var store);
        var message = new ServerCreated(Guid.Empty, 1, Now, Guid.NewGuid(), Guid.NewGuid(), "Server", Now);

        Assert.ThrowsAsync<NotSupportedException>(async () => await consumer.Consume(Context(message)));
        A.CallTo(() => store.InTransactionAsync(A<Func<IProjectionWriter, Task>>._, A<CancellationToken>._))
            .MustNotHaveHappened();
    }

    [Test]
    public async Task CancellationToken_IsForwardedToProjection()
    {
        var consumer = CreateConsumer(out var store);
        using var cts = new CancellationTokenSource();
        var message = new ServerCreated(Guid.NewGuid(), 1, Now, Guid.NewGuid(), Guid.NewGuid(), "Server", Now);

        await consumer.Consume(Context(message, cts.Token));

        A.CallTo(() => store.InTransactionAsync(A<Func<IProjectionWriter, Task>>._, cts.Token))
            .MustHaveHappenedOnceExactly();
    }

    private static ProjectionConsumer CreateConsumer(out IProjectionStore store)
    {
        var fakeStore = A.Fake<IProjectionStore>();
        A.CallTo(() => fakeStore.InTransactionAsync(A<Func<IProjectionWriter, Task>>._, A<CancellationToken>._))
            .Returns(Task.CompletedTask);
        store = fakeStore;
        return new ProjectionConsumer(new UpdateReadModel(fakeStore), NullLogger<ProjectionConsumer>.Instance);
    }

    private static ConsumeContext<T> Context<T>(T message, CancellationToken ct = default) where T : class
    {
        var context = A.Fake<ConsumeContext<T>>();
        A.CallTo(() => context.Message).Returns(message);
        A.CallTo(() => context.CancellationToken).Returns(ct);
        return context;
    }

    private static void AssertProjected(IProjectionStore store) =>
        A.CallTo(() => store.InTransactionAsync(A<Func<IProjectionWriter, Task>>._, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
}
