using app.Domain.Channels;
using app.Domain.Servers;
using app.Domain.UserProfiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace app.Infrastructure.Persistence.Configurations;

internal sealed class ChannelConfiguration : IAppEntityConfiguration, IEntityTypeConfiguration<Channel>
{
    public void Configure(EntityTypeBuilder<Channel> builder)
    {
        builder.ToTable("channel");

        builder.HasKey(channel => channel.Id);
        builder.Property(channel => channel.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(channel => channel.ServerId)
            .HasColumnName("server_id");

        builder.Property(channel => channel.Name)
            .HasColumnName("name")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(channel => channel.CreatedBy)
            .HasColumnName("created_by");

        builder.Property(channel => channel.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz");

        builder.Ignore(channel => channel.DomainEvents);

        builder.HasOne<Server>()
            .WithMany()
            .HasForeignKey(channel => channel.ServerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<UserProfile>()
            .WithMany()
            .HasForeignKey(channel => channel.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(channel => new { channel.ServerId, channel.CreatedAt, channel.Id })
            .HasDatabaseName("ix_channel_server_id_created_at_id");

        builder.HasIndex(channel => new { channel.ServerId, channel.Name })
            .IsUnique()
            .HasDatabaseName("ux_channel_server_id_name");
    }
}
