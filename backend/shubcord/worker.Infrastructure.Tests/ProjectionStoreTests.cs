using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using worker.Application.Projections;
using worker.Infrastructure.Persistence;

namespace worker.Infrastructure.Tests;

[TestFixture]
public class ProjectionStoreTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task InTransactionAsync_RollsBackWhenActionThrows()
    {
        await using var worker = await TestWorker.CreateAsync(PostgresFixture.Postgres.GetConnectionString());
        await using var scope = worker.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IProjectionStore>();
        var channel = Guid.NewGuid();
        var server = Guid.NewGuid();

        Assert.ThrowsAsync<InvalidOperationException>(async () => await store.InTransactionAsync(async writer =>
        {
            await writer.RecordChannelAsync(new ChannelProjection(channel, server, "general", Now), CancellationToken.None);
            throw new InvalidOperationException("boom");
        }, CancellationToken.None));

        var dataSource = worker.Services.GetRequiredService<NpgsqlDataSource>();
        await using var command = dataSource.CreateCommand(
            "SELECT count(*) FROM read_model.server_channel WHERE channel_id = @id;");
        command.Parameters.AddWithValue("id", channel);
        Assert.That(await command.ExecuteScalarAsync(), Is.EqualTo(0L));
    }

    [Test]
    public async Task RecordChannel_FillsCreatedAtWithoutOverwritingExistingName()
    {
        await using var worker = await TestWorker.CreateAsync(PostgresFixture.Postgres.GetConnectionString());
        var dataSource = worker.Services.GetRequiredService<NpgsqlDataSource>();
        var channel = Guid.NewGuid();
        var server = Guid.NewGuid();
        await InsertChannelAsync(dataSource, channel, server, "general", null, 2, 1);

        await WriteChannelAsync(dataSource, new ChannelProjection(channel, server, "renamed", Now));

        var row = await ReadChannelAsync(dataSource, channel);
        Assert.Multiple(() =>
        {
            Assert.That(row.Name, Is.EqualTo("general"));
            Assert.That(row.CreatedAt, Is.EqualTo(Now));
            Assert.That(row.TotalCount, Is.EqualTo(2));
            Assert.That(row.ActiveCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task RecordChannel_DoesNotOverwriteCompleteExistingRow()
    {
        await using var worker = await TestWorker.CreateAsync(PostgresFixture.Postgres.GetConnectionString());
        var dataSource = worker.Services.GetRequiredService<NpgsqlDataSource>();
        var channel = Guid.NewGuid();
        var server = Guid.NewGuid();
        var createdAt = Now.AddMinutes(-1);
        await InsertChannelAsync(dataSource, channel, server, "general", createdAt, 2, 1);

        await WriteChannelAsync(dataSource, new ChannelProjection(channel, server, "renamed", Now));

        var row = await ReadChannelAsync(dataSource, channel);
        Assert.Multiple(() =>
        {
            Assert.That(row.Name, Is.EqualTo("general"));
            Assert.That(row.CreatedAt, Is.EqualTo(createdAt));
            Assert.That(row.TotalCount, Is.EqualTo(2));
            Assert.That(row.ActiveCount, Is.EqualTo(1));
        });
    }

    private static async Task WriteChannelAsync(NpgsqlDataSource dataSource, ChannelProjection channel)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var writer = new PostgresProjectionWriter(connection, transaction);
        await writer.RecordChannelAsync(channel, CancellationToken.None);
        await transaction.CommitAsync();
    }

    private static async Task InsertChannelAsync(
        NpgsqlDataSource dataSource,
        Guid channelId,
        Guid serverId,
        string? name,
        DateTimeOffset? createdAt,
        long total,
        long active)
    {
        await using var command = dataSource.CreateCommand("""
            INSERT INTO read_model.server_channel
                (channel_id, server_id, channel_name, created_at, total_count, active_count)
            VALUES (@id, @server, @name, @created, @total, @active);
            """);
        command.Parameters.AddWithValue("id", channelId);
        command.Parameters.AddWithValue("server", serverId);
        command.Parameters.Add(new NpgsqlParameter("name", NpgsqlDbType.Varchar)
        {
            Value = (object?)name ?? DBNull.Value
        });
        command.Parameters.Add(new NpgsqlParameter("created", NpgsqlDbType.TimestampTz)
        {
            Value = (object?)createdAt ?? DBNull.Value
        });
        command.Parameters.AddWithValue("total", total);
        command.Parameters.AddWithValue("active", active);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<(string? Name, DateTimeOffset? CreatedAt, long TotalCount, long ActiveCount)> ReadChannelAsync(
        NpgsqlDataSource dataSource,
        Guid channelId)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT channel_name, created_at, total_count, active_count
            FROM read_model.server_channel WHERE channel_id = @id;
            """);
        command.Parameters.AddWithValue("id", channelId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.That(await reader.ReadAsync(), Is.True);
        return (
            reader.IsDBNull(0) ? null : reader.GetString(0),
            reader.IsDBNull(1) ? null : reader.GetFieldValue<DateTimeOffset>(1),
            reader.GetInt64(2),
            reader.GetInt64(3));
    }
}
