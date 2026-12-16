using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using worker.Infrastructure.Persistence;

namespace worker.Infrastructure.Tests;

public sealed class CounterJobTests
{
    [Test]
    public void FeatureFlagDisablesSchedule()
    {
        var config = TestConfiguration.Create("Host=localhost");
        config["Features:ReconcileCounters"] = "false";
        var services = new ServiceCollection().AddWorker(config);
        Assert.That(services.Where(s => s.ServiceType == typeof(IHostedService))
            .Select(s => s.ImplementationType), Does.Not.Contain(typeof(CounterReconciliationService)));
    }

    [Test]
    public async Task FailureReleasesLeaseAndDefersRetry()
    {
        var connection = await PostgresDatabases.CreateAsync("job_failure");
        await using var worker = await TestWorker.CreateAsync(connection);
        var job = worker.Services.GetRequiredService<CounterJob>();
        var ct = CancellationToken.None;
        var token = await job.TryClaimAsync(ct);
        await job.FailAsync(token!.Value, ct);
        Assert.That(await job.TryClaimAsync(ct), Is.Null);
        await using var status = worker.Services.GetRequiredService<NpgsqlDataSource>().CreateCommand("""
            SELECT status = 'failed' AND attempts = 1 AND lease_id IS NULL AND next_run > last_updated
            FROM read_model.jobs WHERE name = 'reconcile-counters'
            """);
        Assert.That(await status.ExecuteScalarAsync(ct), Is.True);
    }

    [Test]
    public async Task OnlyCurrentLeaseCanRepairCountersAndScheduleNextRun()
    {
        var connection = await PostgresDatabases.CreateAsync("jobs");
        await using var worker = await TestWorker.CreateAsync(connection);
        var database = worker.Services.GetRequiredService<NpgsqlDataSource>();
        var first = worker.Services.GetRequiredService<CounterJob>();
        var second = new CounterJob(database);
        var ct = CancellationToken.None;
        var claims = await Task.WhenAll(first.TryClaimAsync(ct), second.TryClaimAsync(ct));
        var expired = claims.Single(id => id.HasValue)!.Value;
        await PostgresDatabases.ExecuteAsync(connection, """
            UPDATE read_model.jobs SET lease_until = now() - interval '1 second';
            INSERT INTO read_model.server_channel (channel_id, server_id, total_count, active_count)
            VALUES (gen_random_uuid(), gen_random_uuid(), 9, 8);
            INSERT INTO read_model.message_state (message_id, server_id, channel_id, revision, is_deleted, updated_at)
            SELECT gen_random_uuid(), server_id, channel_id, 1, deleted, now()
            FROM read_model.server_channel CROSS JOIN (VALUES (true), (false)) AS messages(deleted);
            """);
        var current = await second.TryClaimAsync(ct);
        Assert.That(current, Is.Not.Null);
        Assert.That(await first.ReconcileAsync(expired, ct), Is.False);
        await first.FailAsync(expired, ct);
        await using var counters = database.CreateCommand("SELECT (total_count, active_count)::text FROM read_model.server_channel");
        Assert.That(await counters.ExecuteScalarAsync(ct), Is.EqualTo("(9,8)"));
        Assert.That(await second.ReconcileAsync(current!.Value, ct), Is.True);
        Assert.That(await counters.ExecuteScalarAsync(ct), Is.EqualTo("(2,1)"));
        Assert.That(await first.TryClaimAsync(ct), Is.Null);
        await using var status = database.CreateCommand("""
            SELECT status = 'succeeded' AND attempts = 2 AND lease_id IS NULL AND next_run > last_updated
            FROM read_model.jobs WHERE name = 'reconcile-counters'
            """);
        Assert.That(await status.ExecuteScalarAsync(ct), Is.True);
    }
}
