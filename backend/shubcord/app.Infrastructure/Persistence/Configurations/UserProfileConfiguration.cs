using app.Domain.UserProfiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace app.Infrastructure.Persistence.Configurations;

internal sealed class UserProfileConfiguration : IAppEntityConfiguration, IEntityTypeConfiguration<UserProfile>
{
    public void Configure(EntityTypeBuilder<UserProfile> builder)
    {
        builder.ToTable("user_profile");

        builder.HasKey(profile => profile.Id);
        builder.Property(profile => profile.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(profile => profile.Issuer)
            .HasColumnName("issuer")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(profile => profile.Subject)
            .HasColumnName("subject")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(profile => profile.DisplayName)
            .HasColumnName("display_name")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(profile => profile.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz");

        builder.Ignore(profile => profile.DomainEvents);

        builder.HasIndex(profile => new { profile.Issuer, profile.Subject })
            .IsUnique()
            .HasDatabaseName("ux_user_profile_issuer_subject");
    }
}
