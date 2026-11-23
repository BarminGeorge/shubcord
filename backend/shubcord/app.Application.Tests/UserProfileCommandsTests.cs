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
    private IUserProfileRepository profiles = null!;
    private TimeProvider timeProvider = null!;
    private IUnitOfWork unitOfWork = null!;
    private UserProfileCommands commands = null!;

    private readonly Guid userId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        profiles = A.Fake<IUserProfileRepository>();
        timeProvider = A.Fake<TimeProvider>();
        unitOfWork = A.Fake<IUnitOfWork>();

        A.CallTo(() => timeProvider.GetUtcNow()).Returns(now);

        commands = new UserProfileCommands(profiles, timeProvider, unitOfWork);
    }

    [Test]
    public async Task GetOrCreateAsync_WhenProfileAlreadyExists_ReturnsExistingWithoutSaving()
    {
        var existing = UserProfile.Create(userId, "https://idp", "sub-123", "George", now);
        A.CallTo(() => profiles.GetByIdentityAsync("https://idp", "sub-123", A<CancellationToken>._))
            .Returns(existing);

        var result = await commands.GetOrCreateAsync(
            "https://idp",
            "sub-123",
            "George",
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.SameAs(existing));
        A.CallTo(() => profiles.Add(A<UserProfile>._)).MustNotHaveHappened();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task GetOrCreateAsync_WhenProfileExistsAndDisplayNameIsWhitespace_ReturnsExistingWithoutSaving()
    {
        var existing = UserProfile.Create(userId, "https://idp", "sub-123", "George", now);
        A.CallTo(() => profiles.GetByIdentityAsync("https://idp", "sub-123", A<CancellationToken>._))
            .Returns(existing);

        var result = await commands.GetOrCreateAsync(
            "  https://idp  ",
            "  sub-123  ",
            "   ",
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.SameAs(existing));
        Assert.That(existing.DisplayName, Is.EqualTo("George"));
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task GetOrCreateAsync_WhenDisplayNameChanged_UpdatesExistingProfile()
    {
        var existing = UserProfile.Create(userId, "https://idp", "sub-123", "Old", now);
        A.CallTo(() => profiles.GetByIdentityAsync("https://idp", "sub-123", A<CancellationToken>._))
            .Returns(existing);
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).Returns(Result.Ok());

        var result = await commands.GetOrCreateAsync(
            "https://idp",
            "sub-123",
            "  New  ",
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(existing.DisplayName, Is.EqualTo("New"));
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task GetOrCreateAsync_WhenProfileDoesNotExist_CreatesAndSaves()
    {
        A.CallTo(() => profiles.GetByIdentityAsync("https://idp", "sub-456", A<CancellationToken>._))
            .Returns((UserProfile?)null);
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).Returns(Result.Ok());

        var result = await commands.GetOrCreateAsync(
            "https://idp",
            "sub-456",
            null,
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Issuer, Is.EqualTo("https://idp"));
        Assert.That(result.Value.Subject, Is.EqualTo("sub-456"));
        Assert.That(result.Value.DisplayName, Is.EqualTo(UserProfile.DefaultDisplayName));

        A.CallTo(() => profiles.Add(A<UserProfile>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task GetOrCreateAsync_WhenIssuerAndSubjectAreNull_NormalizesToEmptyString()
    {
        A.CallTo(() => profiles.GetByIdentityAsync(string.Empty, string.Empty, A<CancellationToken>._))
            .Returns((UserProfile?)null);
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).Returns(Result.Ok());

        var result = await commands.GetOrCreateAsync(null!, null!, null, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Issuer, Is.EqualTo(string.Empty));
        Assert.That(result.Value.Subject, Is.EqualTo(string.Empty));
    }

    [Test]
    public async Task GetOrCreateAsync_WhenConcurrentCreateWins_ReturnsStoredProfile()
    {
        var winner = UserProfile.Create(Guid.NewGuid(), "https://idp", "sub-789", "George", now);
        A.CallTo(() => profiles.GetByIdentityAsync("https://idp", "sub-789", A<CancellationToken>._))
            .ReturnsNextFromSequence(null, winner);
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._))
            .Returns(Result.Fail(new PersistenceConflictError(PersistenceConstraint.UserProfileIdentity)));

        var result = await commands.GetOrCreateAsync(
            "https://idp",
            "sub-789",
            "George",
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.SameAs(winner));
        A.CallTo(() => profiles.Add(A<UserProfile>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task GetOrCreateAsync_WhenConcurrentCreateWinsButProfileIsMissing_ReturnsCreationConflict()
    {
        A.CallTo(() => profiles.GetByIdentityAsync("https://idp", "sub-790", A<CancellationToken>._))
            .Returns((UserProfile?)null);
        A.CallTo(() => unitOfWork.SaveChangesAsync(A<CancellationToken>._))
            .Returns(Result.Fail(new PersistenceConflictError(PersistenceConstraint.UserProfileIdentity)));

        var result = await commands.GetOrCreateAsync(
            "https://idp",
            "sub-790",
            "George",
            CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.UserProfileCreationConflict));
    }
}
