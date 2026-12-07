using app.Application.Models;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.ReadModels;

internal interface IReadModelEntityConfiguration
{
}

internal sealed class ReadModelDbContext(DbContextOptions<ReadModelDbContext> options) : DbContext(options)
{
    internal const string SchemaName = "read_model";
    internal const string ServerEventTypeEnumName = "server_event_type";

    public DbSet<ServerJournalEntry> ServerJournalEntries => Set<ServerJournalEntry>();

    public DbSet<ServerChannelCounter> ServerChannels => Set<ServerChannelCounter>();

    public static DbContextOptionsBuilder ConfigureNpgsql(
        DbContextOptionsBuilder optionsBuilder,
        string connectionString)
    {
        return optionsBuilder.UseNpgsql(
            connectionString,
            npgsql => npgsql.MapEnum<ServerEventType>(ServerEventTypeEnumName, SchemaName));
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTimeOffset>()
            .HaveColumnType("timestamptz");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresEnum<ServerEventType>(SchemaName, ServerEventTypeEnumName);
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(ReadModelDbContext).Assembly,
            type => typeof(IReadModelEntityConfiguration).IsAssignableFrom(type));

        base.OnModelCreating(modelBuilder);
    }
}
