using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Gramb.Infrastructure;

public sealed class GrambDbFactory : IDesignTimeDbContextFactory<GrambDb>
{
    public GrambDb CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Gramb")
            ?? "Host=localhost;Database=gramb;Username=gramb";
        return new GrambDb(new DbContextOptionsBuilder<GrambDb>().UseNpgsql(connection).Options);
    }
}
