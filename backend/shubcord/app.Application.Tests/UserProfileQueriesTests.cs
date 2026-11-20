using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Application.Queries;
using app.Domain.Errors;
using FakeItEasy;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class UserProfileQueriesTests
{
    private IUserProfileReadRepository _profiles = null!;
    private ICurrentUser _currentUser = null!;
    private UserProfileQueries _queries = null!;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly DateTimeOffset _now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        _profiles = A.Fake<IUserProfileReadRepository>();
        _currentUser = A.Fake<ICurrentUser>();

        A.CallTo(() => _currentUser.UserId).Returns(_userId);

        _queries = new UserProfileQueries(_profiles, _currentUser);
    }

    [Test]
    public async Task GetCurrentAsync_WhenProfileNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => _profiles.GetByIdAsync(_userId, A<CancellationToken>._))
            .Returns((UserProfileRecord?)null);

        var result = await _queries.GetCurrentAsync(CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(DomainErrors.ResourceNotFound));
    }

    [Test]
    public async Task GetCurrentAsync_WhenProfileFound_ReturnsReadModel()
    {
        var profile = new UserProfileRecord(_userId, "https://idp", "sub-1", "Name", _now);
        A.CallTo(() => _profiles.GetByIdAsync(_userId, A<CancellationToken>._))
            .Returns(profile);

        var result = await _queries.GetCurrentAsync(CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.EqualTo(profile));
    }
}
