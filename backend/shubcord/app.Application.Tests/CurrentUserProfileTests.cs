using app.Application.Abstractions;
using app.Application.Abstractions.Commands;
using app.Application.Services;
using app.Domain.UserProfiles;
using FakeItEasy;
using FluentResults;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class CurrentUserProfileTests
{
    private readonly Guid userId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    private ICurrentUser currentUser = null!;
    private IUserProfileCommands commands = null!;
    private CurrentUserProfile service = null!;

    [SetUp]
    public void SetUp()
    {
        currentUser = A.Fake<ICurrentUser>();
        commands = A.Fake<IUserProfileCommands>();
        A.CallTo(() => currentUser.IsAuthenticated).Returns(true);
        A.CallTo(() => currentUser.Issuer).Returns("https://idp");
        A.CallTo(() => currentUser.Subject).Returns("sub-123");
        A.CallTo(() => currentUser.DisplayName).Returns(null);
        service = new CurrentUserProfile(currentUser, commands);
    }

    [TestCase(null)]
    [TestCase("Alice")]
    public async Task GetUserIdAsync_PassesDisplayNameAndCachesProfileId(string? displayName)
    {
        A.CallTo(() => currentUser.DisplayName).Returns(displayName);
        var profile = UserProfile.Create(userId, "https://idp", "sub-123", displayName, now);
        A.CallTo(() => commands.GetOrCreateAsync(
                "https://idp", "sub-123", displayName, A<CancellationToken>._))
            .Returns(Result.Ok(profile));

        var first = await service.GetUserIdAsync(CancellationToken.None);
        var second = await service.GetUserIdAsync(CancellationToken.None);

        Assert.That(first.IsSuccess, Is.True);
        Assert.That(first.Value, Is.EqualTo(userId));
        Assert.That(second.Value, Is.EqualTo(userId));
        A.CallTo(() => commands.GetOrCreateAsync(
                "https://idp", "sub-123", displayName, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task GetUserIdAsync_WhenNotAuthenticated_UsesLocalUserIdAsSubject()
    {
        var firstUserId = Guid.NewGuid();
        var secondUserId = Guid.NewGuid();
        var firstUser = A.Fake<ICurrentUser>();
        var secondUser = A.Fake<ICurrentUser>();

        A.CallTo(() => firstUser.IsAuthenticated).Returns(false);
        A.CallTo(() => firstUser.Issuer).Returns("local");
        A.CallTo(() => firstUser.UserId).Returns(firstUserId);
        A.CallTo(() => firstUser.DisplayName).Returns(null);
        A.CallTo(() => secondUser.IsAuthenticated).Returns(false);
        A.CallTo(() => secondUser.Issuer).Returns("local");
        A.CallTo(() => secondUser.UserId).Returns(secondUserId);
        A.CallTo(() => secondUser.DisplayName).Returns(null);

        var firstProfile = UserProfile.Create(Guid.NewGuid(), "local", firstUserId.ToString(), null, now);
        var secondProfile = UserProfile.Create(Guid.NewGuid(), "local", secondUserId.ToString(), null, now);
        A.CallTo(() => commands.GetOrCreateAsync("local", firstUserId.ToString(), null, A<CancellationToken>._))
            .Returns(Result.Ok(firstProfile));
        A.CallTo(() => commands.GetOrCreateAsync("local", secondUserId.ToString(), null, A<CancellationToken>._))
            .Returns(Result.Ok(secondProfile));

        var first = await new CurrentUserProfile(firstUser, commands).GetUserIdAsync(CancellationToken.None);
        var second = await new CurrentUserProfile(secondUser, commands).GetUserIdAsync(CancellationToken.None);

        Assert.That(first.Value, Is.EqualTo(firstProfile.Id));
        Assert.That(second.Value, Is.EqualTo(secondProfile.Id));
        Assert.That(first.Value, Is.Not.EqualTo(second.Value));
    }

    [Test]
    public async Task GetUserIdAsync_WhenProfileResolutionFails_DoesNotCacheFailure()
    {
        A.CallTo(() => commands.GetOrCreateAsync(
                "https://idp", "sub-123", null, A<CancellationToken>._))
            .Returns(Result.Fail<UserProfile>(new Error("failed")));

        var first = await service.GetUserIdAsync(CancellationToken.None);
        var second = await service.GetUserIdAsync(CancellationToken.None);

        Assert.That(first.IsFailed, Is.True);
        Assert.That(second.IsFailed, Is.True);
        A.CallTo(() => commands.GetOrCreateAsync(
                "https://idp", "sub-123", null, A<CancellationToken>._))
            .MustHaveHappenedTwiceExactly();
    }
}
