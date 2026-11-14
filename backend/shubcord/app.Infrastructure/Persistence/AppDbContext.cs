using app.Domain.Channels;
using app.Domain.Invites;
using app.Domain.Messages;
using app.Domain.Servers;
using app.Domain.UserProfiles;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace app.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();

    public DbSet<Server> Servers => Set<Server>();

    public DbSet<ServerMember> ServerMembers => Set<ServerMember>();

    public DbSet<Channel> Channels => Set<Channel>();

    public DbSet<Message> Messages => Set<Message>();

    public DbSet<Invite> Invites => Set<Invite>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(AppDbContext).Assembly,
            type => type.Namespace == "app.Infrastructure.Persistence.Configurations");

        modelBuilder.AddOutboxMessageEntity();
        modelBuilder.AddOutboxStateEntity();

        base.OnModelCreating(modelBuilder);
    }
}
