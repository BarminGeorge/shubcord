using app.Application.Abstractions.Repositories.Read;
using app.Application.Abstractions.Repositories.Write;
using app.Application.Errors;
using app.Infrastructure.Configuration;
using app.Infrastructure.Messaging;
using app.Infrastructure.Persistence;
using app.Infrastructure.Persistence.ReadModels;
using FakeItEasy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NUnit.Framework;

namespace app.Infrastructure.Tests;

[TestFixture]
public class PersistenceExceptionTranslatorTests
{
    [TestCase(PersistenceExceptionTranslator.ChannelServerIdNameConstraint, PersistenceConstraint.ChannelName)]
    [TestCase(PersistenceExceptionTranslator.InviteCodeConstraint, PersistenceConstraint.InviteCode)]
    [TestCase(PersistenceExceptionTranslator.UserProfileIssuerSubjectConstraint, PersistenceConstraint.UserProfileIdentity)]
    [TestCase(PersistenceExceptionTranslator.ServerMemberPrimaryKeyConstraint, PersistenceConstraint.ServerMember)]
    public void Translate_UniqueViolation_MapsKnownConstraint(
        string constraintName,
        PersistenceConstraint expectedConstraint)
    {
        var postgresException = new PostgresException(
            "duplicate key",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.UniqueViolation,
            constraintName: constraintName);
        var exception = new DbUpdateException("save failed", postgresException);

        var error = PersistenceExceptionTranslator.Translate(exception) as PersistenceConflictError;

        Assert.That(error, Is.Not.Null);
        Assert.That(error!.Constraint, Is.EqualTo(expectedConstraint));
    }

    [TestCase("unknown_constraint")]
    [TestCase(null)]
    public void Translate_UniqueViolation_UnknownConstraintMapsToOther(string? constraintName)
    {
        var postgresException = new PostgresException(
            "duplicate key",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.UniqueViolation,
            constraintName: constraintName);
        var exception = new DbUpdateException("save failed", postgresException);

        var error = PersistenceExceptionTranslator.Translate(exception) as PersistenceConflictError;

        Assert.That(error, Is.Not.Null);
        Assert.That(error!.Constraint, Is.EqualTo(PersistenceConstraint.Other));
    }

    [Test]
    public void Translate_NonUniquePostgresViolation_ReturnsNull()
    {
        var postgresException = new PostgresException(
            "foreign key",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.ForeignKeyViolation);
        var exception = new DbUpdateException("save failed", postgresException);

        var error = PersistenceExceptionTranslator.Translate(exception);

        Assert.That(error, Is.Null);
    }

    [Test]
    public void Translate_ConcurrencyConflict_MapsError()
    {
        var exception = new DbUpdateConcurrencyException("save failed");

        var error = PersistenceExceptionTranslator.Translate(exception);

        Assert.That(error, Is.TypeOf<ConcurrencyConflictError>());
    }

    [Test]
    public void Translate_UnknownException_ReturnsNull()
    {
        var error = PersistenceExceptionTranslator.Translate(
            new InvalidOperationException("unexpected"));

        Assert.That(error, Is.Null);
    }

    [Test]
    public void RabbitMqOptions_FromConfiguration_ParsesValuesAndAppliesDefaults()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RabbitMq:Host"] = "localhost",
                ["RabbitMq:Username"] = "guest",
                ["RabbitMq:Password"] = "guest"
            })
            .Build();

        var options = RabbitMqOptions.FromConfiguration(config);

        Assert.That(options.Host, Is.EqualTo("localhost"));
        Assert.That(options.Username, Is.EqualTo("guest"));
        Assert.That(options.Password, Is.EqualTo("guest"));
        Assert.That(options.Port, Is.EqualTo(5672));
        Assert.That(options.VirtualHost, Is.EqualTo("/"));
    }

    [Test]
    public void RabbitMqOptions_FromConfiguration_ParsesExplicitPortAndVirtualHost()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RabbitMq:Host"] = "broker",
                ["RabbitMq:Username"] = "user",
                ["RabbitMq:Password"] = "pass",
                ["RabbitMq:Port"] = "5673",
                ["RabbitMq:VirtualHost"] = "/chat"
            })
            .Build();

        var options = RabbitMqOptions.FromConfiguration(config);

        Assert.That(options.Port, Is.EqualTo(5673));
        Assert.That(options.VirtualHost, Is.EqualTo("/chat"));
    }

    [Test]
    public void RabbitMqOptions_FromConfiguration_WhenRequiredKeyMissing_ThrowsInvalidOperationException()
    {
        var config = new ConfigurationBuilder().Build();

        Assert.That(
            () => RabbitMqOptions.FromConfiguration(config),
            Throws.TypeOf<InvalidOperationException>());
    }

    [Test]
    public void RabbitMqOptions_FromConfiguration_WhenPortIsInvalid_ThrowsInvalidOperationException()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RabbitMq:Host"] = "broker",
                ["RabbitMq:Username"] = "user",
                ["RabbitMq:Password"] = "pass",
                ["RabbitMq:Port"] = "invalid"
            })
            .Build();

        Assert.That(
            () => RabbitMqOptions.FromConfiguration(config),
            Throws.TypeOf<InvalidOperationException>());
    }

    [Test]
    public void AddInfrastructure_WhenConnectionStringMissing_ThrowsInvalidOperationException()
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder().Build();

        Assert.That(
            () => services.AddInfrastructure(config),
            Throws.TypeOf<InvalidOperationException>());
    }

    [Test]
    public async Task AddInfrastructure_WhenConfigured_RegistersContextsAndRepositories()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = AppDbContextFactory.DefaultDesignTimeConnectionString,
                ["RabbitMq:Host"] = "localhost",
                ["RabbitMq:Username"] = "guest",
                ["RabbitMq:Password"] = "guest"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddInfrastructure(config);

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        Assert.That(sp.GetService<AppDbContext>(), Is.Not.Null);
        Assert.That(sp.GetService<ReadModelDbContext>(), Is.Not.Null);
        Assert.That(sp.GetService<IUnitOfWork>(), Is.Not.Null);
        Assert.That(sp.GetService<IServerRepository>(), Is.Not.Null);
        Assert.That(sp.GetService<IServerMemberRepository>(), Is.Not.Null);
        Assert.That(sp.GetService<IChannelRepository>(), Is.Not.Null);
        Assert.That(sp.GetService<IMessageRepository>(), Is.Not.Null);
        Assert.That(sp.GetService<IInviteRepository>(), Is.Not.Null);
        Assert.That(sp.GetService<IUserProfileRepository>(), Is.Not.Null);
        Assert.That(sp.GetService<IUserProfileReadRepository>(), Is.Not.Null);
        Assert.That(sp.GetService<IUserServerReadRepository>(), Is.Not.Null);
        Assert.That(sp.GetService<IServerMemberReadRepository>(), Is.Not.Null);
        Assert.That(sp.GetService<IServerChannelReadRepository>(), Is.Not.Null);
        Assert.That(sp.GetService<IChannelMessageReadRepository>(), Is.Not.Null);
        Assert.That(sp.GetService<IServerInviteReadRepository>(), Is.Not.Null);
        Assert.That(sp.GetService<IServerJournalReadRepository>(), Is.Not.Null);
        Assert.That(sp.GetService<RabbitMqOptions>(), Is.Not.Null);
    }

    [Test]
    public void DesignTimeDbContextFactories_CreateContexts()
    {
        using var appDbContext = new AppDbContextFactory().CreateDbContext([]);
        using var readModelDbContext = new ReadModelDbContextFactory().CreateDbContext([]);

        Assert.That(appDbContext, Is.Not.Null);
        Assert.That(readModelDbContext, Is.Not.Null);
    }

    [Test]
    public async Task ReadModelMigrationHostedService_WhenNotDevelopment_SkipsMigration()
    {
        var scopeFactory = A.Fake<IServiceScopeFactory>();
        var environment = A.Fake<IHostEnvironment>();
        var logger = NullLogger<ReadModelMigrationHostedService>.Instance;
        A.CallTo(() => environment.EnvironmentName).Returns(Environments.Production);

        var hostedService = new ReadModelMigrationHostedService(scopeFactory, environment, logger);

        await hostedService.StartAsync(CancellationToken.None);
        await hostedService.StopAsync(CancellationToken.None);

        A.CallTo(() => scopeFactory.CreateScope()).MustNotHaveHappened();
    }

    [Test]
    public async Task ReadModelMigrationHostedService_WhenMigrationFails_CatchesException()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        var scopeFactory = services.GetRequiredService<IServiceScopeFactory>();
        var environment = A.Fake<IHostEnvironment>();
        var logger = NullLogger<ReadModelMigrationHostedService>.Instance;
        A.CallTo(() => environment.EnvironmentName).Returns(Environments.Development);

        var hostedService = new ReadModelMigrationHostedService(scopeFactory, environment, logger);

        Assert.DoesNotThrowAsync(() => hostedService.StartAsync(CancellationToken.None));
    }
}
