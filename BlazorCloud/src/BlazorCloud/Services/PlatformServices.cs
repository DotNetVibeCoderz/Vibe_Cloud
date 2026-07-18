using BlazorCloud.Data;
using BlazorCloud.Domain;
using Microsoft.EntityFrameworkCore;

namespace BlazorCloud.Services;

public class BillingService(IDbContextFactory<AppDbContext> factory)
{
    public record CategoryCost(string ServiceCode, string ResourceName, double Quantity, string Unit, decimal Cost);
    public record DailyCost(DateTime Day, decimal Cost);

    public async Task<List<UsageRecord>> GetUsageAsync(string? ownerId, int days = 30)
    {
        await using var db = await factory.CreateDbContextAsync();
        var since = DateTime.UtcNow.Date.AddDays(-days);
        var q = db.UsageRecords.AsNoTracking().Where(u => u.PeriodStart >= since);
        if (ownerId is not null) q = q.Where(u => u.OwnerId == ownerId);
        return await q.OrderBy(u => u.PeriodStart).ToListAsync();
    }

    public async Task<decimal> GetMonthToDateAsync(string? ownerId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var start = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
        var q = db.UsageRecords.AsNoTracking().Where(u => u.PeriodStart >= start);
        if (ownerId is not null) q = q.Where(u => u.OwnerId == ownerId);
        return await q.SumAsync(u => u.Cost);
    }

    public async Task<List<CategoryCost>> GetBreakdownAsync(string? ownerId, int days = 30)
    {
        var usage = await GetUsageAsync(ownerId, days);
        return usage
            .GroupBy(u => (u.ServiceCode, u.ResourceName, u.Unit))
            .Select(g => new CategoryCost(g.Key.ServiceCode, g.Key.ResourceName, Math.Round(g.Sum(x => x.Quantity), 1), g.Key.Unit, g.Sum(x => x.Cost)))
            .OrderByDescending(c => c.Cost)
            .ToList();
    }

    public async Task<List<DailyCost>> GetDailySeriesAsync(string? ownerId, int days = 30)
    {
        var usage = await GetUsageAsync(ownerId, days);
        return usage
            .GroupBy(u => u.PeriodStart.Date)
            .Select(g => new DailyCost(g.Key, g.Sum(x => x.Cost)))
            .OrderBy(d => d.Day)
            .ToList();
    }

    public async Task RecordUsageAsync(string ownerId, string ownerName, string serviceCode, string resourceName, double qty, string unit)
    {
        await using var db = await factory.CreateDbContextAsync();
        var price = await db.ServicePrices.AsNoTracking().FirstOrDefaultAsync(p => p.ServiceCode == serviceCode);
        db.UsageRecords.Add(new UsageRecord
        {
            OwnerId = ownerId, OwnerName = ownerName, ServiceCode = serviceCode, ResourceName = resourceName,
            Quantity = qty, Unit = unit, Cost = Math.Round((decimal)qty * (price?.PricePerUnit ?? 0), 0),
            PeriodStart = DateTime.UtcNow, PeriodEnd = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
    }
}

public class PricingService(IDbContextFactory<AppDbContext> factory, AuditService audit)
{
    public async Task<List<ServicePrice>> ListAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.ServicePrices.AsNoTracking().OrderBy(p => p.Category).ThenBy(p => p.DisplayName).ToListAsync();
    }

    public async Task SaveAsync(ServicePrice price, string userName)
    {
        await using var db = await factory.CreateDbContextAsync();
        var existing = await db.ServicePrices.FirstOrDefaultAsync(p => p.Id == price.Id);
        if (existing is null) db.ServicePrices.Add(price);
        else db.Entry(existing).CurrentValues.SetValues(price);
        await db.SaveChangesAsync();
        await audit.LogAsync(userName, existing is null ? "CreatePrice" : "UpdatePrice", "Billing", $"{price.ServiceCode}: {price.PricePerUnit} {price.Currency}/{price.Unit}");
    }

    public async Task DeleteAsync(Guid id, string userName)
    {
        await using var db = await factory.CreateDbContextAsync();
        var price = await db.ServicePrices.FirstOrDefaultAsync(p => p.Id == id);
        if (price is null) return;
        db.ServicePrices.Remove(price);
        await db.SaveChangesAsync();
        await audit.LogAsync(userName, "DeletePrice", "Billing", price.ServiceCode);
    }
}

public class TicketService(IDbContextFactory<AppDbContext> factory, AuditService audit)
{
    public async Task<List<Ticket>> ListAsync(string? createdById = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var q = db.Tickets.AsNoTracking().Include(t => t.Comments).AsQueryable();
        if (createdById is not null) q = q.Where(t => t.CreatedById == createdById);
        return await q.OrderByDescending(t => t.UpdatedAt).ToListAsync();
    }

    public async Task<Ticket> CreateAsync(string userId, string userName, string title, string description, string category, TicketPriority priority)
    {
        await using var db = await factory.CreateDbContextAsync();
        var last = await db.Tickets.OrderByDescending(t => t.Number).Select(t => t.Number).FirstOrDefaultAsync();
        var next = 1001;
        if (last is not null && int.TryParse(last.Split('-').Last(), out var n)) next = n + 1;
        var ticket = new Ticket
        {
            Number = $"TCK-{next}", Title = title, Description = description,
            Category = category, Priority = priority, CreatedById = userId, CreatedByName = userName,
        };
        db.Tickets.Add(ticket);
        await db.SaveChangesAsync();
        await audit.LogAsync(userName, "CreateTicket", "Support", $"{ticket.Number}: {title}");
        return ticket;
    }

    public async Task CommentAsync(Guid ticketId, string author, string body)
    {
        await using var db = await factory.CreateDbContextAsync();
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == ticketId);
        if (ticket is null) return;
        db.TicketComments.Add(new TicketComment { TicketId = ticketId, AuthorName = author, Body = body });
        ticket.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task SetStatusAsync(Guid ticketId, TicketStatus status, string userName)
    {
        await using var db = await factory.CreateDbContextAsync();
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == ticketId);
        if (ticket is null) return;
        ticket.Status = status;
        ticket.UpdatedAt = DateTime.UtcNow;
        if (status is TicketStatus.InProgress && ticket.AssignedTo is null) ticket.AssignedTo = userName;
        await db.SaveChangesAsync();
        await audit.LogAsync(userName, "UpdateTicket", "Support", $"{ticket.Number} → {status}");
    }
}

/// <summary>
/// Background heartbeat of Simulator mode: finishes provisioning, generates realistic
/// resource events (errors, downtime, scaling, failover), nudges autoscaling pools and
/// storage usage so the portal feels alive.
/// </summary>
public class EventSimulator(IServiceProvider services, OperationModeService mode, ILogger<EventSimulator> logger) : BackgroundService
{
    private static readonly Random Rnd = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(40));
        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (!mode.IsSimulator) continue;
            try { await TickAsync(); }
            catch (Exception ex) { logger.LogWarning(ex, "event simulator tick failed"); }
        }
    }

    private async Task TickAsync()
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // finish any stuck provisioning
        foreach (var vm in await db.VirtualMachines.Where(v => v.Status == ResourceStatus.Provisioning && v.CreatedAt < DateTime.UtcNow.AddMinutes(-1)).ToListAsync())
            vm.Status = ResourceStatus.Running;

        // occasionally emit an event
        if (Rnd.NextDouble() < 0.65)
        {
            var candidates = new List<(string type, string name)>();
            candidates.AddRange(await db.VirtualMachines.Where(v => v.Status == ResourceStatus.Running).Select(v => new ValueTuple<string, string>("VM", v.Name)).ToListAsync());
            candidates.AddRange(await db.KubernetesClusters.Select(c => new ValueTuple<string, string>("K8s", c.Name)).ToListAsync());
            candidates.AddRange(await db.DatabaseInstances.Select(d => new ValueTuple<string, string>("Database", d.Name)).ToListAsync());
            if (candidates.Count > 0)
            {
                var (type, name) = candidates[Rnd.Next(candidates.Count)];
                var (evType, sev, msg) = RandomEvent(type, name);
                db.ResourceEvents.Add(new ResourceEvent { ResourceType = type, ResourceName = name, EventType = evType, Severity = sev, Message = msg });
            }
        }

        // autoscaling drift
        if (Rnd.NextDouble() < 0.3)
        {
            var pool = await db.NodePools.Where(p => p.AutoScale).OrderBy(p => EF.Functions.Random()).FirstOrDefaultAsync();
            if (pool is not null)
            {
                var target = Math.Clamp(pool.CurrentNodes + (Rnd.Next(2) == 0 ? 1 : -1), pool.MinNodes, pool.MaxNodes);
                if (target != pool.CurrentNodes)
                {
                    db.ResourceEvents.Add(new ResourceEvent
                    {
                        ResourceType = "K8s", ResourceName = pool.Name, EventType = SimEventType.Scaling, Severity = "info",
                        Message = $"Node pool '{pool.Name}' autoscaled {pool.CurrentNodes} → {target} nodes",
                    });
                    pool.CurrentNodes = target;
                }
            }
        }

        // storage slowly fills
        foreach (var b in await db.StorageBuckets.ToListAsync())
            b.UsedGb = Math.Min(b.QuotaGb, Math.Round(b.UsedGb + Rnd.NextDouble() * 0.4, 2));

        await db.SaveChangesAsync();
    }

    private static (SimEventType, string, string) RandomEvent(string type, string name)
    {
        var roll = Rnd.NextDouble();
        return roll switch
        {
            < 0.45 => (SimEventType.Info, "info", $"Health check OK — latency {Rnd.Next(2, 40)}ms"),
            < 0.65 => (SimEventType.Scaling, "info", $"CPU {Rnd.Next(70, 98)}% — autoscaling dievaluasi"),
            < 0.78 => (SimEventType.Backup, "info", $"Backup snapshot selesai ({Rnd.Next(5, 500)} GB)"),
            < 0.88 => (SimEventType.Error, "warning", $"Error rate meningkat {Rnd.Next(2, 9)}% dalam 5 menit terakhir"),
            < 0.95 => (SimEventType.Failover, "warning", $"Failover drill: replica promoted dalam {Rnd.Next(4, 15)} detik"),
            _ => (SimEventType.Downtime, "critical", $"{type} '{name}' unreachable — auto-recovery dimulai"),
        };
    }
}
