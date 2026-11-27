using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Pragma.Infrastructure.Persistence;

/// <summary>
/// EF Core CLI alətləri üçün (migrations add) DesignTime DbContext fabriki.
/// </summary>
public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
        optionsBuilder.UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=PragmaLmsDb;Trusted_Connection=True;MultipleActiveResultSets=true;Encrypt=False");
        return new AppDbContext(optionsBuilder.Options);
    }
}
