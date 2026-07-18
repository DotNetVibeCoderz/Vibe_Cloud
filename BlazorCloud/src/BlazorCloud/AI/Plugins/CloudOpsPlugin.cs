using System.ComponentModel;
using System.Text;
using System.Text.Json;
using BlazorCloud.Data;
using BlazorCloud.Domain;
using BlazorCloud.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.SemanticKernel;

namespace BlazorCloud.AI.Plugins;

/// <summary>
/// Platform functions for Clippy Cloud: query resources & billing, provision/manage
/// services, ticketing, problem checking, knowledge base and contextual memory.
/// Instantiated per request with the caller's identity.
/// </summary>
public class CloudOpsPlugin(IServiceProvider sp, string userId, string userName)
{
    private T Svc<T>() where T : notnull => sp.GetRequiredService<T>();
    private Task<AppDbContext> Db() => Svc<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    // ---------- informasi & knowledge base ----------

    [KernelFunction("knowledge_base")]
    [Description("Answer questions about BlazorCloud platform features, how-tos and documentation topics (autoscaling, backup, billing, modes, kubernetes, gpu, storage, terminal, scripts).")]
    public string KnowledgeBase([Description("Topic or question keyword")] string topic)
    {
        var t = topic.ToLowerInvariant();
        var kb = new Dictionary<string, string>
        {
            ["autoscal"] = "Autoscaling: aktifkan per node pool (K8s) dengan Min/Max nodes, atau per database dengan flag AutoScale. Simulator menampilkan event scaling otomatis. Ubah via halaman Kubernetes → cluster → node pool, atau minta saya: 'scale pool workers di cluster acme-prod ke 6 node'.",
            ["backup"] = "Backup database: otomatis harian untuk instance dengan BackupEnabled. Backup manual: halaman Databases → aksi Backup, atau minta saya 'backup database <nama>'. Restore via tiket support.",
            ["billing"] = "Billing: biaya dihitung dari UsageRecords × harga di master data (Admin → Pricing). Lihat halaman Billing untuk breakdown per layanan & grafik harian. Admin bisa mengubah harga layanan.",
            ["mode"] = "Simulator vs Real: toggle di header. Simulator (default) mensimulasikan semua operasi dengan feedback realistis. Real Operations mengeksekusi ke OpenStack/K8s/SaaS API — butuh konfirmasi ganda dan konfigurasi endpoint di Settings.",
            ["kubernetes"] = "Kubernetes: provision cluster multi node-pool (halaman Kubernetes), dashboard pods/deployments/logs/metrics per cluster, autoscaling, dan Container Apps untuk deploy image publik tanpa mengelola cluster.",
            ["gpu"] = "GPU VM: pilih flavor g1.* (NVIDIA T4/L4/A100, AMD MI300X) saat membuat VM. Kuota GPU diatur per user (default 2, tenant datalab 8). Harga per jam di halaman Pricing.",
            ["storage"] = "Storage: buat bucket dengan provider FileSystem, Azure Blob, S3 atau MinIO, atur quota GB. Upload attachment chat juga memakai provider terkonfigurasi (Storage:Provider).",
            ["terminal"] = "Terminal web: menu Console — mendukung syntax Linux (ls, top, df) & Windows (dir, ipconfig), kubectl/docker/openstack, ssh (Real mode), dan 'ai <pertanyaan>'.",
            ["script"] = "Infrastructure Scripts: halaman Scripts berisi template C#/Python/JS siap pakai (provisioning, cost optimization, security audit). C# dieksekusi via Roslyn dengan objek Cloud; Python/JS dieksekusi nyata hanya di Real mode.",
            ["quota"] = "Quota per user: max VM, vCPU, RAM, GPU, database, storage, cluster & budget bulanan. Admin dapat mengubah via halaman Users. Provisioning otomatis ditolak jika melebihi kuota.",
            ["role"] = "Roles: Admin (semua akses + master data), Operator (penanganan tiket & operasi), User (resource milik sendiri; tenant admin mengelola tenant-nya).",
        };
        var hit = kb.FirstOrDefault(k => t.Contains(k.Key));
        if (hit.Value is not null) return hit.Value;
        return "Topik tersedia: " + string.Join(", ", kb.Keys) + ". Dokumentasi lengkap ada di halaman Docs.";
    }

    // ---------- query data ----------

    [KernelFunction("list_vms")]
    [Description("List virtual machines (including GPU VMs) with status, flavor, IP and owner.")]
    public async Task<string> ListVms()
    {
        await using var db = await Db();
        var vms = await db.VirtualMachines.AsNoTracking().OrderBy(v => v.Name).ToListAsync();
        if (vms.Count == 0) return "Tidak ada VM.";
        var sb = new StringBuilder("| Name | Status | Flavor | vCPU/RAM | GPU | IP | Owner |\n|---|---|---|---|---|---|---|\n");
        foreach (var v in vms)
            sb.AppendLine($"| {v.Name} | {v.Status} | {v.Flavor} | {v.Vcpus}/{v.RamGb}GB | {(v.IsGpu ? $"{v.GpuCount}x {v.GpuModel}" : "-")} | {v.IpAddress} | {v.OwnerName} |");
        return sb.ToString();
    }

    [KernelFunction("get_vm_metrics")]
    [Description("Get current CPU, RAM (and GPU if applicable) utilization of a VM by name.")]
    public async Task<string> GetVmMetrics(string vmName)
    {
        await using var db = await Db();
        var vm = await db.VirtualMachines.AsNoTracking().FirstOrDefaultAsync(v => v.Name == vmName);
        if (vm is null) return $"VM '{vmName}' tidak ditemukan.";
        var m = Svc<SyntheticMetrics>();
        var s = $"{vm.Name} ({vm.Status}): CPU {m.Now(vm.Name, "cpu"):F1}%, RAM {m.Now(vm.Name, "mem"):F1}%, Disk {m.Now(vm.Name, "disk", 10, 85):F1}%";
        if (vm.IsGpu) s += $", GPU {m.Now(vm.Name, "gpu", 20, 99):F1}% ({vm.GpuCount}x {vm.GpuModel})";
        return s;
    }

    [KernelFunction("list_databases")]
    [Description("List managed database instances with engine, status, size and backup info.")]
    public async Task<string> ListDatabases()
    {
        await using var db = await Db();
        var list = await db.DatabaseInstances.AsNoTracking().OrderBy(d => d.Name).ToListAsync();
        if (list.Count == 0) return "Tidak ada database instance.";
        var sb = new StringBuilder("| Name | Engine | Status | Size | Last Backup | Owner |\n|---|---|---|---|---|---|\n");
        foreach (var d in list)
            sb.AppendLine($"| {d.Name} | {d.Engine} {d.Version} | {d.Status} | {d.SizeGb}GB | {d.LastBackupAt:dd MMM HH:mm} | {d.OwnerName} |");
        return sb.ToString();
    }

    [KernelFunction("list_clusters")]
    [Description("List Kubernetes clusters with version, provider, node pools and status.")]
    public async Task<string> ListClusters()
    {
        var clusters = await Svc<KubernetesService>().ListAsync();
        if (clusters.Count == 0) return "Tidak ada cluster.";
        var sb = new StringBuilder();
        foreach (var c in clusters)
            sb.AppendLine($"- **{c.Name}** v{c.Version} ({c.Provider}, {c.Status}) — pools: {string.Join(", ", c.NodePools.Select(p => $"{p.Name}:{p.CurrentNodes} node{(p.IsGpu ? " GPU" : "")}"))}");
        return sb.ToString();
    }

    [KernelFunction("list_storage")]
    [Description("List storage buckets with provider, quota and usage.")]
    public async Task<string> ListStorage()
    {
        var buckets = await Svc<StorageService>().ListAsync();
        if (buckets.Count == 0) return "Tidak ada bucket.";
        return string.Join('\n', buckets.Select(b => $"- {b.Name} ({b.Provider}): {b.UsedGb:F1}/{b.QuotaGb} GB ({b.UsedGb / b.QuotaGb * 100:F0}%) — {b.Endpoint}"));
    }

    [KernelFunction("get_billing_summary")]
    [Description("Get this month's cloud spending summary and top cost drivers for the current user (or all tenants for admin).")]
    public async Task<string> GetBillingSummary()
    {
        var billing = Svc<BillingService>();
        var isAdmin = await IsAdminAsync();
        var owner = isAdmin ? null : userId;
        var mtd = await billing.GetMonthToDateAsync(owner);
        var breakdown = await billing.GetBreakdownAsync(owner, 30);
        var sb = new StringBuilder($"Biaya bulan berjalan{(isAdmin ? " (semua tenant)" : "")}: **Rp {mtd:N0}**\n\nTop biaya 30 hari terakhir:\n");
        foreach (var b in breakdown.Take(8))
            sb.AppendLine($"- {b.ResourceName} ({b.ServiceCode}): Rp {b.Cost:N0}");
        return sb.ToString();
    }

    [KernelFunction("get_service_prices")]
    [Description("Get the current service price list (master data).")]
    public async Task<string> GetServicePrices()
    {
        var prices = await Svc<PricingService>().ListAsync();
        var sb = new StringBuilder("| Layanan | Harga | Unit |\n|---|---|---|\n");
        foreach (var p in prices.Where(p => p.Active))
            sb.AppendLine($"| {p.DisplayName} | Rp {p.PricePerUnit:N0} | per {p.Unit} |");
        return sb.ToString();
    }

    [KernelFunction("get_my_quota")]
    [Description("Get the current user's resource quota and how much is used.")]
    public async Task<string> GetMyQuota()
    {
        var q = await Svc<QuotaService>().GetAsync(userId);
        await using var db = await Db();
        var vms = await db.VirtualMachines.Where(v => v.OwnerId == userId).ToListAsync();
        return $"Quota {userName}: VM {vms.Count}/{q.MaxVms}, vCPU {vms.Sum(v => v.Vcpus)}/{q.MaxVcpus}, RAM {vms.Sum(v => v.RamGb)}/{q.MaxRamGb} GB, GPU {vms.Sum(v => v.GpuCount)}/{q.MaxGpus}, budget bulanan Rp {q.MonthlyBudget:N0}.";
    }

    // ---------- problem checking ----------

    [KernelFunction("check_problems")]
    [Description("Analyze recent platform events and pod statuses; report errors, downtime, crashloops and anomalies with recommendations.")]
    public async Task<string> CheckProblems()
    {
        await using var db = await Db();
        var since = DateTime.UtcNow.AddHours(-48);
        var events = await db.ResourceEvents.AsNoTracking()
            .Where(e => e.Timestamp > since && e.Severity != "info")
            .OrderByDescending(e => e.Timestamp).Take(15).ToListAsync();
        var badPods = await db.KubePods.AsNoTracking().Where(p => p.Status != "Running").ToListAsync();
        var errVms = await db.VirtualMachines.AsNoTracking().Where(v => v.Status == ResourceStatus.Error || v.Status == ResourceStatus.Degraded).ToListAsync();

        if (events.Count == 0 && badPods.Count == 0 && errVms.Count == 0)
            return "✅ Tidak ada masalah terdeteksi dalam 48 jam terakhir. Semua layanan sehat.";

        var sb = new StringBuilder("Hasil problem check 48 jam terakhir:\n");
        if (errVms.Count > 0)
        {
            sb.AppendLine("\n**VM bermasalah:**");
            foreach (var v in errVms) sb.AppendLine($"- {v.Name}: {v.Status}");
        }
        if (badPods.Count > 0)
        {
            sb.AppendLine("\n**Pod tidak sehat:**");
            foreach (var p in badPods) sb.AppendLine($"- {p.Namespace}/{p.Name}: {p.Status} (restart {p.RestartCount}x) — {(p.Status == "CrashLoopBackOff" ? "cek logs, kemungkinan OOMKilled/koneksi DB" : "menunggu scheduling")}");
        }
        if (events.Count > 0)
        {
            sb.AppendLine("\n**Event warning/critical:**");
            foreach (var e in events) sb.AppendLine($"- [{e.Timestamp:dd MMM HH:mm}] {e.Severity.ToUpper()} {e.ResourceType}/{e.ResourceName}: {e.Message}");
        }
        return sb.ToString();
    }

    [KernelFunction("get_recent_events")]
    [Description("Get recent platform events / activity log (scaling, backup, errors, failover).")]
    public async Task<string> GetRecentEvents(int count = 10)
    {
        await using var db = await Db();
        var events = await db.ResourceEvents.AsNoTracking().OrderByDescending(e => e.Timestamp).Take(Math.Clamp(count, 1, 30)).ToListAsync();
        return string.Join('\n', events.Select(e => $"[{e.Timestamp:dd MMM HH:mm}] {e.Severity} {e.ResourceType}/{e.ResourceName}: {e.Message}"));
    }

    // ---------- provisioning & manage ----------

    [KernelFunction("create_vm")]
    [Description("Provision a new virtual machine. Flavors: m1.small(1c/2g), m1.medium(2c/4g), m1.large(4c/16g), m1.xlarge(8c/32g), g1.t4/g1.l4/g1.a100 (GPU).")]
    public async Task<string> CreateVm(
        [Description("VM name, lowercase with dashes")] string name,
        [Description("Flavor code, default m1.medium")] string flavor = "m1.medium",
        [Description("OS image, default ubuntu-24.04")] string image = "ubuntu-24.04")
    {
        var (vcpus, ram, gpuVendor, gpuModel, gpuCount) = flavor switch
        {
            "m1.small" => (1, 2, GpuVendor.None, (string?)null, 0),
            "m1.large" => (4, 16, GpuVendor.None, null, 0),
            "m1.xlarge" => (8, 32, GpuVendor.None, null, 0),
            "g1.t4" => (8, 32, GpuVendor.Nvidia, "NVIDIA T4 16GB", 1),
            "g1.l4" => (8, 32, GpuVendor.Nvidia, "NVIDIA L4 24GB", 1),
            "g1.a100" => (24, 128, GpuVendor.Nvidia, "NVIDIA A100 80GB", 1),
            _ => (2, 4, GpuVendor.None, null, 0),
        };
        var vm = new VirtualMachine
        {
            Name = name, Flavor = flavor, Image = image, OwnerId = userId, OwnerName = userName,
            Vcpus = vcpus, RamGb = ram, GpuVendor = gpuVendor, GpuModel = gpuModel, GpuCount = gpuCount,
        };
        var result = await Svc<VmService>().CreateAsync(vm, userName);
        return result.Success
            ? $"✅ VM **{name}** ({flavor}, {vcpus} vCPU/{ram} GB{(gpuCount > 0 ? $", {gpuCount}x {gpuModel}" : "")}) berhasil diprovision. IP: {vm.IpAddress}. {result.Message}"
            : $"❌ Gagal: {result.Message}";
    }

    [KernelFunction("manage_vm")]
    [Description("Start, stop, reboot or delete a VM by name.")]
    public async Task<string> ManageVm(string vmName, [Description("One of: start, stop, reboot, delete")] string action)
    {
        await using var db = await Db();
        var vm = await db.VirtualMachines.AsNoTracking().FirstOrDefaultAsync(v => v.Name == vmName);
        if (vm is null) return $"VM '{vmName}' tidak ditemukan.";
        var result = await Svc<VmService>().LifecycleAsync(vm.Id, action.ToLowerInvariant(), userName);
        return result.Success ? $"✅ {action} {vmName}: {result.Message}" : $"❌ {result.Message}";
    }

    [KernelFunction("create_database")]
    [Description("Provision a managed database. Engines: PostgreSQL, MySQL, SQLServer, MongoDB, Redis, MariaDB.")]
    public async Task<string> CreateDatabase(string name, string engine = "PostgreSQL", int sizeGb = 20)
    {
        if (!Enum.TryParse<DbEngine>(engine, true, out var e)) return $"Engine '{engine}' tidak dikenal.";
        var inst = new DatabaseInstance { Name = name, Engine = e, SizeGb = sizeGb, OwnerId = userId, OwnerName = userName };
        var result = await Svc<DatabaseService>().CreateAsync(inst, userName);
        return result.Success ? $"✅ Database **{name}** ({e}, {sizeGb}GB) siap di {inst.Endpoint}:{inst.Port}." : $"❌ {result.Message}";
    }

    [KernelFunction("backup_database")]
    [Description("Trigger an immediate backup of a database instance by name.")]
    public async Task<string> BackupDatabase(string name)
    {
        await using var db = await Db();
        var inst = await db.DatabaseInstances.AsNoTracking().FirstOrDefaultAsync(d => d.Name == name);
        if (inst is null) return $"Database '{name}' tidak ditemukan.";
        var result = await Svc<DatabaseService>().ActionAsync(inst.Id, "backup", userName);
        return result.Success ? $"✅ Backup {name} selesai." : $"❌ {result.Message}";
    }

    [KernelFunction("scale_node_pool")]
    [Description("Scale a Kubernetes node pool of a cluster to a target node count.")]
    public async Task<string> ScaleNodePool(string clusterName, string poolName, int nodes)
    {
        await using var db = await Db();
        var cluster = await db.KubernetesClusters.Include(c => c.NodePools).FirstOrDefaultAsync(c => c.Name == clusterName);
        if (cluster is null) return $"Cluster '{clusterName}' tidak ditemukan.";
        var pool = cluster.NodePools.FirstOrDefault(p => p.Name == poolName);
        if (pool is null) return $"Pool '{poolName}' tidak ada di {clusterName}. Pools: {string.Join(", ", cluster.NodePools.Select(p => p.Name))}";
        var result = await Svc<KubernetesService>().ScalePoolAsync(pool.Id, nodes, userName);
        return result.Success ? $"✅ Pool {poolName} di {clusterName} → {nodes} nodes." : $"❌ {result.Message}";
    }

    [KernelFunction("deploy_container_app")]
    [Description("Deploy a container app from a public image (e.g. nginx, redis, ghost).")]
    public async Task<string> DeployContainerApp(string name, string image, string tag = "latest", int replicas = 1)
    {
        var app = new ContainerApp { Name = name, Image = image, Tag = tag, Replicas = replicas, OwnerId = userId, OwnerName = userName };
        var result = await Svc<ContainerAppService>().DeployAsync(app, userName);
        return result.Success ? $"✅ Container app **{name}** ({image}:{tag} x{replicas}) live di {app.Url}" : $"❌ {result.Message}";
    }

    // ---------- ticketing ----------

    [KernelFunction("create_ticket")]
    [Description("Create a support ticket. Priority: Low, Medium, High, Critical.")]
    public async Task<string> CreateTicket(string title, string description, string priority = "Medium", string category = "General")
    {
        var pr = Enum.TryParse<TicketPriority>(priority, true, out var p) ? p : TicketPriority.Medium;
        var ticket = await Svc<TicketService>().CreateAsync(userId, userName, title, description, category, pr);
        return $"🎫 Tiket **{ticket.Number}** dibuat: \"{title}\" (prioritas {pr}). Tim support akan menindaklanjuti.";
    }

    [KernelFunction("list_tickets")]
    [Description("List the current user's support tickets and their status.")]
    public async Task<string> ListTickets()
    {
        var isAdmin = await IsAdminAsync();
        var tickets = await Svc<TicketService>().ListAsync(isAdmin ? null : userId);
        if (tickets.Count == 0) return "Tidak ada tiket.";
        return string.Join('\n', tickets.Take(15).Select(t => $"- **{t.Number}** [{t.Status}/{t.Priority}] {t.Title} ({t.CreatedByName}, {t.CreatedAt:dd MMM})"));
    }

    // ---------- payments ----------

    [KernelFunction("list_payments")]
    [Description("List payment transactions/invoices with status (Pending, Paid, Expired).")]
    public async Task<string> ListPayments()
    {
        var isAdmin = await IsAdminAsync();
        var list = await Svc<PaymentService>().ListAsync(isAdmin ? null : userId);
        if (list.Count == 0) return "Belum ada transaksi pembayaran.";
        return string.Join('\n', list.Take(12).Select(t =>
            $"- **{t.InvoiceNumber}** [{t.Status}] Rp {t.Amount:N0} via {t.Provider} — {t.Description} ({t.CreatedAt:dd MMM})"));
    }

    [KernelFunction("create_payment")]
    [Description("Create a payment/invoice for this month's bill or a custom amount. Providers: Midtrans, Xendit, Stripe, PayPal, BankTransfer.")]
    public async Task<string> CreatePayment(
        [Description("Amount in IDR; 0 = pay this month's usage bill")] decimal amount = 0,
        [Description("Payment provider name")] string provider = "Midtrans",
        string description = "")
    {
        if (!Enum.TryParse<PayProvider>(provider, true, out var p)) p = PayProvider.Midtrans;
        if (amount <= 0)
        {
            var isAdmin = await IsAdminAsync();
            amount = await Svc<BillingService>().GetMonthToDateAsync(isAdmin ? null : userId);
            if (string.IsNullOrEmpty(description)) description = $"Tagihan cloud {DateTime.Now:MMMM yyyy}";
        }
        if (amount <= 0) return "Tidak ada tagihan untuk dibayar.";
        var (tx, message) = await Svc<PaymentService>().CreateAsync(userId, userName, amount, description, p, userName);
        return $"💳 Invoice **{tx.InvoiceNumber}** Rp {tx.Amount:N0} via {p} dibuat. {message}\nLink pembayaran: {tx.PaymentUrl}";
    }

    // ---------- workflow orchestration ----------

    [KernelFunction("provision_full_stack")]
    [Description("Workflow: provision a complete app stack in one go — VM (or container app), database, and storage bucket with a common name prefix.")]
    public async Task<string> ProvisionFullStack(
        [Description("Name prefix, e.g. 'myshop'")] string prefix,
        [Description("Database engine, default PostgreSQL")] string dbEngine = "PostgreSQL")
    {
        var sb = new StringBuilder($"Workflow provisioning stack '{prefix}':\n");
        sb.AppendLine(await CreateVm($"{prefix}-app", "m1.medium"));
        sb.AppendLine(await CreateDatabase($"{prefix}-db", dbEngine, 20));
        var bucket = new StorageBucket { Name = $"{prefix}-assets", OwnerId = userId, OwnerName = userName, Provider = StorageProviderKind.MinIO, QuotaGb = 100 };
        var r = await Svc<StorageService>().CreateAsync(bucket, userName);
        sb.AppendLine(r.Success ? $"✅ Bucket **{bucket.Name}** (MinIO, 100GB) siap." : $"❌ {r.Message}");
        sb.AppendLine("\nStack lengkap. Gunakan `get_billing_summary` untuk estimasi biaya.");
        return sb.ToString();
    }

    // ---------- contextual memory ----------

    [KernelFunction("remember_preference")]
    [Description("Remember a user preference for future conversations (e.g. preferred region, flavor, language).")]
    public async Task<string> RememberPreference(string key, string value)
    {
        await using var db = await Db();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null) return "User tidak ditemukan.";
        var memory = JsonSerializer.Deserialize<Dictionary<string, string>>(user.AssistantMemory) ?? [];
        memory[key] = value;
        user.AssistantMemory = JsonSerializer.Serialize(memory);
        await db.SaveChangesAsync();
        return $"📌 Diingat: {key} = {value}";
    }

    [KernelFunction("get_preferences")]
    [Description("Retrieve the user's remembered preferences.")]
    public async Task<string> GetPreferences()
    {
        await using var db = await Db();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        var memory = user is null ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(user.AssistantMemory) ?? [];
        return memory.Count == 0 ? "Belum ada preferensi tersimpan." : string.Join('\n', memory.Select(m => $"- {m.Key}: {m.Value}"));
    }

    private async Task<bool> IsAdminAsync()
    {
        await using var db = await Db();
        return await (from ur in db.UserRoles
                      join r in db.Roles on ur.RoleId equals r.Id
                      where ur.UserId == userId && (r.Name == "Admin" || r.Name == "Operator")
                      select r).AnyAsync();
    }
}
