using app.Application.Abstractions;
using app.Application.Abstractions.Commands;
using app.Application.Errors;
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

    [TestCase(false, "https://idp", "sub-123")]
    [TestCase(true, "", "sub-123")]
    [TestCase(true, "https://idp", "")]
    public async Task GetUserIdAsync_WithoutAuthenticatedIdentity_FailsWithoutCreatingProfile(
        bool authenticated, string issuer, string subject)
    {
        A.CallTo(() => currentUser.IsAuthenticated).Returns(authenticated);
        A.CallTo(() => currentUser.Issuer).Returns(issuer);
        A.CallTo(() => currentUser.Subject).Returns(subject);

        var result = await service.GetUserIdAsync(CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors, Does.Contain(ApplicationErrors.AuthenticationRequired));
        A.CallTo(() => commands.GetOrCreateAsync(A<string>._, A<string>._, A<string?>._, A<CancellationToken>._))
            .MustNotHaveHappened();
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
