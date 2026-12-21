using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Noru.Database;

/// <summary>Used only by "dotnet ef" to generate migrations.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<NoruDbContext>
{
    public NoruDbContext CreateDbContext(string[] args)
    {
        var path = Path.Combine(Path.GetTempPath(), "noru-design.db");
        var options = new DbContextOptionsBuilder<NoruDbContext>()
            .UseSqlite(DatabaseInitializer.BuildConnectionString(path))
            .Options;
        return new NoruDbContext(options);
    }
}
