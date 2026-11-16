using app.Application.Models;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence.ReadModels;

internal sealed class ReadModelDbContext(DbContextOptions<ReadModelDbContext> options)
    : DbContext(options)
{
    public DbSet<ServerEvent> ServerEvents => Set<ServerEvent>();

    public DbSet<ChannelMessageCounter> ChannelMessageCounters => Set<ChannelMessageCounter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresEnum<ServerEventType>("read_model", "server_event_type");
        modelBuilder.ApplyConfiguration(new ServerEventConfiguration());
        modelBuilder.ApplyConfiguration(new ChannelMessageCounterConfiguration());

        base.OnModelCreating(modelBuilder);
    }
}
