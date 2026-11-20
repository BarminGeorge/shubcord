using app.Domain.Messages;
using app.Domain.Channels;
using app.Domain.Servers;
using app.Domain.UserProfiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace app.Infrastructure.Persistence.Configurations;

internal sealed class MessageConfiguration : IAppEntityConfiguration, IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> builder)
    {
        builder.ToTable("message");

        builder.HasKey(message => message.Id);
        builder.Property(message => message.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(message => message.ServerId)
            .HasColumnName("server_id");

        builder.Property(message => message.ChannelId)
            .HasColumnName("channel_id");

        builder.Property(message => message.AuthorId)
            .HasColumnName("author_id");

        builder.Property(message => message.Body)
            .HasColumnName("body")
            .HasColumnType("text");

        builder.Property(message => message.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz");

        builder.Property(message => message.EditedAt)
            .HasColumnName("edited_at")
            .HasColumnType("timestamptz");

        builder.Property(message => message.DeletedAt)
            .HasColumnName("deleted_at")
            .HasColumnType("timestamptz");

        builder.Property(message => message.Revision)
            .HasColumnName("revision")
            .IsConcurrencyToken();

        builder.Ignore(message => message.DomainEvents);
        builder.Ignore(message => message.IsDeleted);

        builder.HasOne<Server>()
            .WithMany()
            .HasForeignKey(message => message.ServerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Channel>()
            .WithMany()
            .HasForeignKey(message => message.ChannelId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<UserProfile>()
            .WithMany()
            .HasForeignKey(message => message.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(message => new { message.ChannelId, message.CreatedAt, message.Id })
            .HasDatabaseName("ix_message_channel_id_created_at_id");

        builder.HasIndex(message => message.ServerId)
            .HasDatabaseName("ix_message_server_id");

        builder.HasIndex(message => message.AuthorId)
            .HasDatabaseName("ix_message_author_id");
    }
}
