using app.Application.Abstractions;
using app.Application.Abstractions.Repositories;
using app.Application.Abstractions.Services;
using app.Application.Services;
using app.Domain.Errors;
using app.Domain.UserProfiles;
using FakeItEasy;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class UserProfileServiceTests
{
    private IUserProfileRepository _profiles = null!;
    private ICurrentUser _currentUser = null!;
    private TimeProvider _timeProvider = null!;
    private IUnitOfWork _unitOfWork = null!;
    private UserProfileService _service = null!;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        _profiles = A.Fake<IUserProfileRepository>();
        _currentUser = A.Fake<ICurrentUser>();
        _timeProvider = A.Fake<TimeProvider>();
        _unitOfWork = A.Fake<IUnitOfWork>();

        A.CallTo(() => _currentUser.UserId).Returns(_userId);
        A.CallTo(() => _timeProvider.GetUtcNow()).Returns(_now);

        _service = new UserProfileService(_profiles, _currentUser, _timeProvider, _unitOfWork);
    }

    [Test]
    public async Task GetCurrentAsync_WhenProfileNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => _profiles.GetByIdAsync(_userId, A<CancellationToken>._)).Returns((UserProfile?)null);

        var result = await _service.GetCurrentAsync(CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.ResourceNotFound));
    }

    [Test]
    public async Task GetOrCreateAsync_WhenProfileAlreadyExists_ReturnsExistingWithoutSaving()
    {
        var existing = UserProfile.Create(_userId, "https://idp", "sub-123", "George", _now);
        A.CallTo(() => _profiles.GetByIdentityAsync("https://idp", "sub-123", A<CancellationToken>._)).Returns(existing);

        var result = await _service.GetOrCreateAsync("https://idp", "sub-123", "George", CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.SameAs(existing));
        A.CallTo(() => _profiles.AddOrGetExistingAsync(A<UserProfile>._, A<CancellationToken>._)).MustNotHaveHappened();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Test]
    public async Task GetOrCreateAsync_WhenProfileDoesNotExist_CreatesAndSaves()
    {
        A.CallTo(() => _profiles.GetByIdentityAsync("https://idp", "sub-456", A<CancellationToken>._)).Returns((UserProfile?)null);
        A.CallTo(() => _profiles.AddOrGetExistingAsync(A<UserProfile>._, A<CancellationToken>._))
            .ReturnsLazily((UserProfile p, CancellationToken _) => p);

        var result = await _service.GetOrCreateAsync("https://idp", "sub-456", null, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Issuer, Is.EqualTo("https://idp"));
        Assert.That(result.Value.Subject, Is.EqualTo("sub-456"));
        Assert.That(result.Value.DisplayName, Is.EqualTo(UserProfile.DefaultDisplayName));

        A.CallTo(() => _profiles.AddOrGetExistingAsync(A<UserProfile>._, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _unitOfWork.SaveChangesAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }
}
