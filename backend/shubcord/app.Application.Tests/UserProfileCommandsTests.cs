using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Commands;
using app.Application.Errors;
using app.Domain.UserProfiles;
using FakeItEasy;
using FluentResults;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class UserProfileCommandsTests
{
    private IUserProfileRepository _profiles = null!;
    private TimeProvider _timeProvider = null!;
    private IUnitOfWork _unitOfWork = null!;
    private UserProfileCommands _commands = null!;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        _profiles = A.Fake<IUserProfileRepository>();
        _timeProvider = A.Fake<TimeProvider>();
        _unitOfWork = A.Fake<IUnitOfWork>();

        A.CallTo(() => _timeProvider.GetUtcNow()).Returns(_now);

        _commands = new UserProfileCommands(_profiles, _timeProvider, _unitOfWork);
    }

    [Test]
    public async Task GetOrCreateAsync_WhenProfileAlreadyExists_ReturnsExistingWithoutSaving()
    {
        var existing = UserProfile.Create(_userId, "https://idp", "sub-123", "George", _now);
        A.CallTo(() => _profiles.GetByIdentityAsync("https://idp", "sub-123", A<CancellationToken>._))
            .Returns(existing);

        var result = await _commands.GetOrCreateAsync(
            "https://idp",
            "sub-123",
            "George",
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.SameAs(existing));
        A.CallTo(() => _profiles.Add(A<UserProfile>._)).MustNotHaveHappened();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task GetOrCreateAsync_WhenDisplayNameChanged_UpdatesExistingProfile()
    {
        var existing = UserProfile.Create(_userId, "https://idp", "sub-123", "Old", _now);
        A.CallTo(() => _profiles.GetByIdentityAsync("https://idp", "sub-123", A<CancellationToken>._))
            .Returns(existing);
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).Returns(Result.Ok());

        var result = await _commands.GetOrCreateAsync(
            "https://idp",
            "sub-123",
            "New",
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(existing.DisplayName, Is.EqualTo("New"));
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task GetOrCreateAsync_WhenProfileDoesNotExist_CreatesAndSaves()
    {
        A.CallTo(() => _profiles.GetByIdentityAsync("https://idp", "sub-456", A<CancellationToken>._))
            .Returns((UserProfile?)null);
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).Returns(Result.Ok());

        var result = await _commands.GetOrCreateAsync(
            "https://idp",
            "sub-456",
            null,
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Issuer, Is.EqualTo("https://idp"));
        Assert.That(result.Value.Subject, Is.EqualTo("sub-456"));
        Assert.That(result.Value.DisplayName, Is.EqualTo(UserProfile.DefaultDisplayName));

        A.CallTo(() => _profiles.Add(A<UserProfile>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task GetOrCreateAsync_WhenConcurrentCreateWins_ReturnsCreationConflict()
    {
        A.CallTo(() => _profiles.GetByIdentityAsync("https://idp", "sub-789", A<CancellationToken>._))
            .Returns((UserProfile?)null);
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._))
            .Returns(Result.Fail(new PersistenceConflictError(PersistenceConstraint.UserProfileIdentity)));

        var result = await _commands.GetOrCreateAsync(
            "https://idp",
            "sub-789",
            "George",
            CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.UserProfileCreationConflict));
        A.CallTo(() => _profiles.Add(A<UserProfile>._)).MustHaveHappenedOnceExactly();
    }
}
