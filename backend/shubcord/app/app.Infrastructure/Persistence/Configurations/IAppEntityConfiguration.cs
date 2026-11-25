using app.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace app.Infrastructure.Persistence.Configurations;

internal interface IAppEntityConfiguration
{
}

internal abstract class AppEntityConfiguration<TEntity>
    : IAppEntityConfiguration, IEntityTypeConfiguration<TEntity>
    where TEntity : Entity
{
    public void Configure(EntityTypeBuilder<TEntity> builder)
    {
        builder.Ignore(entity => entity.DomainEvents);
        ConfigureEntity(builder);
    }

    protected abstract void ConfigureEntity(EntityTypeBuilder<TEntity> builder);
}
