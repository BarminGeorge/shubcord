using Npgsql;
using worker.Application.Projections;

namespace worker.Infrastructure.Persistence;

internal sealed class PostgresProjectionStore(NpgsqlDataSource dataSource) : IProjectionStore
{
    public async Task InTransactionAsync(Func<IProjectionWriter, Task> action, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await action(new PostgresProjectionWriter(connection, transaction));
        await transaction.CommitAsync(ct);
    }
}
