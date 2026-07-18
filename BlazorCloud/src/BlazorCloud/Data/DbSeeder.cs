using BlazorCloud.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BlazorCloud.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();

        var roleMgr = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        foreach (var role in new[] { "Admin", "User", "Operator" })
            if (!await roleMgr.RoleExistsAsync(role))
                await roleMgr.CreateAsync(new IdentityRole(role));

        if (await db.Users.AnyAsync()) return; // already seeded

        var users = new (string Email, string Name, string Role, string Tenant, bool TenantAdmin)[]
        {
            ("admin@blazorcloud.io",    "Admin Utama",      "Admin",    "platform",  true),
            ("operator@blazorcloud.io", "Oscar Operator",   "Operator", "platform",  false),
            ("budi@acme.co.id",         "Budi Santoso",     "User",     "acme",      true),
            ("sari@acme.co.id",         "Sari Wulandari",   "User",     "acme",      false),
            ("dewi@nusatech.id",        "Dewi Lestari",     "User",     "nusatech",  true),
            ("agus@nusatech.id",        "Agus Pratama",     "User",     "nusatech",  false),
            ("rina@mitra.dev",          "Rina Kartika",     "User",     "mitra",     true),
            ("joko@mitra.dev",          "Joko Widodo P.",   "User",     "mitra",     false),
            ("maya@datalab.ai",         "Maya Anggraini",   "User",     "datalab",   true),
            ("fajar@datalab.ai",        "Fajar Nugroho",    "User",     "datalab",   false),
            ("tono@retailhub.id",       "Tono Hartono",     "User",     "retailhub", true),
            ("lia@retailhub.id",        "Lia Permata",      "User",     "retailhub", false),
        };

        var created = new Dictionary<string, ApplicationUser>();
        foreach (var (email, name, role, tenant, tadmin) in users)
        {
            var u = new ApplicationUser
            {
                UserName = email, Email = email, EmailConfirmed = true,
                FullName = name, TenantName = tenant, IsTenantAdmin = tadmin,
            };
            await userMgr.CreateAsync(u, "P@ssw0rd!");
            await userMgr.AddToRoleAsync(u, role);
            created[email] = u;
        }

        var budi = created["budi@acme.co.id"];
        var dewi = created["dewi@nusatech.id"];
        var maya = created["maya@datalab.ai"];
        var rina = created["rina@mitra.dev"];
        var tono = created["tono@retailhub.id"];
        var admin = created["admin@blazorcloud.io"];
        var rnd = new Random(42);
        string Ip() => $"10.{rnd.Next(1, 254)}.{rnd.Next(1, 254)}.{rnd.Next(2, 254)}";

        // ---------- VMs (incl. GPU) ----------
        VirtualMachine Vm(ApplicationUser o, string name, string image, string flavor, int cpu, int ram, int disk,
            ResourceStatus st = ResourceStatus.Running, string? app = null, GpuVendor gpu = GpuVendor.None, string? gpuModel = null, int gpuCount = 0) =>
            new()
            {
                OwnerId = o.Id, OwnerName = o.FullName, Name = name, Image = image, Flavor = flavor,
                Vcpus = cpu, RamGb = ram, DiskGb = disk, Status = st, AppTemplate = app,
                IpAddress = Ip(), GpuVendor = gpu, GpuModel = gpuModel, GpuCount = gpuCount,
                CreatedAt = DateTime.UtcNow.AddDays(-rnd.Next(3, 120)),
            };

        db.VirtualMachines.AddRange(
            Vm(budi, "erp-prod-01", "ubuntu-24.04", "m1.xlarge", 8, 32, 200, app: "Odoo ERP"),
            Vm(budi, "erp-staging", "ubuntu-24.04", "m1.large", 4, 16, 100, ResourceStatus.Stopped, app: "Odoo ERP"),
            Vm(sariOwner(), "crm-app-01", "ubuntu-22.04", "m1.medium", 2, 8, 80, app: "SuiteCRM"),
            Vm(dewi, "bi-warehouse", "rocky-9", "m1.xlarge", 8, 64, 500, app: "Metabase BI"),
            Vm(dewi, "web-frontend", "debian-12", "m1.small", 1, 2, 20),
            Vm(rina, "ci-runner-01", "ubuntu-24.04", "m1.large", 4, 16, 120),
            Vm(tono, "pos-backend", "windows-2022", "m1.large", 4, 16, 150, app: "RetailPOS Suite"),
            Vm(maya, "ml-train-a100", "ubuntu-24.04-cuda", "g1.a100", 24, 128, 1000, ResourceStatus.Running, "JupyterHub", GpuVendor.Nvidia, "NVIDIA A100 80GB", 2),
            Vm(maya, "ml-infer-t4", "ubuntu-24.04-cuda", "g1.t4", 8, 32, 200, ResourceStatus.Running, null, GpuVendor.Nvidia, "NVIDIA T4 16GB", 1),
            Vm(maya, "render-mi300", "ubuntu-24.04-rocm", "g1.mi300", 16, 96, 500, ResourceStatus.Stopped, null, GpuVendor.Amd, "AMD MI300X", 1),
            Vm(fajarOwner(), "notebook-gpu", "ubuntu-24.04-cuda", "g1.l4", 8, 32, 250, ResourceStatus.Running, "JupyterHub", GpuVendor.Nvidia, "NVIDIA L4 24GB", 1)
        );
        ApplicationUser sariOwner() => created["sari@acme.co.id"];
        ApplicationUser fajarOwner() => created["fajar@datalab.ai"];

        // ---------- Databases ----------
        DatabaseInstance Db(ApplicationUser o, string name, DbEngine e, string ver, int size, int port, bool autoScale = false) =>
            new()
            {
                OwnerId = o.Id, OwnerName = o.FullName, Name = name, Engine = e, Version = ver,
                SizeGb = size, Port = port, Status = ResourceStatus.Running, AutoScale = autoScale,
                Endpoint = $"{name}.db.blazorcloud.local", BackupEnabled = true,
                LastBackupAt = DateTime.UtcNow.AddHours(-rnd.Next(1, 24)),
                CreatedAt = DateTime.UtcNow.AddDays(-rnd.Next(5, 200)),
            };

        db.DatabaseInstances.AddRange(
            Db(budi, "erp-main", DbEngine.PostgreSQL, "16", 100, 5432, true),
            Db(budi, "erp-reporting", DbEngine.PostgreSQL, "16", 250, 5432),
            Db(dewi, "warehouse", DbEngine.SQLServer, "2022", 500, 1433, true),
            Db(rina, "app-cache", DbEngine.Redis, "7.2", 8, 6379),
            Db(tono, "pos-transactions", DbEngine.MySQL, "8.4", 120, 3306, true),
            Db(maya, "features-store", DbEngine.MongoDB, "7.0", 300, 27017),
            Db(maya, "experiment-meta", DbEngine.PostgreSQL, "16", 50, 5432)
        );

        // ---------- Storage ----------
        StorageBucket Bucket(ApplicationUser o, string name, StorageProviderKind p, int quota, double used) =>
            new()
            {
                OwnerId = o.Id, OwnerName = o.FullName, Name = name, Provider = p, QuotaGb = quota, UsedGb = used,
                Endpoint = p switch
                {
                    StorageProviderKind.S3 => $"s3://blazorcloud/{name}",
                    StorageProviderKind.MinIO => $"minio://storage.blazorcloud.local/{name}",
                    StorageProviderKind.AzureBlob => $"https://blazorcloud.blob.core.windows.net/{name}",
                    _ => $"/mnt/storage/{name}",
                },
            };

        db.StorageBuckets.AddRange(
            Bucket(budi, "erp-attachments", StorageProviderKind.MinIO, 500, 213.4),
            Bucket(dewi, "bi-exports", StorageProviderKind.S3, 1000, 640.2),
            Bucket(rina, "build-artifacts", StorageProviderKind.MinIO, 250, 91.7),
            Bucket(maya, "datasets", StorageProviderKind.S3, 5000, 3214.8),
            Bucket(maya, "model-registry", StorageProviderKind.AzureBlob, 2000, 856.1),
            Bucket(tono, "receipts-archive", StorageProviderKind.FileSystem, 300, 122.9)
        );

        // ---------- Kubernetes ----------
        var clusters = new List<KubernetesCluster>
        {
            new()
            {
                OwnerId = budi.Id, OwnerName = budi.FullName, Name = "acme-prod", Version = "1.31",
                Status = ResourceStatus.Running, Provider = CloudProvider.OpenStack,
                ApiEndpoint = "https://acme-prod.k8s.blazorcloud.local:6443",
                CreatedAt = DateTime.UtcNow.AddDays(-90),
                NodePools =
                [
                    new() { Name = "system", VmSize = "m1.large", MinNodes = 2, MaxNodes = 4, CurrentNodes = 2 },
                    new() { Name = "workers", VmSize = "m1.xlarge", MinNodes = 3, MaxNodes = 10, CurrentNodes = 5 },
                ],
                Deployments =
                [
                    new() { Namespace = "erp", Name = "odoo-web", Image = "odoo:17", Replicas = 3, ReadyReplicas = 3 },
                    new() { Namespace = "erp", Name = "odoo-worker", Image = "odoo:17", Replicas = 2, ReadyReplicas = 2 },
                    new() { Namespace = "ingress", Name = "nginx-ingress", Image = "nginx/nginx-ingress:3.4", Replicas = 2, ReadyReplicas = 2 },
                ],
            },
            new()
            {
                OwnerId = maya.Id, OwnerName = maya.FullName, Name = "datalab-gpu", Version = "1.31",
                Status = ResourceStatus.Running, Provider = CloudProvider.BareMetal,
                ApiEndpoint = "https://datalab-gpu.k8s.blazorcloud.local:6443",
                CreatedAt = DateTime.UtcNow.AddDays(-45),
                NodePools =
                [
                    new() { Name = "cpu", VmSize = "m1.xlarge", MinNodes = 1, MaxNodes = 3, CurrentNodes = 2 },
                    new() { Name = "gpu-a100", VmSize = "g1.a100", IsGpu = true, MinNodes = 1, MaxNodes = 4, CurrentNodes = 2 },
                ],
                Deployments =
                [
                    new() { Namespace = "ml", Name = "jupyterhub", Image = "jupyterhub/jupyterhub:5", Replicas = 1, ReadyReplicas = 1 },
                    new() { Namespace = "ml", Name = "mlflow", Image = "ghcr.io/mlflow/mlflow:v2.16", Replicas = 1, ReadyReplicas = 1 },
                    new() { Namespace = "serving", Name = "triton-inference", Image = "nvcr.io/nvidia/tritonserver:24.09", Replicas = 2, ReadyReplicas = 1 },
                ],
            },
            new()
            {
                OwnerId = rina.Id, OwnerName = rina.FullName, Name = "mitra-dev", Version = "1.30",
                Status = ResourceStatus.Running, Provider = CloudProvider.OpenStack,
                ApiEndpoint = "https://mitra-dev.k8s.blazorcloud.local:6443",
                CreatedAt = DateTime.UtcNow.AddDays(-20),
                NodePools = [new() { Name = "default", VmSize = "m1.medium", MinNodes = 1, MaxNodes = 5, CurrentNodes = 3 }],
                Deployments =
                [
                    new() { Namespace = "dev", Name = "api-gateway", Image = "kong:3.7", Replicas = 2, ReadyReplicas = 2 },
                    new() { Namespace = "dev", Name = "backend", Image = "mitra/backend:1.4.2", Replicas = 3, ReadyReplicas = 3 },
                    new() { Namespace = "dev", Name = "frontend", Image = "mitra/frontend:2.1.0", Replicas = 2, ReadyReplicas = 2 },
                ],
            },
        };
        var podStatuses = new[] { "Running", "Running", "Running", "Running", "Pending", "CrashLoopBackOff" };
        foreach (var c in clusters)
            foreach (var d in c.Deployments)
                for (var i = 0; i < d.Replicas; i++)
                    c.Pods.Add(new KubePod
                    {
                        Namespace = d.Namespace, Name = $"{d.Name}-{Guid.NewGuid().ToString()[..5]}",
                        Image = d.Image, NodeName = $"{c.Name}-node-{rnd.Next(1, 4)}",
                        Status = i < d.ReadyReplicas ? "Running" : podStatuses[rnd.Next(podStatuses.Length)],
                        RestartCount = rnd.Next(0, 4), CpuMillicores = rnd.Next(50, 800), MemoryMb = rnd.Next(64, 2048),
                    });
        db.KubernetesClusters.AddRange(clusters);

        // ---------- Container apps + image catalog ----------
        db.ContainerApps.AddRange(
            new ContainerApp { OwnerId = rina.Id, OwnerName = rina.FullName, Name = "docs-site", Image = "nginx", Tag = "1.27", Status = ResourceStatus.Running, Url = "https://docs-site.apps.blazorcloud.local", Replicas = 2 },
            new ContainerApp { OwnerId = budi.Id, OwnerName = budi.FullName, Name = "wiki", Image = "requarks/wiki", Tag = "2.5", Status = ResourceStatus.Running, Url = "https://wiki.apps.blazorcloud.local" },
            new ContainerApp { OwnerId = maya.Id, OwnerName = maya.FullName, Name = "label-studio", Image = "heartexlabs/label-studio", Tag = "latest", Status = ResourceStatus.Running, Url = "https://label.apps.blazorcloud.local", MemoryMb = 1024 }
        );

        db.ContainerImages.AddRange(
            new ContainerImage { Name = "Nginx", Image = "nginx", Description = "High-performance web server & reverse proxy", Category = "Web", Icon = "🌐", Stars = 20100, Official = true },
            new ContainerImage { Name = "PostgreSQL", Image = "postgres", Description = "Advanced open source relational database", Category = "Database", Icon = "🐘", Stars = 14200, Official = true },
            new ContainerImage { Name = "Redis", Image = "redis", Description = "In-memory data store, cache & message broker", Category = "Database", Icon = "🧠", Stars = 13000, Official = true },
            new ContainerImage { Name = "MySQL", Image = "mysql", Description = "Popular open source relational database", Category = "Database", Icon = "🐬", Stars = 15600, Official = true },
            new ContainerImage { Name = "MongoDB", Image = "mongo", Description = "Document-oriented NoSQL database", Category = "Database", Icon = "🍃", Stars = 10400, Official = true },
            new ContainerImage { Name = "RabbitMQ", Image = "rabbitmq", Description = "Message broker with management UI", Category = "Messaging", Icon = "🐇", Stars = 5200, Official = true },
            new ContainerImage { Name = "Apache Kafka", Image = "apache/kafka", Description = "Distributed event streaming platform", Category = "Messaging", Icon = "🌊", Stars = 4100, Official = true },
            new ContainerImage { Name = "Grafana", Image = "grafana/grafana", Description = "Observability dashboards & analytics", Category = "Monitoring", Icon = "📈", Stars = 3300, Official = false },
            new ContainerImage { Name = "Prometheus", Image = "prom/prometheus", Description = "Metrics collection & alerting", Category = "Monitoring", Icon = "🔥", Stars = 2900, Official = false },
            new ContainerImage { Name = "Elasticsearch", Image = "elasticsearch", Description = "Distributed search & analytics engine", Category = "Search", Icon = "🔎", Stars = 6400, Official = true },
            new ContainerImage { Name = "WordPress", Image = "wordpress", Description = "World's most popular CMS", Category = "CMS", Icon = "📝", Stars = 5800, Official = true },
            new ContainerImage { Name = "Ghost", Image = "ghost", Description = "Modern publishing platform", Category = "CMS", Icon = "👻", Stars = 1800, Official = true },
            new ContainerImage { Name = "Node.js", Image = "node", Description = "JavaScript runtime for services & tooling", Category = "Runtime", Icon = "🟩", Stars = 13800, Official = true },
            new ContainerImage { Name = "Python", Image = "python", Description = "Python runtime for apps & data science", Category = "Runtime", Icon = "🐍", Stars = 10100, Official = true },
            new ContainerImage { Name = "MinIO", Image = "minio/minio", Description = "S3-compatible object storage", Category = "Storage", Icon = "🪣", Stars = 1500, Official = false },
            new ContainerImage { Name = "Keycloak", Image = "quay.io/keycloak/keycloak", Description = "Identity & access management", Category = "Security", Icon = "🔐", Stars = 1200, Official = false },
            new ContainerImage { Name = "Jenkins", Image = "jenkins/jenkins", Description = "Automation & CI/CD server", Category = "DevOps", Icon = "🤵", Stars = 3200, Official = false },
            new ContainerImage { Name = "GitLab CE", Image = "gitlab/gitlab-ce", Description = "Complete DevOps platform", Category = "DevOps", Icon = "🦊", Stars = 2500, Official = false },
            new ContainerImage { Name = "Portainer", Image = "portainer/portainer-ce", Description = "Container management UI", Category = "DevOps", Icon = "⚓", Stars = 2600, Official = false },
            new ContainerImage { Name = "Ollama", Image = "ollama/ollama", Description = "Run LLMs locally (Llama, Qwen, Mistral)", Category = "AI", Icon = "🦙", Stars = 1900, Official = false },
            new ContainerImage { Name = "Open WebUI", Image = "ghcr.io/open-webui/open-webui", Description = "Self-hosted AI chat interface", Category = "AI", Icon = "💬", Stars = 1400, Official = false },
            new ContainerImage { Name = "Metabase", Image = "metabase/metabase", Description = "Business intelligence & dashboards", Category = "BI", Icon = "📊", Stars = 1700, Official = false }
        );

        // ---------- App Gallery ----------
        db.AppGalleryItems.AddRange(
            new AppGalleryItem { Name = "Odoo ERP", Category = "ERP", Icon = "🏭", Description = "All-in-one ERP: accounting, inventory, HR, manufacturing", Publisher = "Odoo SA", Version = "17.0", MinVcpu = 4, MinRamGb = 8, PricePerMonth = 1_500_000 },
            new AppGalleryItem { Name = "ERPNext", Category = "ERP", Icon = "⚙️", Description = "Open source ERP built on Frappe framework", Publisher = "Frappe", Version = "15", MinVcpu = 4, MinRamGb = 8, PricePerMonth = 900_000 },
            new AppGalleryItem { Name = "SuiteCRM", Category = "CRM", Icon = "🤝", Description = "Enterprise-class open source CRM", Publisher = "SalesAgility", Version = "8.6", MinVcpu = 2, MinRamGb = 4, PricePerMonth = 600_000 },
            new AppGalleryItem { Name = "EspoCRM", Category = "CRM", Icon = "📇", Description = "Lightweight fast CRM with workflows", Publisher = "EspoCRM", Version = "8.4", MinVcpu = 2, MinRamGb = 4, PricePerMonth = 450_000 },
            new AppGalleryItem { Name = "Metabase BI", Category = "BI", Icon = "📊", Description = "Self-service business intelligence", Publisher = "Metabase", Version = "0.50", MinVcpu = 2, MinRamGb = 8, PricePerMonth = 750_000 },
            new AppGalleryItem { Name = "Apache Superset", Category = "BI", Icon = "📉", Description = "Modern data exploration & visualization", Publisher = "ASF", Version = "4.0", MinVcpu = 4, MinRamGb = 8, PricePerMonth = 800_000 },
            new AppGalleryItem { Name = "JupyterHub", Category = "AI/ML", Icon = "🪐", Description = "Multi-user Jupyter notebooks for data science", Publisher = "Project Jupyter", Version = "5.0", MinVcpu = 4, MinRamGb = 16, PricePerMonth = 1_200_000 },
            new AppGalleryItem { Name = "MLflow", Category = "AI/ML", Icon = "🧪", Description = "ML experiment tracking & model registry", Publisher = "Databricks", Version = "2.16", MinVcpu = 2, MinRamGb = 8, PricePerMonth = 700_000 },
            new AppGalleryItem { Name = "WordPress", Category = "CMS", Icon = "📝", Description = "Website & blog platform", Publisher = "Automattic", Version = "6.6", MinVcpu = 1, MinRamGb = 2, PricePerMonth = 250_000 },
            new AppGalleryItem { Name = "Nextcloud", Category = "Collaboration", Icon = "☁️", Description = "File sharing & collaboration suite", Publisher = "Nextcloud GmbH", Version = "29", MinVcpu = 2, MinRamGb = 4, PricePerMonth = 500_000 },
            new AppGalleryItem { Name = "GitLab CE", Category = "DevOps", Icon = "🦊", Description = "Git repos, CI/CD, issue tracking", Publisher = "GitLab Inc", Version = "17.4", MinVcpu = 4, MinRamGb = 8, PricePerMonth = 1_000_000 },
            new AppGalleryItem { Name = "Mattermost", Category = "Collaboration", Icon = "💬", Description = "Secure team messaging", Publisher = "Mattermost", Version = "9.11", MinVcpu = 2, MinRamGb = 4, PricePerMonth = 400_000 },
            new AppGalleryItem { Name = "RetailPOS Suite", Category = "Retail", Icon = "🛒", Description = "Point-of-sale backend with inventory sync", Publisher = "RetailHub", Version = "3.2", MinVcpu = 4, MinRamGb = 8, PricePerMonth = 850_000 },
            new AppGalleryItem { Name = "Moodle LMS", Category = "Education", Icon = "🎓", Description = "Learning management system", Publisher = "Moodle HQ", Version = "4.5", MinVcpu = 2, MinRamGb = 4, PricePerMonth = 550_000 },
            new AppGalleryItem { Name = "n8n", Category = "Automation", Icon = "🔗", Description = "Workflow automation (self-hosted Zapier alternative)", Publisher = "n8n GmbH", Version = "1.60", MinVcpu = 2, MinRamGb = 4, PricePerMonth = 350_000 }
        );

        // ---------- Pricing ----------
        db.ServicePrices.AddRange(
            new ServicePrice { ServiceCode = "vm.m1.small", DisplayName = "VM m1.small (1 vCPU, 2GB)", Category = "Compute", Unit = "hour", PricePerUnit = 600 },
            new ServicePrice { ServiceCode = "vm.m1.medium", DisplayName = "VM m1.medium (2 vCPU, 4-8GB)", Category = "Compute", Unit = "hour", PricePerUnit = 1200 },
            new ServicePrice { ServiceCode = "vm.m1.large", DisplayName = "VM m1.large (4 vCPU, 16GB)", Category = "Compute", Unit = "hour", PricePerUnit = 2400 },
            new ServicePrice { ServiceCode = "vm.m1.xlarge", DisplayName = "VM m1.xlarge (8 vCPU, 32-64GB)", Category = "Compute", Unit = "hour", PricePerUnit = 4800 },
            new ServicePrice { ServiceCode = "gpu.t4", DisplayName = "GPU NVIDIA T4", Category = "GPU", Unit = "hour", PricePerUnit = 8000 },
            new ServicePrice { ServiceCode = "gpu.l4", DisplayName = "GPU NVIDIA L4", Category = "GPU", Unit = "hour", PricePerUnit = 12000 },
            new ServicePrice { ServiceCode = "gpu.a100", DisplayName = "GPU NVIDIA A100 80GB", Category = "GPU", Unit = "hour", PricePerUnit = 45000 },
            new ServicePrice { ServiceCode = "gpu.mi300", DisplayName = "GPU AMD MI300X", Category = "GPU", Unit = "hour", PricePerUnit = 40000 },
            new ServicePrice { ServiceCode = "db.postgres", DisplayName = "Managed PostgreSQL", Category = "Database", Unit = "hour", PricePerUnit = 1800 },
            new ServicePrice { ServiceCode = "db.mysql", DisplayName = "Managed MySQL/MariaDB", Category = "Database", Unit = "hour", PricePerUnit = 1600 },
            new ServicePrice { ServiceCode = "db.sqlserver", DisplayName = "Managed SQL Server", Category = "Database", Unit = "hour", PricePerUnit = 3500 },
            new ServicePrice { ServiceCode = "db.mongodb", DisplayName = "Managed MongoDB", Category = "Database", Unit = "hour", PricePerUnit = 2000 },
            new ServicePrice { ServiceCode = "db.redis", DisplayName = "Managed Redis", Category = "Database", Unit = "hour", PricePerUnit = 900 },
            new ServicePrice { ServiceCode = "storage.gb", DisplayName = "Object/Block Storage", Category = "Storage", Unit = "GB-month", PricePerUnit = 1500 },
            new ServicePrice { ServiceCode = "k8s.cluster", DisplayName = "K8s Control Plane", Category = "Kubernetes", Unit = "hour", PricePerUnit = 3000 },
            new ServicePrice { ServiceCode = "k8s.node", DisplayName = "K8s Worker Node", Category = "Kubernetes", Unit = "hour", PricePerUnit = 2400 },
            new ServicePrice { ServiceCode = "containerapp", DisplayName = "Container App (0.5 vCPU)", Category = "Containers", Unit = "hour", PricePerUnit = 500 },
            new ServicePrice { ServiceCode = "ai.tokens.1k", DisplayName = "LLM API per 1K tokens", Category = "AI", Unit = "1K tokens", PricePerUnit = 30 },
            new ServicePrice { ServiceCode = "ai.embedding.1k", DisplayName = "Embeddings per 1K tokens", Category = "AI", Unit = "1K tokens", PricePerUnit = 4 },
            new ServicePrice { ServiceCode = "ai.ocr.page", DisplayName = "OCR per page", Category = "AI", Unit = "page", PricePerUnit = 250 },
            new ServicePrice { ServiceCode = "ai.speech.minute", DisplayName = "Speech (STT/TTS) per minute", Category = "AI", Unit = "minute", PricePerUnit = 700 },
            new ServicePrice { ServiceCode = "ai.image", DisplayName = "Image generation per image", Category = "AI", Unit = "image", PricePerUnit = 1500 },
            new ServicePrice { ServiceCode = "ai.music.minute", DisplayName = "Music generation per minute", Category = "AI", Unit = "minute", PricePerUnit = 5000 }
        );

        // ---------- Quotas ----------
        foreach (var u in created.Values)
            db.UserQuotas.Add(new UserQuota
            {
                OwnerId = u.Id,
                MaxVms = u.TenantName == "datalab" ? 20 : 10,
                MaxGpus = u.TenantName == "datalab" ? 8 : 2,
                MonthlyBudget = u.TenantName == "datalab" ? 60_000_000 : 15_000_000,
            });

        // ---------- Usage / billing (last 30 days) ----------
        var usageDefs = new (ApplicationUser U, string Code, string Res, double QtyPerDay, string Unit)[]
        {
            (budi, "vm.m1.xlarge", "erp-prod-01", 24, "hour"),
            (budi, "db.postgres", "erp-main", 24, "hour"),
            (budi, "k8s.cluster", "acme-prod", 24, "hour"),
            (budi, "k8s.node", "acme-prod (7 nodes)", 168, "hour"),
            (dewi, "vm.m1.xlarge", "bi-warehouse", 24, "hour"),
            (dewi, "db.sqlserver", "warehouse", 24, "hour"),
            (dewi, "storage.gb", "bi-exports", 640, "GB-month"),
            (maya, "gpu.a100", "ml-train-a100 (2x)", 30, "hour"),
            (maya, "gpu.t4", "ml-infer-t4", 24, "hour"),
            (maya, "storage.gb", "datasets", 3200, "GB-month"),
            (maya, "ai.tokens.1k", "LLM API", 850, "1K tokens"),
            (rina, "vm.m1.large", "ci-runner-01", 16, "hour"),
            (rina, "k8s.cluster", "mitra-dev", 24, "hour"),
            (tono, "vm.m1.large", "pos-backend", 24, "hour"),
            (tono, "db.mysql", "pos-transactions", 24, "hour"),
        };
        var prices = db.ServicePrices.Local.ToDictionary(p => p.ServiceCode, p => p.PricePerUnit);
        for (var day = 30; day >= 1; day--)
        {
            var start = DateTime.UtcNow.Date.AddDays(-day);
            foreach (var (u, code, res, qty, unit) in usageDefs)
            {
                var q = unit == "GB-month" ? qty / 30.0 : qty * (0.85 + rnd.NextDouble() * 0.3);
                db.UsageRecords.Add(new UsageRecord
                {
                    OwnerId = u.Id, OwnerName = u.FullName, ServiceCode = code, ResourceName = res,
                    Quantity = Math.Round(q, 2), Unit = unit,
                    Cost = Math.Round((decimal)q * prices[code], 0),
                    PeriodStart = start, PeriodEnd = start.AddDays(1),
                });
            }
        }

        // ---------- Tickets ----------
        Ticket T(ApplicationUser o, string num, string title, string desc, TicketStatus st, TicketPriority pr, string cat, int daysAgo, params (string author, string body)[] comments)
        {
            var t = new Ticket
            {
                Number = num, Title = title, Description = desc, Status = st, Priority = pr, Category = cat,
                CreatedById = o.Id, CreatedByName = o.FullName,
                AssignedTo = st == TicketStatus.Open ? null : "Oscar Operator",
                CreatedAt = DateTime.UtcNow.AddDays(-daysAgo), UpdatedAt = DateTime.UtcNow.AddDays(-daysAgo + 1),
            };
            foreach (var (a, bdy) in comments)
                t.Comments.Add(new TicketComment { AuthorName = a, Body = bdy, CreatedAt = t.CreatedAt.AddHours(rnd.Next(1, 40)) });
            return t;
        }

        db.Tickets.AddRange(
            T(budi, "TCK-1001", "VM erp-prod-01 lambat saat closing bulanan", "CPU spike ke 100% setiap akhir bulan saat proses closing. Mohon rekomendasi scaling.", TicketStatus.InProgress, TicketPriority.High, "Compute", 6,
                ("Oscar Operator", "Kami melihat pattern CPU steal time. Disarankan upgrade ke m1.2xlarge atau aktifkan autoscaling."),
                ("Budi Santoso", "Tolong estimasi biayanya juga ya.")),
            T(dewi, "TCK-1002", "Restore backup warehouse ke staging", "Butuh restore backup tanggal 12 ke environment staging untuk audit.", TicketStatus.Resolved, TicketPriority.Medium, "Database", 10,
                ("Oscar Operator", "Restore selesai, endpoint staging: warehouse-stg.db.blazorcloud.local")),
            T(maya, "TCK-1003", "Kuota GPU A100 ingin ditambah", "Training LLM 70B butuh 4x A100, kuota sekarang hanya 2.", TicketStatus.WaitingCustomer, TicketPriority.High, "GPU", 4,
                ("Oscar Operator", "Approval budget diperlukan dari tenant admin. Sudah kami email.")),
            T(rina, "TCK-1004", "CrashLoopBackOff pada pod backend", "Pod backend di cluster mitra-dev restart terus setelah deploy 1.4.2.", TicketStatus.Open, TicketPriority.Critical, "Kubernetes", 1),
            T(tono, "TCK-1005", "Tagihan bulan lalu tidak sesuai estimasi", "Ada charge storage yang tidak dikenali sebesar 1.2jt.", TicketStatus.InProgress, TicketPriority.Medium, "Billing", 3,
                ("Oscar Operator", "Sedang kami audit, kemungkinan dari snapshot otomatis.")),
            T(budi, "TCK-1006", "Request whitelisting IP kantor baru", "Mohon whitelist 103.28.114.0/24 untuk akses DB.", TicketStatus.Resolved, TicketPriority.Low, "Network", 15,
                ("Oscar Operator", "Sudah ditambahkan ke security group erp-db.")),
            T(dewi, "TCK-1007", "Metabase tidak bisa connect ke warehouse", "Setelah maintenance kemarin dashboard BI blank.", TicketStatus.Closed, TicketPriority.High, "Database", 20,
                ("Oscar Operator", "Password rotasi otomatis, connection string sudah diupdate."),
                ("Dewi Lestari", "Sudah normal kembali, terima kasih.")),
            T(maya, "TCK-1008", "Mohon install driver ROCm terbaru", "VM render-mi300 butuh ROCm 6.2 untuk framework baru.", TicketStatus.Open, TicketPriority.Medium, "GPU", 2),
            T(tono, "TCK-1009", "Setup replica MySQL untuk laporan", "Query laporan mengganggu transaksi POS, butuh read replica.", TicketStatus.Open, TicketPriority.Medium, "Database", 1),
            T(rina, "TCK-1010", "SSO integrasi dengan Keycloak", "Ingin login portal menggunakan Keycloak tenant kami.", TicketStatus.Open, TicketPriority.Low, "Security", 5)
        );

        // ---------- Script templates ----------
        db.ScriptTemplates.AddRange(
            new ScriptTemplate
            {
                Name = "Provision VM (OpenStack)", Language = ScriptLanguage.CSharp, Category = "Provisioning",
                Description = "Create a VM via the BlazorCloud API / OpenStack Nova.",
                Code = """
// Globals: Cloud (ICloudOps) — provision resources through the platform.
var vm = await Cloud.CreateVmAsync(name: "demo-from-script", flavor: "m1.medium", image: "ubuntu-24.04");
Log($"VM {vm.Name} -> {vm.Status}, IP {vm.IpAddress}");
""",
            },
            new ScriptTemplate
            {
                Name = "Bulk stop idle VMs", Language = ScriptLanguage.CSharp, Category = "Cost Optimization",
                Description = "Stop every VM whose average CPU is below 5% (simulated metric).",
                Code = """
var vms = await Cloud.ListVmsAsync();
foreach (var vm in vms.Where(v => v.Status == "Running"))
{
    var cpu = Cloud.GetCpuUsage(vm.Name);
    if (cpu < 5) { await Cloud.StopVmAsync(vm.Name); Log($"Stopped idle VM {vm.Name} (cpu {cpu:F1}%)"); }
    else Log($"Keep {vm.Name} (cpu {cpu:F1}%)");
}
""",
            },
            new ScriptTemplate
            {
                Name = "Database backup rotation", Language = ScriptLanguage.Python, Category = "Database",
                Description = "Trigger backup for all managed databases and prune old backups.",
                Code = """
# Runs against the BlazorCloud REST API
import requests, datetime
API = "http://localhost:5000/api"
dbs = requests.get(f"{API}/databases").json()
for db in dbs:
    r = requests.post(f"{API}/databases/{db['id']}/backup")
    print(f"backup {db['name']}: {r.status_code}")
print("rotation done", datetime.datetime.now().isoformat())
""",
            },
            new ScriptTemplate
            {
                Name = "Scale K8s node pool", Language = ScriptLanguage.JavaScript, Category = "Kubernetes",
                Description = "Scale a node pool up before peak hours.",
                Code = """
// Runs against the BlazorCloud REST API
const API = "http://localhost:5000/api";
const clusters = await (await fetch(`${API}/k8s/clusters`)).json();
for (const c of clusters) {
  console.log(`cluster ${c.name}: ${c.status}`);
}
// scale first cluster's worker pool to 6 nodes
// await fetch(`${API}/k8s/clusters/${clusters[0].id}/scale?nodes=6`, {method:"POST"});
""",
            },
            new ScriptTemplate
            {
                Name = "Storage usage report", Language = ScriptLanguage.CSharp, Category = "Reporting",
                Description = "Print storage consumption per bucket with quota alerts.",
                Code = """
var buckets = await Cloud.ListBucketsAsync();
foreach (var b in buckets)
{
    var pct = b.UsedGb / b.QuotaGb * 100;
    Log($"{b.Name,-20} {b.UsedGb,8:F1}/{b.QuotaGb} GB ({pct:F0}%)" + (pct > 80 ? "  ⚠ NEAR QUOTA" : ""));
}
""",
            },
            new ScriptTemplate
            {
                Name = "Restart CrashLoopBackOff pods", Language = ScriptLanguage.CSharp, Category = "Kubernetes",
                Description = "Find and restart pods stuck in CrashLoopBackOff.",
                Code = """
var pods = await Cloud.ListPodsAsync(status: "CrashLoopBackOff");
foreach (var p in pods) { await Cloud.RestartPodAsync(p.Name); Log($"Restarted {p.Namespace}/{p.Name}"); }
if (!pods.Any()) Log("No CrashLoopBackOff pods found 🎉");
""",
            },
            new ScriptTemplate
            {
                Name = "Cost anomaly detector", Language = ScriptLanguage.Python, Category = "Billing",
                Description = "Compare today's spend vs 7-day average per service.",
                Code = """
import requests, statistics
API = "http://localhost:5000/api"
usage = requests.get(f"{API}/billing/usage?days=8").json()
by_day = {}
for u in usage:
    by_day.setdefault(u['periodStart'][:10], 0)
    by_day[u['periodStart'][:10]] += u['cost']
days = sorted(by_day)
avg = statistics.mean(by_day[d] for d in days[:-1])
today = by_day[days[-1]]
print(f"7d avg: {avg:,.0f} IDR, today: {today:,.0f} IDR")
if today > avg * 1.3: print("⚠ ANOMALY: today's cost 30% above average!")
""",
            },
            new ScriptTemplate
            {
                Name = "Security group audit", Language = ScriptLanguage.CSharp, Category = "Security",
                Description = "List VMs with public IPs and flag wide-open ports (simulated).",
                Code = """
var vms = await Cloud.ListVmsAsync();
foreach (var vm in vms)
    Log($"{vm.Name,-18} {vm.IpAddress,-15} SSH:{(vm.Name.GetHashCode() % 3 == 0 ? "0.0.0.0/0 ⚠" : "office-only ✓")}");
""",
            },
            new ScriptTemplate
            {
                Name = "GPU utilization report", Language = ScriptLanguage.Python, Category = "GPU",
                Description = "Report GPU usage and estimated waste per GPU VM.",
                Code = """
import requests
API = "http://localhost:5000/api"
vms = [v for v in requests.get(f"{API}/vms").json() if v['gpuCount'] > 0]
for v in vms:
    print(f"{v['name']:20s} {v['gpuModel']:22s} x{v['gpuCount']}  status={v['status']}")
""",
            },
            new ScriptTemplate
            {
                Name = "Cleanup stopped container apps", Language = ScriptLanguage.JavaScript, Category = "Containers",
                Description = "Delete container apps that have been stopped for more than 7 days.",
                Code = """
const API = "http://localhost:5000/api";
const apps = await (await fetch(`${API}/containerapps`)).json();
const stopped = apps.filter(a => a.status === "Stopped");
console.log(`${stopped.length} stopped apps found`);
// for (const a of stopped) await fetch(`${API}/containerapps/${a.id}`, {method:"DELETE"});
""",
            },
            new ScriptTemplate
            {
                Name = "Snapshot all databases (DR)", Language = ScriptLanguage.CSharp, Category = "Disaster Recovery",
                Description = "Trigger a coordinated backup of every managed database for disaster recovery.",
                Code = """
var vms = await Cloud.ListVmsAsync();
Log($"Preparing DR snapshot across fleet ({vms.Count} VMs)...");
foreach (var b in await Cloud.ListBucketsAsync())
    Log($"  storage {b.Name}: {b.UsedGb:F1} GB to be included in snapshot");
Log("DR snapshot plan ready. Run backup_database via assistant for each DB, or schedule nightly.");
""",
            },
            new ScriptTemplate
            {
                Name = "Nightly autoscale schedule", Language = ScriptLanguage.CSharp, Category = "Cost Optimization",
                Description = "Scale down non-production VMs at night to save cost, based on name convention.",
                Code = """
var vms = await Cloud.ListVmsAsync();
var hour = DateTime.Now.Hour;
foreach (var vm in vms.Where(v => v.Name.Contains("dev") || v.Name.Contains("staging")))
{
    if (hour >= 20 || hour < 6)
    {
        if (vm.Status == "Running") { await Cloud.StopVmAsync(vm.Name); Log($"🌙 night: stopped {vm.Name}"); }
    }
    else Log($"☀️ business hours: keep {vm.Name}");
}
""",
            },
            new ScriptTemplate
            {
                Name = "Orphaned resource finder", Language = ScriptLanguage.Python, Category = "Cost Optimization",
                Description = "Find VMs & buckets that look unused (stopped/low usage) to reclaim cost.",
                Code = """
import requests
API = "http://localhost:5000/api"
vms = requests.get(f"{API}/vms").json()
orphans = [v for v in vms if v['status'] == 'Stopped']
print(f"Stopped VMs (potential orphans): {len(orphans)}")
for v in orphans:
    print(f"  - {v['name']} ({v['flavor']}) idle")
buckets = requests.get(f"{API}/storage").json()
for b in buckets:
    pct = b['usedGb'] / b['quotaGb'] * 100 if b['quotaGb'] else 0
    if pct < 5: print(f"  - bucket {b['name']} nearly empty ({pct:.1f}%)")
""",
            },
            new ScriptTemplate
            {
                Name = "Network security audit", Language = ScriptLanguage.CSharp, Category = "Security",
                Description = "Audit exposed VMs and flag those needing firewall review.",
                Code = """
var vms = await Cloud.ListVmsAsync();
int flagged = 0;
foreach (var vm in vms.Where(v => v.Status == "Running"))
{
    bool exposed = Math.Abs(vm.Name.GetHashCode()) % 4 == 0;
    if (exposed) { Log($"⚠ {vm.Name} ({vm.IpAddress}) has 0.0.0.0/0 ingress — restrict to office CIDR"); flagged++; }
}
Log(flagged == 0 ? "✅ No wide-open security groups found." : $"{flagged} VM(s) need firewall review.");
""",
            },
            new ScriptTemplate
            {
                Name = "TLS certificate expiry check", Language = ScriptLanguage.Python, Category = "Security",
                Description = "Check TLS certificate expiry for public endpoints and warn if < 30 days.",
                Code = """
import ssl, socket, datetime
hosts = ["docs-site.apps.blazorcloud.local", "wiki.apps.blazorcloud.local"]
for host in hosts:
    try:
        ctx = ssl.create_default_context()
        with ctx.wrap_socket(socket.socket(), server_hostname=host) as s:
            s.settimeout(3); s.connect((host, 443))
            exp = datetime.datetime.strptime(s.getpeercert()['notAfter'], '%b %d %H:%M:%S %Y %Z')
            days = (exp - datetime.datetime.utcnow()).days
            print(f"{host}: {days} days left" + (" ⚠ RENEW SOON" if days < 30 else ""))
    except Exception as e:
        print(f"{host}: check skipped ({e})")
""",
            },
            new ScriptTemplate
            {
                Name = "Load test an endpoint", Language = ScriptLanguage.JavaScript, Category = "Performance",
                Description = "Fire N concurrent requests at an endpoint and report latency percentiles.",
                Code = """
const url = "http://localhost:5000/api/vms";
const N = 50;
const times = [];
await Promise.all([...Array(N)].map(async () => {
  const t0 = performance.now();
  await fetch(url);
  times.push(performance.now() - t0);
}));
times.sort((a, b) => a - b);
const p = q => times[Math.floor(q * times.length)].toFixed(1);
console.log(`${N} requests — p50=${p(0.5)}ms p90=${p(0.9)}ms p99=${p(0.99)}ms max=${times[times.length-1].toFixed(1)}ms`);
""",
            },
            new ScriptTemplate
            {
                Name = "Kubernetes health report", Language = ScriptLanguage.CSharp, Category = "Kubernetes",
                Description = "Summarize cluster health: unhealthy pods and restart hotspots.",
                Code = """
var pods = await Cloud.ListPodsAsync();
var unhealthy = pods.Where(p => p.Status != "Running").ToList();
Log($"Total pods: {pods.Count}, unhealthy: {unhealthy.Count}");
foreach (var p in unhealthy) Log($"  ⚠ {p.Namespace}/{p.Name}: {p.Status}");
Log(unhealthy.Count == 0 ? "✅ All pods healthy" : "Consider restarting or checking logs.");
""",
            },
            new ScriptTemplate
            {
                Name = "Multi-cloud inventory export", Language = ScriptLanguage.Python, Category = "Reporting",
                Description = "Export a CSV inventory of all compute resources across providers.",
                Code = """
import requests, csv, io
API = "http://localhost:5000/api"
vms = requests.get(f"{API}/vms").json()
buf = io.StringIO()
w = csv.writer(buf)
w.writerow(["name", "status", "flavor", "vcpu", "ram_gb", "gpu", "region"])
for v in vms:
    w.writerow([v['name'], v['status'], v['flavor'], v['vcpus'], v['ramGb'], v['gpuCount'], v['region']])
print(buf.getvalue())
print(f"# {len(vms)} resources exported")
""",
            },
            new ScriptTemplate
            {
                Name = "Budget forecast", Language = ScriptLanguage.Python, Category = "Billing",
                Description = "Project end-of-month spend from usage-to-date.",
                Code = """
import requests, datetime
API = "http://localhost:5000/api"
usage = requests.get(f"{API}/billing/usage?days=31").json()
total = sum(u['cost'] for u in usage)
day = datetime.datetime.now().day
projected = total / max(day, 1) * 30
print(f"Spend so far: Rp {total:,.0f}")
print(f"Projected month-end: Rp {projected:,.0f}")
""",
            },
            new ScriptTemplate
            {
                Name = "Chaos test: kill a random pod", Language = ScriptLanguage.CSharp, Category = "Reliability",
                Description = "Chaos engineering — restart a random pod to test self-healing.",
                Code = """
var pods = await Cloud.ListPodsAsync(status: "Running");
if (!pods.Any()) { Log("No running pods to target."); return; }
var victim = pods[new Random().Next(pods.Count)];
Log($"💥 Chaos: restarting {victim.Namespace}/{victim.Name}");
await Cloud.RestartPodAsync(victim.Name);
Log("Observe whether the deployment self-heals and traffic recovers.");
""",
            },
            new ScriptTemplate
            {
                Name = "Tag & naming governance", Language = ScriptLanguage.CSharp, Category = "Governance",
                Description = "Flag resources that violate naming conventions (env prefix required).",
                Code = """
var valid = new[] { "prod-", "staging-", "dev-", "erp-", "ml-", "bi-", "ci-", "web-", "pos-", "render-", "notebook-" };
foreach (var vm in await Cloud.ListVmsAsync())
{
    bool ok = valid.Any(p => vm.Name.StartsWith(p));
    Log($"{(ok ? "✓" : "✗ NON-COMPLIANT")} {vm.Name}");
}
""",
            },
            new ScriptTemplate
            {
                Name = "Endpoint uptime probe", Language = ScriptLanguage.JavaScript, Category = "Monitoring",
                Description = "Probe a list of endpoints and report which are up.",
                Code = """
const API = "http://localhost:5000/api";
const apps = await (await fetch(`${API}/containerapps`)).json();
for (const a of apps) {
  const up = a.status === "Running";
  console.log(`${up ? "🟢" : "🔴"} ${a.name} — ${a.url}`);
}
""",
            },
            new ScriptTemplate
            {
                Name = "Storage quota alert", Language = ScriptLanguage.Python, Category = "Monitoring",
                Description = "Alert on buckets exceeding 80% of their quota.",
                Code = """
import requests
API = "http://localhost:5000/api"
for b in requests.get(f"{API}/storage").json():
    pct = b['usedGb'] / b['quotaGb'] * 100 if b['quotaGb'] else 0
    flag = " ⚠ NEAR QUOTA" if pct > 80 else ""
    print(f"{b['name']:20s} {pct:5.1f}%{flag}")
""",
            }
        );

        // ---------- Simulated events ----------
        var eventSeed = new (string type, string res, SimEventType e, string sev, string msg, int hoursAgo)[]
        {
            ("VM", "erp-prod-01", SimEventType.Scaling, "info", "CPU 92% selama 10 menit — rekomendasi scale up ke m1.2xlarge", 2),
            ("K8s", "acme-prod", SimEventType.Scaling, "info", "Node pool 'workers' autoscaled 4 → 5 nodes", 5),
            ("K8s", "mitra-dev", SimEventType.Error, "critical", "Pod backend-x CrashLoopBackOff (exit code 137, OOMKilled)", 8),
            ("Database", "warehouse", SimEventType.Backup, "info", "Backup otomatis selesai (487 GB, durasi 22m)", 12),
            ("VM", "ml-train-a100", SimEventType.Info, "info", "GPU utilization 98% — training job berjalan normal", 3),
            ("Storage", "datasets", SimEventType.Info, "warning", "Bucket mencapai 64% quota (3.2/5.0 TB)", 24),
            ("Database", "pos-transactions", SimEventType.Failover, "warning", "Failover ke replica berhasil dalam 8 detik (primary unresponsive)", 30),
            ("VM", "web-frontend", SimEventType.Downtime, "critical", "Instance unreachable selama 3 menit — sudah pulih otomatis", 48),
            ("K8s", "datalab-gpu", SimEventType.Info, "info", "Triton inference: 1/2 replicas ready — image pull in progress", 1),
            ("Platform", "billing", SimEventType.Security, "warning", "3 kali percobaan login gagal untuk akun operator@blazorcloud.io", 6),
        };
        foreach (var (type, res, e, sev, msg, hoursAgo) in eventSeed)
            db.ResourceEvents.Add(new ResourceEvent { ResourceType = type, ResourceName = res, EventType = e, Severity = sev, Message = msg, Timestamp = DateTime.UtcNow.AddHours(-hoursAgo) });

        // ---------- Audit trail ----------
        var auditSeed = new (string user, string action, string cat, string details, int hoursAgo)[]
        {
            ("admin@blazorcloud.io", "UpdatePrice", "Billing", "gpu.a100: 42000 → 45000 IDR/hour", 72),
            ("budi@acme.co.id", "CreateVm", "Compute", "erp-staging (m1.large) di region id-jkt-1", 96),
            ("maya@datalab.ai", "CreateVm", "GPU", "ml-train-a100 dengan 2x NVIDIA A100", 120),
            ("rina@mitra.dev", "CreateCluster", "Kubernetes", "mitra-dev (1.30, OpenStack) 1 node pool", 480),
            ("operator@blazorcloud.io", "ResolveTicket", "Support", "TCK-1002 restore backup warehouse", 216),
            ("dewi@nusatech.id", "CreateBucket", "Storage", "bi-exports (S3, 1TB quota)", 700),
            ("admin@blazorcloud.io", "AssignRole", "Security", "operator@blazorcloud.io → Operator", 1400),
            ("tono@retailhub.id", "ScaleDatabase", "Database", "pos-transactions autoscale enabled", 60),
        };
        foreach (var (user, action, cat, details, hoursAgo) in auditSeed)
            db.AuditLogs.Add(new AuditLog { UserName = user, Action = action, Category = cat, Details = details, Mode = OperationMode.Simulator, IpAddress = "103.28.114.21", Timestamp = DateTime.UtcNow.AddHours(-hoursAgo) });

        // ---------- Payment transactions ----------
        PaymentTransaction Pay(ApplicationUser o, string inv, decimal amount, string desc, PayProvider prov, PaymentStatus st, int daysAgo, string? via = null) =>
            new()
            {
                InvoiceNumber = inv, OwnerId = o.Id, OwnerName = o.FullName, Amount = amount, Description = desc,
                Provider = prov, Status = st, Simulated = true, ExternalId = $"sim-{inv.ToLowerInvariant()}",
                CreatedAt = DateTime.UtcNow.AddDays(-daysAgo),
                PaidAt = st == PaymentStatus.Paid ? DateTime.UtcNow.AddDays(-daysAgo).AddHours(3) : null,
                PaidVia = st == PaymentStatus.Paid ? via ?? "va_bca (sim)" : null,
            };

        var payments = new List<PaymentTransaction>
        {
            Pay(budi, "INV-202606-1001", 42_350_000, "Tagihan cloud Juni 2026 (acme)", PayProvider.Midtrans, PaymentStatus.Paid, 40, "gopay (sim)"),
            Pay(dewi, "INV-202606-1002", 28_780_000, "Tagihan cloud Juni 2026 (nusatech)", PayProvider.Xendit, PaymentStatus.Paid, 38, "va_mandiri (sim)"),
            Pay(maya, "INV-202606-1003", 96_400_000, "Tagihan cloud Juni 2026 (datalab, GPU)", PayProvider.Stripe, PaymentStatus.Paid, 37, "card (sim)"),
            Pay(tono, "INV-202606-1004", 12_150_000, "Tagihan cloud Juni 2026 (retailhub)", PayProvider.BankTransfer, PaymentStatus.Paid, 35, "transfer manual"),
            Pay(rina, "INV-202607-1005", 9_800_000, "Tagihan cloud Juli 2026 (mitra)", PayProvider.Midtrans, PaymentStatus.Pending, 3),
            Pay(maya, "INV-202607-1006", 5_000_000, "Top-up saldo GPU credits", PayProvider.PayPal, PaymentStatus.Pending, 1),
            Pay(budi, "INV-202605-0901", 39_900_000, "Tagihan cloud Mei 2026 (acme)", PayProvider.Midtrans, PaymentStatus.Expired, 70),
        };
        foreach (var p in payments.Where(p => p.Status == PaymentStatus.Pending))
            p.PaymentUrl = $"/payments/pay/{p.Id}";
        db.PaymentTransactions.AddRange(payments);

        // ---------- Welcome chat session ----------
        var welcome = new ChatSession { OwnerId = admin.Id, Title = "Selamat datang di Clippy Cloud" };
        welcome.Messages.Add(new ChatMessage
        {
            Role = ChatRole.Assistant,
            Content = "Halo! 👋 Saya **Clippy Cloud**, AI assistant portal ini.\n\nSaya bisa membantu:\n\n| Kemampuan | Contoh perintah |\n|---|---|\n| Provisioning | *\"Buatkan VM Ubuntu 4 vCPU untuk staging\"* |\n| Monitoring | *\"Cek status semua cluster Kubernetes\"* |\n| Billing | *\"Berapa biaya bulan ini?\"* |\n| Ticketing | *\"Buat tiket: DB production lambat\"* |\n| Knowledge | *\"Bagaimana cara mengaktifkan autoscaling?\"* |\n\nSilakan tanya apa saja!",
        });
        db.ChatSessions.Add(welcome);

        await db.SaveChangesAsync();
    }
}
