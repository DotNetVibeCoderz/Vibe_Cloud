using Microsoft.EntityFrameworkCore;

namespace IDCHExplorer.Data;

public class AppDbContext : DbContext
{
    public DbSet<CloudAccount> Accounts { get; set; }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseSqlite("Data Source=idch_explorer.db");
    }
}
