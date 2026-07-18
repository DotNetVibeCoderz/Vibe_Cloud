using BlazorCloud.Data;
using BlazorCloud.Domain;
using BlazorCloud.Services.Infra;
using Microsoft.EntityFrameworkCore;

namespace BlazorCloud.Services;

public record OpResult(bool Success, string Message)
{
    public static OpResult Ok(string m) => new(true, m);
    public static OpResult Fail(string m) => new(false, m);
}

public class QuotaService(IDbContextFactory<AppDbContext> factory)
{
    public async Task<UserQuota> GetAsync(string ownerId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.UserQuotas.FirstOrDefaultAsync(q => q.OwnerId == ownerId)
               ?? new UserQuota { OwnerId = ownerId };
    }

    public async Task<OpResult> CheckVmAsync(string ownerId, int vcpus, int ramGb, int gpus)
    {
        await using var db = await factory.CreateDbContextAsync();
        var quota = await db.UserQuotas.FirstOrDefaultAsync(q => q.OwnerId == ownerId) ?? new UserQuota();
        var vms = await db.VirtualMachines.Where(v => v.OwnerId == ownerId).ToListAsync();
        if (vms.Count + 1 > quota.MaxVms) return OpResult.Fail($"Quota exceeded: max {quota.MaxVms} VMs.");
        if (vms.Sum(v => v.Vcpus) + vcpus > quota.MaxVcpus) return OpResult.Fail($"Quota exceeded: max {quota.MaxVcpus} vCPUs.");
        if (vms.Sum(v => v.RamGb) + ramGb > quota.MaxRamGb) return OpResult.Fail($"Quota exceeded: max {quota.MaxRamGb} GB RAM.");
        if (vms.Sum(v => v.GpuCount) + gpus > quota.MaxGpus) return OpResult.Fail($"Quota exceeded: max {quota.MaxGpus} GPUs.");
        return OpResult.Ok("quota ok");
    }

    public async Task<OpResult> CheckCountAsync(string ownerId, string kind)
    {
        await using var db = await factory.CreateDbContextAsync();
        var quota = await db.UserQuotas.FirstOrDefaultAsync(q => q.OwnerId == ownerId) ?? new UserQuota();
        return kind switch
        {
            "db" when await db.DatabaseInstances.CountAsync(x => x.OwnerId == ownerId) >= quota.MaxDatabases
                => OpResult.Fail($"Quota exceeded: max {quota.MaxDatabases} databases."),
            "cluster" when await db.KubernetesClusters.CountAsync(x => x.OwnerId == ownerId) >= quota.MaxClusters
                => OpResult.Fail($"Quota exceeded: max {quota.MaxClusters} clusters."),
            _ => OpResult.Ok("quota ok"),
        };
    }

    public async Task SaveAsync(UserQuota quota)
    {
        await using var db = await factory.CreateDbContextAsync();
        var existing = await db.UserQuotas.FirstOrDefaultAsync(q => q.OwnerId == quota.OwnerId);
        if (existing is null) db.UserQuotas.Add(quota);
        else db.Entry(existing).CurrentValues.SetValues(quota);
        await db.SaveChangesAsync();
    }
}

public class VmService(IDbContextFactory<AppDbContext> factory, InfraProviderSelector infra, AuditService audit, QuotaService quotas)
{
    private static readonly Random Rnd = new();

    public async Task<List<VirtualMachine>> ListAsync(string? ownerId = null, bool gpuOnly = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        var q = db.VirtualMachines.AsNoTracking().AsQueryable();
        if (ownerId is not null) q = q.Where(v => v.OwnerId == ownerId);
        if (gpuOnly) q = q.Where(v => v.GpuVendor != GpuVendor.None);
        return await q.OrderByDescending(v => v.CreatedAt).ToListAsync();
    }

    public async Task<OpResult> CreateAsync(VirtualMachine vm, string userName)
    {
        var quota = await quotas.CheckVmAsync(vm.OwnerId, vm.Vcpus, vm.RamGb, vm.GpuCount);
        if (!quota.Success) return quota;

        vm.Status = ResourceStatus.Provisioning;
        await using (var db = await factory.CreateDbContextAsync())
        {
            db.VirtualMachines.Add(vm);
            await db.SaveChangesAsync();
        }

        var result = await infra.Current.ExecuteAsync("create", "vm", vm.Name, vm);
        await using (var db = await factory.CreateDbContextAsync())
        {
            var entity = await db.VirtualMachines.FirstAsync(v => v.Id == vm.Id);
            entity.Status = result.Success ? ResourceStatus.Running : ResourceStatus.Error;
            if (result.Success && string.IsNullOrEmpty(entity.IpAddress))
                entity.IpAddress = $"10.{Rnd.Next(1, 254)}.{Rnd.Next(1, 254)}.{Rnd.Next(2, 254)}";
            await db.SaveChangesAsync();
        }

        await audit.LogAsync(userName, "CreateVm", vm.IsGpu ? "GPU" : "Compute", $"{vm.Name} ({vm.Flavor}, {vm.Vcpus}vCPU/{vm.RamGb}GB{(vm.IsGpu ? $", {vm.GpuCount}x {vm.GpuModel}" : "")}): {result.Message}");
        return new OpResult(result.Success, result.Message);
    }

    public async Task<OpResult> ResizeAsync(Guid id, string flavor, int vcpus, int ramGb, int diskGb, string userName)
    {
        await using var db = await factory.CreateDbContextAsync();
        var vm = await db.VirtualMachines.FirstOrDefaultAsync(v => v.Id == id);
        if (vm is null) return OpResult.Fail("VM tidak ditemukan.");

        // quota check on the delta (new totals minus this VM's current usage)
        var quota = await quotas.CheckVmAsync(vm.OwnerId, vcpus - vm.Vcpus, ramGb - vm.RamGb, 0);
        if (!quota.Success) return quota;

        var result = await infra.Current.ExecuteAsync("resize", "vm", vm.Name, vm);
        if (result.Success)
        {
            vm.Flavor = flavor;
            vm.Vcpus = vcpus;
            vm.RamGb = ramGb;
            vm.DiskGb = Math.Max(diskGb, vm.DiskGb); // disk can only grow (cloud constraint)
            await db.SaveChangesAsync();
        }
        await audit.LogAsync(userName, "ResizeVm", vm.IsGpu ? "GPU" : "Compute",
            $"{vm.Name} → {flavor} ({vcpus}vCPU/{ramGb}GB/{vm.DiskGb}GB): {result.Message}");
        return new OpResult(result.Success, result.Message);
    }

    public async Task<OpResult> LifecycleAsync(Guid id, string action, string userName)
    {
        await using var db = await factory.CreateDbContextAsync();
        var vm = await db.VirtualMachines.FirstOrDefaultAsync(v => v.Id == id);
        if (vm is null) return OpResult.Fail("VM tidak ditemukan.");

        var result = await infra.Current.ExecuteAsync(action, "vm", vm.Name, vm);
        if (result.Success)
        {
            switch (action)
            {
                case "start": vm.Status = ResourceStatus.Running; break;
                case "stop": vm.Status = ResourceStatus.Stopped; break;
                case "reboot": vm.Status = ResourceStatus.Running; break;
                case "delete": db.VirtualMachines.Remove(vm); break;
            }
            await db.SaveChangesAsync();
        }
        await audit.LogAsync(userName, $"{char.ToUpper(action[0])}{action[1..]}Vm", vm.IsGpu ? "GPU" : "Compute", $"{vm.Name}: {result.Message}");
        return new OpResult(result.Success, result.Message);
    }
}

public class DatabaseService(IDbContextFactory<AppDbContext> factory, InfraProviderSelector infra, AuditService audit, QuotaService quotas)
{
    public async Task<List<DatabaseInstance>> ListAsync(string? ownerId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var q = db.DatabaseInstances.AsNoTracking().AsQueryable();
        if (ownerId is not null) q = q.Where(v => v.OwnerId == ownerId);
        return await q.OrderByDescending(v => v.CreatedAt).ToListAsync();
    }

    public async Task<OpResult> CreateAsync(DatabaseInstance inst, string userName)
    {
        var quota = await quotas.CheckCountAsync(inst.OwnerId, "db");
        if (!quota.Success) return quota;

        inst.Endpoint = $"{inst.Name}.db.blazorcloud.local";
        inst.Port = inst.Engine switch
        {
            DbEngine.PostgreSQL => 5432, DbEngine.MySQL or DbEngine.MariaDB => 3306,
            DbEngine.SQLServer => 1433, DbEngine.MongoDB => 27017, DbEngine.Redis => 6379, _ => 5432,
        };
        var result = await infra.Current.ExecuteAsync("create", "database", inst.Name, inst);
        inst.Status = result.Success ? ResourceStatus.Running : ResourceStatus.Error;

        await using var db = await factory.CreateDbContextAsync();
        db.DatabaseInstances.Add(inst);
        await db.SaveChangesAsync();
        await audit.LogAsync(userName, "CreateDatabase", "Database", $"{inst.Name} ({inst.Engine} {inst.Version}, {inst.SizeGb}GB): {result.Message}");
        return new OpResult(result.Success, result.Message);
    }

    public async Task<OpResult> ActionAsync(Guid id, string action, string userName)
    {
        await using var db = await factory.CreateDbContextAsync();
        var inst = await db.DatabaseInstances.FirstOrDefaultAsync(v => v.Id == id);
        if (inst is null) return OpResult.Fail("Database tidak ditemukan.");

        var result = await infra.Current.ExecuteAsync(action, "database", inst.Name, inst);
        if (result.Success)
        {
            switch (action)
            {
                case "backup": inst.Status = ResourceStatus.Running; inst.LastBackupAt = DateTime.UtcNow; break;
                case "start": inst.Status = ResourceStatus.Running; break;
                case "stop": inst.Status = ResourceStatus.Stopped; break;
                case "scale": inst.Status = ResourceStatus.Running; inst.SizeGb = (int)(inst.SizeGb * 1.5); break;
                case "delete": db.DatabaseInstances.Remove(inst); break;
            }
            await db.SaveChangesAsync();
        }
        await audit.LogAsync(userName, $"{char.ToUpper(action[0])}{action[1..]}Database", "Database", $"{inst.Name}: {result.Message}");
        return new OpResult(result.Success, result.Message);
    }
}

public class StorageService(IDbContextFactory<AppDbContext> factory, InfraProviderSelector infra, AuditService audit)
{
    public async Task<List<StorageBucket>> ListAsync(string? ownerId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var q = db.StorageBuckets.AsNoTracking().AsQueryable();
        if (ownerId is not null) q = q.Where(v => v.OwnerId == ownerId);
        return await q.OrderByDescending(v => v.CreatedAt).ToListAsync();
    }

    public async Task<OpResult> CreateAsync(StorageBucket bucket, string userName)
    {
        bucket.Endpoint = bucket.Provider switch
        {
            StorageProviderKind.S3 => $"s3://blazorcloud/{bucket.Name}",
            StorageProviderKind.MinIO => $"minio://storage.blazorcloud.local/{bucket.Name}",
            StorageProviderKind.AzureBlob => $"https://blazorcloud.blob.core.windows.net/{bucket.Name}",
            _ => $"/mnt/storage/{bucket.Name}",
        };
        var result = await infra.Current.ExecuteAsync("create", "bucket", bucket.Name, bucket);
        bucket.Status = result.Success ? ResourceStatus.Running : ResourceStatus.Error;

        await using var db = await factory.CreateDbContextAsync();
        db.StorageBuckets.Add(bucket);
        await db.SaveChangesAsync();
        await audit.LogAsync(userName, "CreateBucket", "Storage", $"{bucket.Name} ({bucket.Provider}, {bucket.QuotaGb}GB): {result.Message}");
        return new OpResult(result.Success, result.Message);
    }

    public async Task<OpResult> DeleteAsync(Guid id, string userName)
    {
        await using var db = await factory.CreateDbContextAsync();
        var bucket = await db.StorageBuckets.FirstOrDefaultAsync(v => v.Id == id);
        if (bucket is null) return OpResult.Fail("Bucket tidak ditemukan.");
        var result = await infra.Current.ExecuteAsync("delete", "bucket", bucket.Name);
        if (result.Success)
        {
            db.StorageBuckets.Remove(bucket);
            await db.SaveChangesAsync();
        }
        await audit.LogAsync(userName, "DeleteBucket", "Storage", $"{bucket.Name}: {result.Message}");
        return new OpResult(result.Success, result.Message);
    }
}

public class KubernetesService(IDbContextFactory<AppDbContext> factory, InfraProviderSelector infra, AuditService audit, QuotaService quotas)
{
    public async Task<List<KubernetesCluster>> ListAsync(string? ownerId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var q = db.KubernetesClusters.AsNoTracking().Include(c => c.NodePools).AsQueryable();
        if (ownerId is not null) q = q.Where(v => v.OwnerId == ownerId);
        return await q.OrderByDescending(v => v.CreatedAt).ToListAsync();
    }

    public async Task<KubernetesCluster?> GetAsync(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.KubernetesClusters.AsNoTracking()
            .Include(c => c.NodePools).Include(c => c.Deployments).Include(c => c.Pods)
            .FirstOrDefaultAsync(c => c.Id == id);
    }

    public async Task<OpResult> CreateAsync(KubernetesCluster cluster, string userName)
    {
        var quota = await quotas.CheckCountAsync(cluster.OwnerId, "cluster");
        if (!quota.Success) return quota;

        cluster.ApiEndpoint = $"https://{cluster.Name}.k8s.blazorcloud.local:6443";
        if (cluster.NodePools.Count == 0)
            cluster.NodePools.Add(new NodePool { Name = "default", CurrentNodes = 2 });
        var result = await infra.Current.ExecuteAsync("create", "cluster", cluster.Name, cluster);
        cluster.Status = result.Success ? ResourceStatus.Running : ResourceStatus.Error;

        await using var db = await factory.CreateDbContextAsync();
        db.KubernetesClusters.Add(cluster);
        await db.SaveChangesAsync();
        await audit.LogAsync(userName, "CreateCluster", "Kubernetes", $"{cluster.Name} (v{cluster.Version}, {cluster.Provider}): {result.Message}");
        return new OpResult(result.Success, result.Message);
    }

    public async Task<OpResult> ScalePoolAsync(Guid poolId, int nodes, string userName)
    {
        await using var db = await factory.CreateDbContextAsync();
        var pool = await db.NodePools.FirstOrDefaultAsync(p => p.Id == poolId);
        if (pool is null) return OpResult.Fail("Node pool tidak ditemukan.");
        var clusterName = await db.KubernetesClusters.Where(c => c.Id == pool.ClusterId).Select(c => c.Name).FirstOrDefaultAsync() ?? "";
        var result = await infra.Current.ExecuteAsync("scale", "nodepool", pool.Name, new ClusterScalePayload(clusterName, pool.Name, nodes));
        if (result.Success)
        {
            pool.CurrentNodes = Math.Clamp(nodes, pool.MinNodes, pool.MaxNodes);
            await db.SaveChangesAsync();
        }
        await audit.LogAsync(userName, "ScaleNodePool", "Kubernetes", $"{pool.Name} → {nodes} nodes: {result.Message}");
        return new OpResult(result.Success, result.Message);
    }

    public async Task<OpResult> DeleteAsync(Guid id, string userName)
    {
        await using var db = await factory.CreateDbContextAsync();
        var cluster = await db.KubernetesClusters.FirstOrDefaultAsync(c => c.Id == id);
        if (cluster is null) return OpResult.Fail("Cluster tidak ditemukan.");
        var result = await infra.Current.ExecuteAsync("delete", "cluster", cluster.Name);
        if (result.Success)
        {
            db.KubernetesClusters.Remove(cluster);
            await db.SaveChangesAsync();
        }
        await audit.LogAsync(userName, "DeleteCluster", "Kubernetes", $"{cluster.Name}: {result.Message}");
        return new OpResult(result.Success, result.Message);
    }

    public async Task<OpResult> RestartPodAsync(Guid podId, string userName)
    {
        await using var db = await factory.CreateDbContextAsync();
        var pod = await db.KubePods.FirstOrDefaultAsync(p => p.Id == podId);
        if (pod is null) return OpResult.Fail("Pod tidak ditemukan.");
        var result = await infra.Current.ExecuteAsync("restart", "pod", pod.Name, new PodRestartPayload(pod.Namespace, pod.Name));
        if (result.Success)
        {
            pod.Status = "Running";
            pod.RestartCount++;
            await db.SaveChangesAsync();
        }
        await audit.LogAsync(userName, "RestartPod", "Kubernetes", $"{pod.Namespace}/{pod.Name}: {result.Message}");
        return new OpResult(result.Success, result.Message);
    }

    /// <summary>Synthetic pod logs for the K8s dashboard log viewer.</summary>
    public string GetPodLogs(KubePod pod)
    {
        var rnd = new Random(pod.Name.GetHashCode());
        var lines = new List<string>();
        var t = DateTime.UtcNow.AddMinutes(-30);
        string[] templates = pod.Status == "CrashLoopBackOff"
            ? [
                "level=info msg=\"starting application\"",
                "level=info msg=\"connecting to database\"",
                "level=error msg=\"connection refused: dial tcp 10.42.0.15:5432\"",
                "level=fatal msg=\"failed to initialize, exiting\" exit_code=137",
                "Back-off restarting failed container",
              ]
            : [
                "level=info msg=\"request handled\" method=GET path=/api/health status=200 dur=2ms",
                "level=info msg=\"request handled\" method=POST path=/api/orders status=201 dur=45ms",
                "level=info msg=\"cache hit ratio 94.2%\"",
                "level=warn msg=\"slow query detected\" dur=1204ms",
                "level=info msg=\"gc pause 1.2ms\"",
              ];
        for (var i = 0; i < 40; i++)
        {
            t = t.AddSeconds(rnd.Next(10, 90));
            lines.Add($"{t:yyyy-MM-ddTHH:mm:ssZ} {templates[rnd.Next(templates.Length)]}");
        }
        return string.Join('\n', lines);
    }
}

public class ContainerAppService(IDbContextFactory<AppDbContext> factory, InfraProviderSelector infra, AuditService audit)
{
    public async Task<List<ContainerApp>> ListAsync(string? ownerId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var q = db.ContainerApps.AsNoTracking().AsQueryable();
        if (ownerId is not null) q = q.Where(v => v.OwnerId == ownerId);
        return await q.OrderByDescending(v => v.CreatedAt).ToListAsync();
    }

    public async Task<List<ContainerImage>> CatalogAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.ContainerImages.AsNoTracking().OrderByDescending(i => i.Stars).ToListAsync();
    }

    public async Task<OpResult> DeployAsync(ContainerApp app, string userName)
    {
        app.Url = $"https://{app.Name}.apps.blazorcloud.local";
        var result = await infra.Current.ExecuteAsync("deploy", "containerapp", app.Name, app);
        app.Status = result.Success ? ResourceStatus.Running : ResourceStatus.Error;

        await using var db = await factory.CreateDbContextAsync();
        db.ContainerApps.Add(app);
        await db.SaveChangesAsync();
        await audit.LogAsync(userName, "DeployContainerApp", "Containers", $"{app.Name} ({app.Image}:{app.Tag} x{app.Replicas}): {result.Message}");
        return new OpResult(result.Success, result.Message);
    }

    public async Task<OpResult> ActionAsync(Guid id, string action, string userName)
    {
        await using var db = await factory.CreateDbContextAsync();
        var app = await db.ContainerApps.FirstOrDefaultAsync(v => v.Id == id);
        if (app is null) return OpResult.Fail("Container app tidak ditemukan.");
        var result = await infra.Current.ExecuteAsync(action, "containerapp", app.Name, app);
        if (result.Success)
        {
            switch (action)
            {
                case "start": app.Status = ResourceStatus.Running; break;
                case "stop": app.Status = ResourceStatus.Stopped; break;
                case "delete": db.ContainerApps.Remove(app); break;
            }
            await db.SaveChangesAsync();
        }
        await audit.LogAsync(userName, $"{char.ToUpper(action[0])}{action[1..]}ContainerApp", "Containers", $"{app.Name}: {result.Message}");
        return new OpResult(result.Success, result.Message);
    }
}

public class AppGalleryService(IDbContextFactory<AppDbContext> factory, AuditService audit)
{
    public async Task<List<AppGalleryItem>> ListAsync(bool includeDisabled = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        var q = db.AppGalleryItems.AsNoTracking().AsQueryable();
        if (!includeDisabled) q = q.Where(a => a.Enabled);
        return await q.OrderBy(a => a.Category).ThenBy(a => a.Name).ToListAsync();
    }

    public async Task SaveAsync(AppGalleryItem item, string userName)
    {
        await using var db = await factory.CreateDbContextAsync();
        var existing = await db.AppGalleryItems.FirstOrDefaultAsync(a => a.Id == item.Id);
        if (existing is null) db.AppGalleryItems.Add(item);
        else db.Entry(existing).CurrentValues.SetValues(item);
        await db.SaveChangesAsync();
        await audit.LogAsync(userName, existing is null ? "CreateGalleryApp" : "UpdateGalleryApp", "AppGallery", $"{item.Name} v{item.Version} ({item.Category})");
    }

    public async Task DeleteAsync(Guid id, string userName)
    {
        await using var db = await factory.CreateDbContextAsync();
        var item = await db.AppGalleryItems.FirstOrDefaultAsync(a => a.Id == id);
        if (item is null) return;
        db.AppGalleryItems.Remove(item);
        await db.SaveChangesAsync();
        await audit.LogAsync(userName, "DeleteGalleryApp", "AppGallery", item.Name);
    }
}
