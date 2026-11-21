using app.Application.Abstractions;
using app.Application.Abstractions.Repositories.Read;
using app.Application.Errors;
using app.Application.Models;
using app.Application.Queries;
using FakeItEasy;
using NUnit.Framework;

namespace app.Application.Tests;

[TestFixture]
public class UserProfileQueriesTests
{
    private IUserProfileReadRepository profiles = null!;
    private ICurrentUserProfile currentUser = null!;
    private UserProfileQueries queries = null!;

    private readonly Guid userId = Guid.NewGuid();
    private readonly DateTimeOffset now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        profiles = A.Fake<IUserProfileReadRepository>();
        currentUser = new StubCurrentUserProfile(userId);

        queries = new UserProfileQueries(profiles, currentUser);
    }

    [Test]
    public async Task GetCurrentAsync_WhenCurrentUserFails_ReturnsUserError()
    {
        var failingQueries = new UserProfileQueries(
            profiles,
            StubCurrentUserProfile.Failed(ApplicationErrors.UserProfileCreationConflict));

        var result = await failingQueries.GetCurrentAsync(CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.UserProfileCreationConflict));
    }

    [Test]
    public async Task GetCurrentAsync_WhenProfileNotFound_ReturnsResourceNotFound()
    {
        A.CallTo(() => profiles.GetByIdAsync(userId, A<CancellationToken>._))
            .Returns((UserProfileRecord?)null);

        var result = await queries.GetCurrentAsync(CancellationToken.None);

        Assert.That(result.IsFailed, Is.True);
        Assert.That(result.Errors[0], Is.EqualTo(ApplicationErrors.ResourceNotFound));
    }

    [Test]
    public async Task GetCurrentAsync_WhenProfileFound_ReturnsReadModel()
    {
        var profile = new UserProfileRecord(userId, "https://idp", "sub-1", "Name", now);
        A.CallTo(() => profiles.GetByIdAsync(userId, A<CancellationToken>._))
            .Returns(profile);

        var result = await queries.GetCurrentAsync(CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value, Is.EqualTo(profile));
    }
}
