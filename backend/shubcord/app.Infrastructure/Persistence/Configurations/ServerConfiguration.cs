using app.Domain.Servers;
using app.Domain.UserProfiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace app.Infrastructure.Persistence.Configurations;

internal sealed class ServerConfiguration : IAppEntityConfiguration, IEntityTypeConfiguration<Server>
{
    public void Configure(EntityTypeBuilder<Server> builder)
    {
        builder.ToTable("server");

        builder.HasKey(server => server.Id);
        builder.Property(server => server.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(server => server.OwnerId)
            .HasColumnName("owner_id");

        builder.Property(server => server.Name)
            .HasColumnName("name")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(server => server.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz");

        builder.Ignore(server => server.DomainEvents);

        builder.HasOne<UserProfile>()
            .WithMany()
            .HasForeignKey(server => server.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(server => server.OwnerId)
            .HasDatabaseName("ix_server_owner_id");
    }
}
