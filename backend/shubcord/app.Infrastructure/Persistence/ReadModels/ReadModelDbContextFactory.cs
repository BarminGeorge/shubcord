using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace app.Infrastructure.Persistence.ReadModels;

internal sealed class ReadModelDbContextFactory : IDesignTimeDbContextFactory<ReadModelDbContext>
{
    public ReadModelDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Postgres")
            ?? AppDbContextFactory.DefaultDesignTimeConnectionString;

        var optionsBuilder = new DbContextOptionsBuilder<ReadModelDbContext>();
        ReadModelDbContext.ConfigureNpgsql(optionsBuilder, connectionString);

        return new ReadModelDbContext(optionsBuilder.Options);
    }
}
