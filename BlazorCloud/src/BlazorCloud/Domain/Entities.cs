using Microsoft.AspNetCore.Identity;

namespace BlazorCloud.Domain;

public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = "";
    public string TenantName { get; set; } = "default";
    public bool IsTenantAdmin { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>JSON blob of assistant contextual-memory preferences.</summary>
    public string AssistantMemory { get; set; } = "{}";
}

public class VirtualMachine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string OwnerId { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public string Image { get; set; } = "ubuntu-24.04";
    public string? AppTemplate { get; set; }          // from App Gallery (ERP, CRM, BI...)
    public string Flavor { get; set; } = "m1.medium";
    public int Vcpus { get; set; } = 2;
    public int RamGb { get; set; } = 4;
    public int DiskGb { get; set; } = 50;
    public ResourceStatus Status { get; set; } = ResourceStatus.Provisioning;
    public string IpAddress { get; set; } = "";
    public string Region { get; set; } = "id-jkt-1";
    public GpuVendor GpuVendor { get; set; } = GpuVendor.None;
    public string? GpuModel { get; set; }
    public int GpuCount { get; set; }
    public bool IsGpu => GpuVendor != GpuVendor.None;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class DatabaseInstance
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string OwnerId { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public DbEngine Engine { get; set; } = DbEngine.PostgreSQL;
    public string Version { get; set; } = "16";
    public ResourceStatus Status { get; set; } = ResourceStatus.Provisioning;
    public int SizeGb { get; set; } = 20;
    public int Vcpus { get; set; } = 2;
    public int RamGb { get; set; } = 4;
    public bool BackupEnabled { get; set; } = true;
    public DateTime? LastBackupAt { get; set; }
    public bool AutoScale { get; set; }
    public string Endpoint { get; set; } = "";
    public int Port { get; set; }
    public string Region { get; set; } = "id-jkt-1";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class StorageBucket
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string OwnerId { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public StorageProviderKind Provider { get; set; } = StorageProviderKind.MinIO;
    public int QuotaGb { get; set; } = 100;
    public double UsedGb { get; set; }
    public ResourceStatus Status { get; set; } = ResourceStatus.Running;
    public string Endpoint { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class KubernetesCluster
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string OwnerId { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public string Version { get; set; } = "1.31";
    public ResourceStatus Status { get; set; } = ResourceStatus.Provisioning;
    public CloudProvider Provider { get; set; } = CloudProvider.OpenStack;
    public string Region { get; set; } = "id-jkt-1";
    public string ApiEndpoint { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<NodePool> NodePools { get; set; } = [];
    public List<KubeDeployment> Deployments { get; set; } = [];
    public List<KubePod> Pods { get; set; } = [];
}

public class NodePool
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClusterId { get; set; }
    public string Name { get; set; } = "default";
    public string VmSize { get; set; } = "m1.large";
    public bool IsGpu { get; set; }
    public int MinNodes { get; set; } = 1;
    public int MaxNodes { get; set; } = 5;
    public int CurrentNodes { get; set; } = 2;
    public bool AutoScale { get; set; } = true;
}

public class KubeDeployment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClusterId { get; set; }
    public string Namespace { get; set; } = "default";
    public string Name { get; set; } = "";
    public string Image { get; set; } = "";
    public int Replicas { get; set; } = 1;
    public int ReadyReplicas { get; set; } = 1;
}

public class KubePod
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClusterId { get; set; }
    public string Namespace { get; set; } = "default";
    public string Name { get; set; } = "";
    public string Image { get; set; } = "";
    public string NodeName { get; set; } = "";
    public string Status { get; set; } = "Running";
    public int RestartCount { get; set; }
    public int CpuMillicores { get; set; } = 100;
    public int MemoryMb { get; set; } = 128;
}

public class ContainerApp
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string OwnerId { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public string Image { get; set; } = "";
    public string Tag { get; set; } = "latest";
    public ResourceStatus Status { get; set; } = ResourceStatus.Provisioning;
    public string Url { get; set; } = "";
    public double Cpu { get; set; } = 0.5;
    public int MemoryMb { get; set; } = 512;
    public int Replicas { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Popular public container image catalog (Docker Hub etc).</summary>
public class ContainerImage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Image { get; set; } = "";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "";
    public string Icon { get; set; } = "📦";
    public int Stars { get; set; }
    public bool Official { get; set; }
}

public class AppGalleryItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";     // ERP, CRM, BI, DevOps, CMS, ...
    public string Description { get; set; } = "";
    public string Icon { get; set; } = "🧩";
    public string Version { get; set; } = "1.0";
    public string Publisher { get; set; } = "";
    public int MinVcpu { get; set; } = 2;
    public int MinRamGb { get; set; } = 4;
    public decimal PricePerMonth { get; set; }
    public bool Enabled { get; set; } = true;
}

public class Ticket
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public TicketStatus Status { get; set; } = TicketStatus.Open;
    public TicketPriority Priority { get; set; } = TicketPriority.Medium;
    public string Category { get; set; } = "General";
    public string CreatedById { get; set; } = "";
    public string CreatedByName { get; set; } = "";
    public string? AssignedTo { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public List<TicketComment> Comments { get; set; } = [];
}

public class TicketComment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TicketId { get; set; }
    public string AuthorName { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class AuditLog
{
    public long Id { get; set; }
    public string UserName { get; set; } = "";
    public string Action { get; set; } = "";
    public string Category { get; set; } = "";
    public string Details { get; set; } = "";
    public string IpAddress { get; set; } = "";
    public OperationMode Mode { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public class ServicePrice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ServiceCode { get; set; } = "";   // vm.m1.medium, db.postgres, gpu.a100, storage.gb, k8s.node, ai.tokens.1k ...
    public string DisplayName { get; set; } = "";
    public string Category { get; set; } = "";
    public string Unit { get; set; } = "hour";
    public decimal PricePerUnit { get; set; }
    public string Currency { get; set; } = "IDR";
    public bool Active { get; set; } = true;
}

public class UsageRecord
{
    public long Id { get; set; }
    public string OwnerId { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public string ServiceCode { get; set; } = "";
    public string ResourceName { get; set; } = "";
    public double Quantity { get; set; }
    public string Unit { get; set; } = "hour";
    public decimal Cost { get; set; }
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
}

public class UserQuota
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string OwnerId { get; set; } = "";
    public int MaxVms { get; set; } = 10;
    public int MaxVcpus { get; set; } = 40;
    public int MaxRamGb { get; set; } = 128;
    public int MaxDatabases { get; set; } = 5;
    public int MaxStorageGb { get; set; } = 1024;
    public int MaxClusters { get; set; } = 3;
    public int MaxGpus { get; set; } = 4;
    public decimal MonthlyBudget { get; set; } = 15_000_000;
}

public class ChatSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string OwnerId { get; set; } = "";
    public string Title { get; set; } = "New chat";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public List<ChatMessage> Messages { get; set; } = [];
}

public class ChatMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SessionId { get; set; }
    public ChatRole Role { get; set; }
    public string Content { get; set; } = "";
    /// <summary>JSON array of {name,url,contentType}</summary>
    public string AttachmentsJson { get; set; } = "[]";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ScriptTemplate
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public ScriptLanguage Language { get; set; }
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public string Code { get; set; } = "";
}

public class ScriptExecution
{
    public long Id { get; set; }
    public Guid? TemplateId { get; set; }
    public string Name { get; set; } = "";
    public ScriptLanguage Language { get; set; }
    public string Code { get; set; } = "";
    public string Output { get; set; } = "";
    public bool Success { get; set; }
    public OperationMode Mode { get; set; }
    public string RanByName { get; set; } = "";
    public DateTime RanAt { get; set; } = DateTime.UtcNow;
    public long DurationMs { get; set; }
}

public class PaymentTransaction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string InvoiceNumber { get; set; } = "";
    public string OwnerId { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "IDR";
    public PayProvider Provider { get; set; } = PayProvider.Midtrans;
    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
    /// <summary>Checkout URL from the gateway (internal /payments/pay/{id} in simulator).</summary>
    public string PaymentUrl { get; set; } = "";
    /// <summary>Gateway-side transaction/invoice id (order_id, invoice id, session id...).</summary>
    public string ExternalId { get; set; } = "";
    public bool Simulated { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PaidAt { get; set; }
    public string? PaidVia { get; set; }              // e.g. gopay, va_bca, card, webhook
}

public class ResourceEvent
{
    public long Id { get; set; }
    public string ResourceType { get; set; } = "";
    public string ResourceName { get; set; } = "";
    public SimEventType EventType { get; set; }
    public string Severity { get; set; } = "info";  // info | warning | critical
    public string Message { get; set; } = "";
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}
