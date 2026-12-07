using app.Application.Abstractions.Repositories.Read;
using app.Application.Models;
using app.Application.Pagination;
using app.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using worker.Infrastructure;

namespace worker.Infrastructure.Tests;

[TestFixture]
public class ReadModelCompatibilityTests
{
    [Test]
    public async Task AppRepositories_ReadSchemaCreatedAndSeededByWorker()
    {
        var connectionString = await PostgresDatabases.CreateAsync("read_model_compat");
        var configuration = TestConfiguration.Create(connectionString);

        var owner = Guid.NewGuid();
        var server = Guid.NewGuid();
        var channel = Guid.NewGuid();
        var createdAt = new DateTimeOffset(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);

        await using var app = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
        await using (var migrationScope = app.CreateAsyncScope())
            await migrationScope.ServiceProvider.MigrateDatabasesAsync(CancellationToken.None);

        await PostgresDatabases.ExecuteAsync(connectionString, $"""
            INSERT INTO public.user_profile (id, issuer, subject, display_name, created_at)
            VALUES ('{owner}', 'issuer', 'subject', 'Owner', '{createdAt:O}');
            INSERT INTO public.server (id, owner_id, name, created_at)
            VALUES ('{server}', '{owner}', 'Server', '{createdAt:O}');
            INSERT INTO public.channel (id, server_id, name, created_by, created_at)
            VALUES ('{channel}', '{server}', 'general', '{owner}', '{createdAt:O}');
            INSERT INTO public.message (id, server_id, channel_id, author_id, body, created_at, revision)
            VALUES ('{Guid.NewGuid()}', '{server}', '{channel}', '{owner}', 'one', '{createdAt:O}', 1);
            INSERT INTO public.message (id, server_id, channel_id, author_id, body, created_at, deleted_at, revision)
            VALUES ('{Guid.NewGuid()}', '{server}', '{channel}', '{owner}', 'two', '{createdAt:O}', '{createdAt.AddMinutes(1):O}', 2);
            """);

        await using var worker = new ServiceCollection().AddWorker(configuration).BuildServiceProvider();
        await worker.MigrateReadModelAsync(CancellationToken.None);

        var journalEvent = Guid.NewGuid();
        await PostgresDatabases.ExecuteAsync(connectionString, $"""
            INSERT INTO read_model.server_journal_entry
                (event_id, server_id, occurred_at, type, actor_id, actor_display_name, channel_id, channel_name, payload)
            VALUES
                ('{journalEvent}', '{server}', '{createdAt:O}', 'server_created', '{owner}', 'Owner', '{channel}', 'general', jsonb_build_object('name', 'Server'));
            """);

        await using var readScope = app.CreateAsyncScope();
        var channels = await readScope.ServiceProvider
            .GetRequiredService<IServerChannelReadRepository>()
            .GetByServerIdsAsync([server], CancellationToken.None);

        Assert.That(channels, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(channels[0].Id, Is.EqualTo(channel));
            Assert.That(channels[0].Name, Is.EqualTo("general"));
            Assert.That(channels[0].TotalCount, Is.EqualTo(2));
            Assert.That(channels[0].ActiveCount, Is.EqualTo(1));
        });

        var journal = await readScope.ServiceProvider
            .GetRequiredService<IServerJournalReadRepository>()
            .GetByServerIdAsync(server, new CursorPageQuery(null, 10, CancellationToken.None));

        Assert.That(journal, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(journal[0].Id, Is.EqualTo(journalEvent));
            Assert.That(journal[0].Type, Is.EqualTo(ServerEventType.ServerCreated));
            Assert.That(journal[0].ActorDisplayName, Is.EqualTo("Owner"));
            Assert.That(journal[0].ChannelName, Is.EqualTo("general"));
            Assert.That(journal[0].Payload?.GetProperty("name").GetString(), Is.EqualTo("Server"));
        });
    }
}
