using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Commands;
using app.Application.Errors;
using app.Domain.Channels;
using app.Domain.Errors;
using FakeItEasy;
using FluentResults;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class ChannelCommandsTests
{
    private IChannelRepository channels = null!;
    private IAccessService access = null!;
    private ICurrentUserProfile currentUser = null!;
    private TimeProvider timeProvider = null!;
    private IUnitOfWork unitOfWork = null!;
    private ChannelCommands commands = null!;

    private readonly Guid userId = Guid.NewGuid();
    private readonly Guid serverId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        channels = A.Fake<IChannelRepository>();
        access = A.Fake<IAccessService>();
        currentUser = new StubCurrentUserProfile(userId);
        timeProvider = A.Fake<TimeProvider>();
        unitOfWork = A.Fake<IUnitOfWork>();

        A.CallTo(() => timeProvider.GetUtcNow()).Returns(now);
        A.CallTo(() => access.EnsureOwnerAsync(serverId, A<CancellationToken>._)).Returns(Result.Ok());

        commands = new ChannelCommands(channels, access, currentUser, timeProvider, unitOfWork);
    }

    [Test]
    public async Task CreateAsync_WhenCallerIsNotOwner_ReturnsOwnerRequired()
    {
        A.CallTo(() => access.EnsureOwnerAsync(serverId, A<CancellationToken>._))
            .Returns(Result.Fail(DomainErrors.OwnerRequired));

        var result = await commands.CreateAsync(serverId, "new-channel", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.OwnerRequired));
        A.CallTo(() => channels.Add(A<Channel>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task CreateAsync_WhenCurrentUserFails_ReturnsUserError()
    {
        var failingCommands = new ChannelCommands(
            channels,
            access,
            StubCurrentUserProfile.Failed(ApplicationErrors.UserProfileCreationConflict),
            timeProvider,
            unitOfWork);

        var result = await failingCommands.CreateAsync(serverId, "new-channel", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.UserProfileCreationConflict));
        A.CallTo(() => channels.Add(A<Channel>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task CreateAsync_WhenValid_TrimsNameCreatesAndSaves()
    {
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).Returns(Result.Ok());

        var result = await commands.CreateAsync(serverId, "  random  ", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Name, Is.EqualTo("random"));
        Assert.That(result.Value.ServerId, Is.EqualTo(serverId));
        Assert.That(result.Value.CreatedBy, Is.EqualTo(userId));
        A.CallTo(() => channels.Add(A<Channel>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task CreateAsync_WhenNameIsNull_NormalizesToEmptyString()
    {
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).Returns(Result.Ok());

        var result = await commands.CreateAsync(serverId, null!, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Name, Is.EqualTo(string.Empty));
    }

    [Test]
    public async Task CreateAsync_WhenUniqueIndexConflicts_ReturnsChannelNameTaken()
    {
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._))
            .Returns(Result.Fail(new PersistenceConflictError(PersistenceConstraint.ChannelName)));

        var result = await commands.CreateAsync(serverId, "random", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.ChannelNameTaken));
    }

    [Test]
    public async Task CreateAsync_WhenUnknownPersistenceConflictOccurs_ReturnsPersistenceConflict()
    {
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._))
            .Returns(Result.Fail(new PersistenceConflictError(PersistenceConstraint.Other)));

        var result = await commands.CreateAsync(serverId, "random", CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.PersistenceConflict));
    }
}
