using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace app.Infrastructure.Persistence.ReadModels;

internal sealed class ServerChannelCounterConfiguration
    : IReadModelEntityConfiguration, IEntityTypeConfiguration<ServerChannelCounter>
{
    public void Configure(EntityTypeBuilder<ServerChannelCounter> builder)
    {
        builder.ToTable("server_channel", ReadModelDbContext.SchemaName);

        builder.HasKey(counter => counter.ChannelId);
        builder.Property(counter => counter.ChannelId)
            .HasColumnName("channel_id")
            .ValueGeneratedNever();

        builder.Property(counter => counter.ServerId)
            .HasColumnName("server_id");

        builder.Property(counter => counter.TotalCount)
            .HasColumnName("total_count");

        builder.Property(counter => counter.ActiveCount)
            .HasColumnName("active_count");
    }
}
