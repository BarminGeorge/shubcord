using System.Data;
using System.Diagnostics.Metrics;
using app.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace app.Infrastructure.Observability;

public sealed class AppMetricsReporter : BackgroundService
{
    public const string MeterName = "Shubcord.App";

    private const string SnapshotQuery = """
        SELECT
            (SELECT count(*) FROM user_profile),
            (SELECT count(*) FROM server),
            (SELECT count(*) FROM channel),
            (SELECT count(*) FROM server_member),
            (SELECT count(*) FROM message WHERE deleted_at IS NULL),
            (SELECT count(*) FROM "OutboxMessage" message
                JOIN "OutboxState" state ON state."OutboxId" = message."OutboxId"
                WHERE state."Delivered" IS NULL),
            COALESCE((SELECT EXTRACT(EPOCH FROM (now() - min(state."Created")))
                FROM "OutboxState" state WHERE state."Delivered" IS NULL), 0)::double precision
        """;

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(30);
    private static readonly Meter Meter = new(MeterName);

    private readonly IServiceScopeFactory scopeFactory;
    private readonly ILogger<AppMetricsReporter> logger;

    private long usersValue;
    private long serversValue;
    private long channelsValue;
    private long membersValue;
    private long messagesValue;
    private long outboxPendingValue;
    private double outboxOldestAgeValue;

    public AppMetricsReporter(IServiceScopeFactory scopeFactory, ILogger<AppMetricsReporter> logger)
    {
        this.scopeFactory = scopeFactory;
        this.logger = logger;

        Meter.CreateObservableGauge("shubcord.business.users",
            () => Volatile.Read(ref usersValue), description: "Registered user profiles.");
        Meter.CreateObservableGauge("shubcord.business.servers",
            () => Volatile.Read(ref serversValue), description: "Existing chat servers.");
        Meter.CreateObservableGauge("shubcord.business.channels",
            () => Volatile.Read(ref channelsValue), description: "Existing server channels.");
        Meter.CreateObservableGauge("shubcord.business.members",
            () => Volatile.Read(ref membersValue), description: "Server memberships.");
        Meter.CreateObservableGauge("shubcord.business.messages",
            () => Volatile.Read(ref messagesValue), description: "Stored messages that are not deleted.");
        Meter.CreateObservableGauge("shubcord.outbox.pending",
            () => Volatile.Read(ref outboxPendingValue), unit: "{message}",
            description: "Outbox messages that are waiting for the broker.");
        Meter.CreateObservableGauge("shubcord.outbox.oldest.age",
            () => Volatile.Read(ref outboxOldestAgeValue), unit: "s",
            description: "Age of the oldest outbox message that is waiting for the broker.");
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RefreshAsync(stoppingToken);

        using var timer = new PeriodicTimer(RefreshInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
            await RefreshAsync(stoppingToken);
    }

    private async Task RefreshAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            await dbContext.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command = dbContext.Database.GetDbConnection().CreateCommand();
                command.CommandText = SnapshotQuery;

                await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SingleRow, ct);
                if (!await reader.ReadAsync(ct))
                    return;

                Volatile.Write(ref usersValue, reader.GetInt64(0));
                Volatile.Write(ref serversValue, reader.GetInt64(1));
                Volatile.Write(ref channelsValue, reader.GetInt64(2));
                Volatile.Write(ref membersValue, reader.GetInt64(3));
                Volatile.Write(ref messagesValue, reader.GetInt64(4));
                Volatile.Write(ref outboxPendingValue, reader.GetInt64(5));
                Volatile.Write(ref outboxOldestAgeValue, reader.GetDouble(6));
            }
            finally
            {
                await dbContext.Database.CloseConnectionAsync();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failed to refresh application business metrics.");
        }
    }

}
