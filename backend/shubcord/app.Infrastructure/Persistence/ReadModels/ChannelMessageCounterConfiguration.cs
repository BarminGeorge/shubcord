using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace app.Infrastructure.Persistence.ReadModels;

internal sealed class ChannelMessageCounterConfiguration
    : IReadModelEntityConfiguration, IEntityTypeConfiguration<ChannelMessageCounter>
{
    public void Configure(EntityTypeBuilder<ChannelMessageCounter> builder)
    {
        builder.ToTable("server_channel", ReadModelDbContext.SchemaName);

        builder.HasKey(counter => counter.ChannelId)
            .HasName("PK_channel_message_counter");

        builder.Property(counter => counter.ChannelId)
            .HasColumnName("channel_id")
            .ValueGeneratedNever();

        builder.Property(counter => counter.ServerId)
            .HasColumnName("server_id");

        builder.Property(counter => counter.TotalCount)
            .HasColumnName("total_count");

        builder.Property(counter => counter.ActiveCount)
            .HasColumnName("active_count");

        builder.HasIndex(counter => counter.ServerId)
            .HasDatabaseName("ix_channel_message_counter_server_id");
    }
}
