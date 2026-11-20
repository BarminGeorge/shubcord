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
    private readonly Guid _userId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    private ICurrentUser _currentUser = null!;
    private IUserProfileCommands _commands = null!;
    private CurrentUserProfile _service = null!;

    [SetUp]
    public void SetUp()
    {
        _currentUser = A.Fake<ICurrentUser>();
        _commands = A.Fake<IUserProfileCommands>();
        A.CallTo(() => _currentUser.Issuer).Returns("https://idp");
        A.CallTo(() => _currentUser.Subject).Returns("sub-123");
        _service = new CurrentUserProfile(_currentUser, _commands);
    }

    [Test]
    public async Task GetUserIdAsync_ReturnsProfileIdAndCachesIt()
    {
        var profile = UserProfile.Create(_userId, "https://idp", "sub-123", null, _now);
        A.CallTo(() => _commands.GetOrCreateAsync(
                "https://idp", "sub-123", null, A<CancellationToken>._))
            .Returns(Result.Ok(profile));

        var first = await _service.GetUserIdAsync(CancellationToken.None);
        var second = await _service.GetUserIdAsync(CancellationToken.None);

        Assert.That(first.IsSuccess, Is.True);
        Assert.That(first.Value, Is.EqualTo(_userId));
        Assert.That(second.Value, Is.EqualTo(_userId));
        A.CallTo(() => _commands.GetOrCreateAsync(
                "https://idp", "sub-123", null, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task GetUserIdAsync_WhenProfileResolutionFails_DoesNotCacheFailure()
    {
        A.CallTo(() => _commands.GetOrCreateAsync(
                "https://idp", "sub-123", null, A<CancellationToken>._))
            .Returns(Result.Fail<UserProfile>(new Error("failed")));

        var first = await _service.GetUserIdAsync(CancellationToken.None);
        var second = await _service.GetUserIdAsync(CancellationToken.None);

        Assert.That(first.IsFailed, Is.True);
        Assert.That(second.IsFailed, Is.True);
        A.CallTo(() => _commands.GetOrCreateAsync(
                "https://idp", "sub-123", null, A<CancellationToken>._))
            .MustHaveHappenedTwiceExactly();
    }
}
