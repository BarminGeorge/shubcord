using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace app.Infrastructure.Persistence.ReadModels;

internal sealed class ServerEventConfiguration
    : IReadModelEntityConfiguration, IEntityTypeConfiguration<ServerEvent>
{
    public void Configure(EntityTypeBuilder<ServerEvent> builder)
    {
        builder.ToTable("server_journal_entry", ReadModelDbContext.SchemaName);

        builder.HasKey(serverEvent => serverEvent.EventId).HasName("PK_server_event");
        builder.Property(serverEvent => serverEvent.EventId)
            .HasColumnName("event_id")
            .ValueGeneratedNever();

        builder.Property(serverEvent => serverEvent.ServerId)
            .HasColumnName("server_id");

        builder.Property(serverEvent => serverEvent.OccurredAt)
            .HasColumnName("occurred_at");

        builder.Property(serverEvent => serverEvent.Type)
            .HasColumnName("type")
            .HasColumnType($"{ReadModelDbContext.SchemaName}.{ReadModelDbContext.ServerEventTypeEnumName}");

        builder.Property(serverEvent => serverEvent.ActorId)
            .HasColumnName("actor_id");

        builder.Property(serverEvent => serverEvent.ActorDisplayName)
            .HasColumnName("actor_display_name")
            .HasMaxLength(64);

        builder.Property(serverEvent => serverEvent.ChannelId)
            .HasColumnName("channel_id");

        builder.Property(serverEvent => serverEvent.ChannelName)
            .HasColumnName("channel_name")
            .HasMaxLength(100);

        builder.Property(serverEvent => serverEvent.Payload)
            .HasColumnName("payload")
            .HasColumnType("jsonb");

        builder.HasIndex(serverEvent => new
        {
            serverEvent.ServerId,
            serverEvent.OccurredAt,
            serverEvent.EventId
        })
            .HasDatabaseName("ix_server_event_server_id_occurred_at_event_id");
    }
}
