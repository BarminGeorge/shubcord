using app.Domain.Invites;
using app.Domain.Servers;
using app.Domain.UserProfiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace app.Infrastructure.Persistence.Configurations;

internal sealed class InviteConfiguration : IAppEntityConfiguration, IEntityTypeConfiguration<Invite>
{
    public void Configure(EntityTypeBuilder<Invite> builder)
    {
        builder.ToTable("invite");

        builder.HasKey(invite => invite.Id);
        builder.Property(invite => invite.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(invite => invite.ServerId)
            .HasColumnName("server_id");

        builder.Property(invite => invite.CreatedBy)
            .HasColumnName("created_by");

        builder.Property(invite => invite.Code)
            .HasColumnName("code")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(invite => invite.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz");

        builder.Property(invite => invite.ExpiresAt)
            .HasColumnName("expires_at")
            .HasColumnType("timestamptz");

        builder.Ignore(invite => invite.DomainEvents);

        builder.HasOne<Server>()
            .WithMany()
            .HasForeignKey(invite => invite.ServerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<UserProfile>()
            .WithMany()
            .HasForeignKey(invite => invite.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(invite => invite.Code)
            .IsUnique()
            .HasDatabaseName("ux_invite_code");

        builder.HasIndex(invite => invite.ServerId)
            .HasDatabaseName("ix_invite_server_id");
    }
}
