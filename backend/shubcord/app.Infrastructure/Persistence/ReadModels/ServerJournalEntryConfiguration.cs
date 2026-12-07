using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace app.Infrastructure.Persistence.ReadModels;

internal sealed class ServerJournalEntryConfiguration
    : IReadModelEntityConfiguration, IEntityTypeConfiguration<ServerJournalEntry>
{
    public void Configure(EntityTypeBuilder<ServerJournalEntry> builder)
    {
        builder.ToTable("server_journal_entry", ReadModelDbContext.SchemaName);

        builder.HasKey(entry => entry.EventId);
        builder.Property(entry => entry.EventId)
            .HasColumnName("event_id")
            .ValueGeneratedNever();

        builder.Property(entry => entry.ServerId)
            .HasColumnName("server_id");

        builder.Property(entry => entry.OccurredAt)
            .HasColumnName("occurred_at");

        builder.Property(entry => entry.Type)
            .HasColumnName("type")
            .HasColumnType($"{ReadModelDbContext.SchemaName}.{ReadModelDbContext.ServerEventTypeEnumName}");

        builder.Property(entry => entry.ActorId)
            .HasColumnName("actor_id");

        builder.Property(entry => entry.ActorDisplayName)
            .HasColumnName("actor_display_name")
            .HasMaxLength(64);

        builder.Property(entry => entry.ChannelId)
            .HasColumnName("channel_id");

        builder.Property(entry => entry.ChannelName)
            .HasColumnName("channel_name")
            .HasMaxLength(100);

        builder.Property(entry => entry.Payload)
            .HasColumnName("payload")
            .HasColumnType("jsonb");
    }
}
