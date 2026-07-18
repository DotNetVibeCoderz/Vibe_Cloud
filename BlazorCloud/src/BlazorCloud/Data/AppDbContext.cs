using BlazorCloud.Domain;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BlazorCloud.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<VirtualMachine> VirtualMachines => Set<VirtualMachine>();
    public DbSet<DatabaseInstance> DatabaseInstances => Set<DatabaseInstance>();
    public DbSet<StorageBucket> StorageBuckets => Set<StorageBucket>();
    public DbSet<KubernetesCluster> KubernetesClusters => Set<KubernetesCluster>();
    public DbSet<NodePool> NodePools => Set<NodePool>();
    public DbSet<KubeDeployment> KubeDeployments => Set<KubeDeployment>();
    public DbSet<KubePod> KubePods => Set<KubePod>();
    public DbSet<ContainerApp> ContainerApps => Set<ContainerApp>();
    public DbSet<ContainerImage> ContainerImages => Set<ContainerImage>();
    public DbSet<AppGalleryItem> AppGalleryItems => Set<AppGalleryItem>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<TicketComment> TicketComments => Set<TicketComment>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ServicePrice> ServicePrices => Set<ServicePrice>();
    public DbSet<UsageRecord> UsageRecords => Set<UsageRecord>();
    public DbSet<UserQuota> UserQuotas => Set<UserQuota>();
    public DbSet<ChatSession> ChatSessions => Set<ChatSession>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<ScriptTemplate> ScriptTemplates => Set<ScriptTemplate>();
    public DbSet<ScriptExecution> ScriptExecutions => Set<ScriptExecution>();
    public DbSet<ResourceEvent> ResourceEvents => Set<ResourceEvent>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<KubernetesCluster>().HasMany(c => c.NodePools).WithOne().HasForeignKey(p => p.ClusterId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<KubernetesCluster>().HasMany(c => c.Deployments).WithOne().HasForeignKey(d => d.ClusterId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<KubernetesCluster>().HasMany(c => c.Pods).WithOne().HasForeignKey(p => p.ClusterId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Ticket>().HasMany(t => t.Comments).WithOne().HasForeignKey(c => c.TicketId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<ChatSession>().HasMany(s => s.Messages).WithOne().HasForeignKey(m => m.SessionId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<VirtualMachine>().HasIndex(v => v.OwnerId);
        b.Entity<AuditLog>().HasIndex(a => a.Timestamp);
        b.Entity<UsageRecord>().HasIndex(u => new { u.OwnerId, u.PeriodStart });
        b.Entity<ServicePrice>().HasIndex(p => p.ServiceCode).IsUnique();
        b.Entity<UserQuota>().HasIndex(q => q.OwnerId).IsUnique();

        b.Entity<PaymentTransaction>().HasIndex(p => p.OwnerId);

        foreach (var p in new[] { typeof(ServicePrice), typeof(UsageRecord), typeof(AppGalleryItem), typeof(UserQuota), typeof(PaymentTransaction) })
            foreach (var prop in b.Model.FindEntityType(p)!.GetProperties().Where(x => x.ClrType == typeof(decimal)))
                prop.SetPrecision(18); // avoid provider-specific decimal truncation
    }
}

public static class DbSetup
{
    /// <summary>Registers AppDbContext against the provider named in configuration (Database:Provider = Sqlite | SqlServer | MySql | PostgreSql).</summary>
    public static IServiceCollection AddMultiProviderDb(this IServiceCollection services, IConfiguration cfg)
    {
        var provider = cfg["Database:Provider"] ?? "Sqlite";
        var cs = cfg.GetConnectionString(provider) ?? "Data Source=blazorcloud.db";

        services.AddDbContextFactory<AppDbContext>(o =>
        {
            switch (provider.ToLowerInvariant())
            {
                case "sqlserver": o.UseSqlServer(cs); break;
                case "mysql": o.UseMySql(cs, ServerVersion.AutoDetect(cs)); break;
                case "postgresql":
                case "postgres": o.UseNpgsql(cs); break;
                default: o.UseSqlite(cs); break;
            }
        });
        // Scoped DbContext for Identity & simple injection, sharing the factory's options.
        services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext());
        return services;
    }
}
