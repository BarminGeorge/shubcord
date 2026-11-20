using app.Domain.Servers;
using app.Domain.UserProfiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace app.Infrastructure.Persistence.Configurations;

internal sealed class ServerMemberConfiguration : IAppEntityConfiguration, IEntityTypeConfiguration<ServerMember>
{
    public void Configure(EntityTypeBuilder<ServerMember> builder)
    {
        builder.ToTable("server_member");

        builder.HasKey(member => new { member.ServerId, member.UserId });

        builder.Property(member => member.ServerId)
            .HasColumnName("server_id");

        builder.Property(member => member.UserId)
            .HasColumnName("user_id");

        builder.Property(member => member.JoinedAt)
            .HasColumnName("joined_at")
            .HasColumnType("timestamptz");

        builder.Ignore(member => member.DomainEvents);

        builder.HasOne<Server>()
            .WithMany()
            .HasForeignKey(member => member.ServerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<UserProfile>()
            .WithMany()
            .HasForeignKey(member => member.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(member => member.UserId)
            .HasDatabaseName("ix_server_member_user_id");
    }
}
