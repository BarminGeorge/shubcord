using app.Application.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace app.Infrastructure.Persistence.ReadModels;

internal sealed class ReadModelDbContextFactory : IDesignTimeDbContextFactory<ReadModelDbContext>
{
    public ReadModelDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Postgres")
            ?? "Host=localhost;Database=shubcord;Username=postgres;Password=postgres";

        var options = new DbContextOptionsBuilder<ReadModelDbContext>()
            .UseNpgsql(
                connectionString,
                npgsql =>
                {
                    npgsql.MapEnum<ServerEventType>("server_event_type", "read_model");
                    npgsql.MigrationsHistoryTable("__ef_migrations_history", "read_model");
                })
            .Options;

        return new ReadModelDbContext(options);
    }
}
