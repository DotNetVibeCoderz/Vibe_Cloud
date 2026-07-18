using System.Text;
using System.Text.Json;
using Amazon.S3;
using Amazon.S3.Model;
using Azure.Storage.Blobs;
using BlazorCloud.Domain;

namespace BlazorCloud.Services.Infra;

public record InfraResult(bool Success, string Message)
{
    public static InfraResult Ok(string msg) => new(true, msg);
    public static InfraResult Fail(string msg) => new(false, msg);
}

// Richer payloads so Real Operations can address the underlying cloud resource precisely.
public record ClusterScalePayload(string ClusterName, string PoolName, int TargetNodes);
public record PodRestartPayload(string Namespace, string PodName);

/// <summary>
/// Side-effect executor behind every provisioning/lifecycle operation.
/// The portal database is always the source of truth for what the user sees;
/// this abstraction is where Simulator and Real Operations diverge.
/// </summary>
public interface IInfraProvider
{
    OperationMode Mode { get; }
    Task<InfraResult> ExecuteAsync(string action, string resourceType, string resourceName, object? payload = null);
}

/// <summary>Resolves the provider matching the currently active operation mode.</summary>
public class InfraProviderSelector(IEnumerable<IInfraProvider> providers, OperationModeService mode)
{
    public IInfraProvider Current => providers.First(p => p.Mode == mode.Current);
}

/// <summary>Simulator: realistic latency + success feedback, no external calls.</summary>
public class SimulatorInfraProvider : IInfraProvider
{
    public OperationMode Mode => OperationMode.Simulator;
    private static readonly Random Rnd = new();

    public async Task<InfraResult> ExecuteAsync(string action, string resourceType, string resourceName, object? payload = null)
    {
        await Task.Delay(Rnd.Next(350, 1100)); // simulate control-plane latency
        var reqId = $"req-{Guid.NewGuid().ToString()[..8]}";
        return InfraResult.Ok($"[simulator] {action} {resourceType} '{resourceName}' accepted ({reqId})");
    }
}

/// <summary>
/// Real Operations against real infrastructure control planes:
///   VM        → OpenStack Nova
///   Database  → OpenStack Trove
///   Cluster   → OpenStack Magnum (create/delete + node_count resize)
///   Pod       → Kubernetes API server (delete pod → controller recreates = restart)
///   Bucket    → S3 / MinIO / Azure Blob / FileSystem (matches the bucket's provider)
///   Container → Docker Engine API (pull + create + start)
/// Each target fails loudly with a clear message when its endpoint/credentials are not configured.
/// </summary>
public class RealInfraProvider(IConfiguration config, IHttpClientFactory httpFactory, ILogger<RealInfraProvider> logger) : IInfraProvider
{
    public OperationMode Mode => OperationMode.Real;

    private HttpClient Client(string? baseUrl = null)
    {
        var http = httpFactory.CreateClient("realops"); // TLS validation honors RealOps:InsecureTls
        if (baseUrl is not null) http.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
        return http;
    }

    public async Task<InfraResult> ExecuteAsync(string action, string resourceType, string resourceName, object? payload = null)
    {
        try
        {
            return resourceType switch
            {
                "vm" => await WithOpenStackAsync(http => NovaActionAsync(http, action, resourceName, payload)),
                "database" => await WithOpenStackAsync(http => TroveActionAsync(http, action, resourceName, payload)),
                "cluster" => await WithOpenStackAsync(http => MagnumActionAsync(http, action, resourceName, payload)),
                "nodepool" => await WithOpenStackAsync(http => MagnumScaleAsync(http, resourceName, payload)),
                "bucket" => await StorageActionAsync(action, resourceName, payload),
                "containerapp" => await DockerActionAsync(action, resourceName, payload),
                "pod" => await K8sPodActionAsync(action, resourceName, payload),
                _ => InfraResult.Fail($"Real mode: resource '{resourceType}' belum didukung."),
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Real operation {Action} on {Type}/{Name} failed", action, resourceType, resourceName);
            return InfraResult.Fail($"Real mode error: {ex.Message}");
        }
    }

    // ---------------------------------------------------------------- OpenStack auth
    private async Task<InfraResult> WithOpenStackAsync(Func<HttpClient, Task<InfraResult>> body)
    {
        var authUrl = config["OpenStack:AuthUrl"];
        if (string.IsNullOrWhiteSpace(authUrl))
            return InfraResult.Fail("Real mode: OpenStack belum dikonfigurasi. Isi OpenStack:AuthUrl, Username, Password, ProjectId di Settings.");

        var http = Client();
        var token = await AuthenticateAsync(http, authUrl);
        if (token is null)
            return InfraResult.Fail("Real mode: autentikasi Keystone gagal (cek kredensial OpenStack).");
        http.DefaultRequestHeaders.Remove("X-Auth-Token");
        http.DefaultRequestHeaders.Add("X-Auth-Token", token);
        return await body(http);
    }

    private async Task<string?> AuthenticateAsync(HttpClient http, string authUrl)
    {
        var body = new
        {
            auth = new
            {
                identity = new
                {
                    methods = new[] { "password" },
                    password = new
                    {
                        user = new
                        {
                            name = config["OpenStack:Username"],
                            domain = new { id = config["OpenStack:DomainId"] ?? "default" },
                            password = config["OpenStack:Password"],
                        },
                    },
                },
                scope = new { project = new { id = config["OpenStack:ProjectId"] } },
            },
        };
        var resp = await http.PostAsync($"{authUrl.TrimEnd('/')}/auth/tokens", Json(body));
        return resp.IsSuccessStatusCode && resp.Headers.TryGetValues("X-Subject-Token", out var vals) ? vals.FirstOrDefault() : null;
    }

    // ---------------------------------------------------------------- Nova (compute)
    private async Task<InfraResult> NovaActionAsync(HttpClient http, string action, string name, object? payload)
    {
        var novaUrl = config["OpenStack:NovaUrl"];
        if (string.IsNullOrWhiteSpace(novaUrl)) return InfraResult.Fail("Real mode: OpenStack:NovaUrl belum dikonfigurasi.");
        var baseUrl = novaUrl.TrimEnd('/');

        switch (action)
        {
            case "create":
            {
                var vm = payload as VirtualMachine;
                var body = new { server = new { name, imageRef = vm?.Image ?? "", flavorRef = vm?.Flavor ?? "" } };
                var resp = await http.PostAsync($"{baseUrl}/servers", Json(body));
                return await ResultAsync(resp, $"Nova: server '{name}' create request accepted");
            }
            case "resize":
            {
                var id = await FindByNameAsync(http, $"{baseUrl}/servers?name={Uri.EscapeDataString(name)}", "servers");
                if (id is null) return InfraResult.Fail($"Nova: server '{name}' tidak ditemukan.");
                var vm = payload as VirtualMachine;
                var resp = await http.PostAsync($"{baseUrl}/servers/{id}/action", Json(new { resize = new { flavorRef = vm?.Flavor ?? "" } }));
                return await ResultAsync(resp, $"Nova: resize '{name}' → {vm?.Flavor} accepted");
            }
            case "start" or "stop" or "reboot" or "delete":
            {
                var id = await FindByNameAsync(http, $"{baseUrl}/servers?name={Uri.EscapeDataString(name)}", "servers");
                if (id is null) return InfraResult.Fail($"Nova: server '{name}' tidak ditemukan.");
                if (action == "delete")
                    return await ResultAsync(await http.DeleteAsync($"{baseUrl}/servers/{id}"), $"Nova: server '{name}' deleted");
                var actionBody = action switch
                {
                    "start" => "{\"os-start\": null}",
                    "stop" => "{\"os-stop\": null}",
                    _ => "{\"reboot\": {\"type\": \"SOFT\"}}",
                };
                return await ResultAsync(await http.PostAsync($"{baseUrl}/servers/{id}/action", new StringContent(actionBody, Encoding.UTF8, "application/json")), $"Nova: {action} '{name}' accepted");
            }
            default:
                return InfraResult.Fail($"Nova: aksi '{action}' tidak didukung.");
        }
    }

    // ---------------------------------------------------------------- Trove (DBaaS)
    private async Task<InfraResult> TroveActionAsync(HttpClient http, string action, string name, object? payload)
    {
        var troveUrl = config["OpenStack:TroveUrl"];
        if (string.IsNullOrWhiteSpace(troveUrl)) return InfraResult.Fail("Real mode: OpenStack:TroveUrl belum dikonfigurasi.");
        var baseUrl = troveUrl.TrimEnd('/');
        var inst = payload as DatabaseInstance;

        switch (action)
        {
            case "create":
            {
                var flavorRef = config["OpenStack:Trove:FlavorRef"];
                if (string.IsNullOrWhiteSpace(flavorRef)) return InfraResult.Fail("Real mode: OpenStack:Trove:FlavorRef belum dikonfigurasi.");
                var body = new
                {
                    instance = new
                    {
                        name,
                        flavorRef,
                        volume = new { size = inst?.SizeGb ?? 20 },
                        datastore = new { type = TroveType(inst?.Engine ?? DbEngine.PostgreSQL), version = inst?.Version ?? "" },
                    },
                };
                return await ResultAsync(await http.PostAsync($"{baseUrl}/instances", Json(body)), $"Trove: instance '{name}' create accepted");
            }
            case "backup":
            {
                var id = await FindByNameAsync(http, $"{baseUrl}/instances", "instances", name);
                if (id is null) return InfraResult.Fail($"Trove: instance '{name}' tidak ditemukan.");
                var body = new { backup = new { instance = id, name = $"{name}-{DateTime.UtcNow:yyyyMMddHHmm}" } };
                return await ResultAsync(await http.PostAsync($"{baseUrl}/backups", Json(body)), $"Trove: backup '{name}' accepted");
            }
            case "scale":
            {
                var id = await FindByNameAsync(http, $"{baseUrl}/instances", "instances", name);
                if (id is null) return InfraResult.Fail($"Trove: instance '{name}' tidak ditemukan.");
                var target = (int)((inst?.SizeGb ?? 20) * 1.5);
                return await ResultAsync(await http.PostAsync($"{baseUrl}/instances/{id}/action", Json(new { resize = new { volume = new { size = target } } })), $"Trove: resize '{name}' → {target}GB accepted");
            }
            case "start":
            {
                var id = await FindByNameAsync(http, $"{baseUrl}/instances", "instances", name);
                if (id is null) return InfraResult.Fail($"Trove: instance '{name}' tidak ditemukan.");
                return await ResultAsync(await http.PostAsync($"{baseUrl}/instances/{id}/action", Json(new { restart = new { } })), $"Trove: restart '{name}' accepted");
            }
            case "stop":
                return InfraResult.Ok("Trove: instance tidak mendukung stop (gunakan restart/resize). State portal diperbarui.");
            case "delete":
            {
                var id = await FindByNameAsync(http, $"{baseUrl}/instances", "instances", name);
                if (id is null) return InfraResult.Fail($"Trove: instance '{name}' tidak ditemukan.");
                return await ResultAsync(await http.DeleteAsync($"{baseUrl}/instances/{id}"), $"Trove: instance '{name}' deleted");
            }
            default:
                return InfraResult.Fail($"Trove: aksi '{action}' tidak didukung.");
        }
    }

    private static string TroveType(DbEngine e) => e switch
    {
        DbEngine.PostgreSQL => "postgresql", DbEngine.MySQL => "mysql", DbEngine.MariaDB => "mariadb",
        DbEngine.MongoDB => "mongodb", DbEngine.Redis => "redis", DbEngine.SQLServer => "mssql", _ => "postgresql",
    };

    // ---------------------------------------------------------------- Magnum (K8s cluster)
    private async Task<InfraResult> MagnumActionAsync(HttpClient http, string action, string name, object? payload)
    {
        var magnumUrl = config["OpenStack:MagnumUrl"];
        if (string.IsNullOrWhiteSpace(magnumUrl)) return InfraResult.Fail("Real mode: OpenStack:MagnumUrl belum dikonfigurasi.");
        var baseUrl = magnumUrl.TrimEnd('/');

        switch (action)
        {
            case "create":
            {
                var templateId = config["OpenStack:Magnum:ClusterTemplateId"];
                if (string.IsNullOrWhiteSpace(templateId)) return InfraResult.Fail("Real mode: OpenStack:Magnum:ClusterTemplateId belum dikonfigurasi.");
                var cluster = payload as KubernetesCluster;
                var nodeCount = cluster?.NodePools.FirstOrDefault()?.CurrentNodes ?? 2;
                var body = new { name, cluster_template_id = templateId, node_count = nodeCount, master_count = 1 };
                return await ResultAsync(await http.PostAsync($"{baseUrl}/clusters", Json(body)), $"Magnum: cluster '{name}' create accepted");
            }
            case "delete":
            {
                var id = await FindByNameAsync(http, $"{baseUrl}/clusters", "clusters", name, "uuid");
                if (id is null) return InfraResult.Fail($"Magnum: cluster '{name}' tidak ditemukan.");
                return await ResultAsync(await http.DeleteAsync($"{baseUrl}/clusters/{id}"), $"Magnum: cluster '{name}' deleted");
            }
            default:
                return InfraResult.Fail($"Magnum: aksi '{action}' tidak didukung.");
        }
    }

    private async Task<InfraResult> MagnumScaleAsync(HttpClient http, string poolName, object? payload)
    {
        var magnumUrl = config["OpenStack:MagnumUrl"];
        if (string.IsNullOrWhiteSpace(magnumUrl)) return InfraResult.Fail("Real mode: OpenStack:MagnumUrl belum dikonfigurasi.");
        if (payload is not ClusterScalePayload p) return InfraResult.Fail("Magnum: payload scale tidak valid.");
        var baseUrl = magnumUrl.TrimEnd('/');
        var id = await FindByNameAsync(http, $"{baseUrl}/clusters", "clusters", p.ClusterName, "uuid");
        if (id is null) return InfraResult.Fail($"Magnum: cluster '{p.ClusterName}' tidak ditemukan.");
        var resp = await http.PostAsync($"{baseUrl}/clusters/{id}/actions/resize", Json(new { node_count = p.TargetNodes }));
        return await ResultAsync(resp, $"Magnum: resize cluster '{p.ClusterName}' → {p.TargetNodes} nodes accepted");
    }

    // ---------------------------------------------------------------- Kubernetes API (pod restart)
    private async Task<InfraResult> K8sPodActionAsync(string action, string podName, object? payload)
    {
        var apiServer = config["Kubernetes:ApiServer"];
        var token = config["Kubernetes:Token"];
        if (string.IsNullOrWhiteSpace(apiServer) || string.IsNullOrWhiteSpace(token))
            return InfraResult.Fail("Real mode: Kubernetes:ApiServer & Kubernetes:Token belum dikonfigurasi.");
        var ns = (payload as PodRestartPayload)?.Namespace ?? "default";

        var http = Client();
        http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        // Deleting the pod lets its controller (Deployment/ReplicaSet) recreate it — the standard "restart".
        var resp = await http.DeleteAsync($"{apiServer.TrimEnd('/')}/api/v1/namespaces/{ns}/pods/{Uri.EscapeDataString(podName)}");
        return await ResultAsync(resp, $"K8s: pod '{ns}/{podName}' deleted (akan dibuat ulang oleh controller)");
    }

    // ---------------------------------------------------------------- Docker Engine (container apps)
    private async Task<InfraResult> DockerActionAsync(string action, string name, object? payload)
    {
        var dockerHost = config["Docker:Host"];
        if (string.IsNullOrWhiteSpace(dockerHost))
            return InfraResult.Fail("Real mode: Docker:Host belum dikonfigurasi (mis. http://dockerhost:2375).");
        var baseUrl = dockerHost.TrimEnd('/');
        var http = Client();

        switch (action)
        {
            case "deploy":
            {
                var app = payload as ContainerApp;
                var image = app?.Image ?? name;
                var tag = string.IsNullOrWhiteSpace(app?.Tag) ? "latest" : app!.Tag;
                var pull = await http.PostAsync($"{baseUrl}/images/create?fromImage={Uri.EscapeDataString(image)}&tag={Uri.EscapeDataString(tag)}", null);
                if (!pull.IsSuccessStatusCode)
                    return InfraResult.Fail($"Docker pull failed: {(int)pull.StatusCode} {await pull.Content.ReadAsStringAsync()}");
                var create = await http.PostAsync($"{baseUrl}/containers/create?name={Uri.EscapeDataString(name)}",
                    Json(new { Image = $"{image}:{tag}", HostConfig = new { RestartPolicy = new { Name = "unless-stopped" } } }));
                if (!create.IsSuccessStatusCode)
                    return InfraResult.Fail($"Docker create failed: {(int)create.StatusCode} {await create.Content.ReadAsStringAsync()}");
                return await ResultAsync(await http.PostAsync($"{baseUrl}/containers/{Uri.EscapeDataString(name)}/start", null), $"Docker: container '{name}' ({image}:{tag}) started");
            }
            case "start":
                return await ResultAsync(await http.PostAsync($"{baseUrl}/containers/{Uri.EscapeDataString(name)}/start", null), $"Docker: '{name}' started");
            case "stop":
                return await ResultAsync(await http.PostAsync($"{baseUrl}/containers/{Uri.EscapeDataString(name)}/stop", null), $"Docker: '{name}' stopped");
            case "delete":
                return await ResultAsync(await http.DeleteAsync($"{baseUrl}/containers/{Uri.EscapeDataString(name)}?force=true"), $"Docker: '{name}' removed");
            default:
                return InfraResult.Fail($"Docker: aksi '{action}' tidak didukung.");
        }
    }

    // ---------------------------------------------------------------- Storage (bucket, per provider)
    private async Task<InfraResult> StorageActionAsync(string action, string name, object? payload)
    {
        var bucket = payload as StorageBucket;
        var provider = bucket?.Provider ?? StorageProviderKind.MinIO;

        switch (provider)
        {
            case StorageProviderKind.S3 or StorageProviderKind.MinIO:
            {
                var cfg = new AmazonS3Config { ForcePathStyle = true };
                var serviceUrl = config["Storage:S3:ServiceUrl"];
                if (!string.IsNullOrWhiteSpace(serviceUrl)) cfg.ServiceURL = serviceUrl;
                else cfg.AuthenticationRegion = config["Storage:S3:Region"] ?? "ap-southeast-1";
                var accessKey = config["Storage:S3:AccessKey"];
                if (string.IsNullOrWhiteSpace(accessKey)) return InfraResult.Fail("Real mode: Storage:S3:AccessKey belum dikonfigurasi.");
                using var client = new AmazonS3Client(accessKey, config["Storage:S3:SecretKey"], cfg);
                if (action == "create")
                {
                    await client.PutBucketAsync(new PutBucketRequest { BucketName = name });
                    return InfraResult.Ok($"{provider}: bucket '{name}' created");
                }
                await client.DeleteBucketAsync(new DeleteBucketRequest { BucketName = name });
                return InfraResult.Ok($"{provider}: bucket '{name}' deleted");
            }
            case StorageProviderKind.AzureBlob:
            {
                var cs = config["Storage:AzureBlob:ConnectionString"];
                if (string.IsNullOrWhiteSpace(cs)) return InfraResult.Fail("Real mode: Storage:AzureBlob:ConnectionString belum dikonfigurasi.");
                var container = new BlobContainerClient(cs, name.ToLowerInvariant());
                if (action == "create") { await container.CreateIfNotExistsAsync(); return InfraResult.Ok($"AzureBlob: container '{name}' created"); }
                await container.DeleteIfExistsAsync();
                return InfraResult.Ok($"AzureBlob: container '{name}' deleted");
            }
            default: // FileSystem
            {
                var root = config["Storage:FileSystem:Root"] ?? Path.Combine(Directory.GetCurrentDirectory(), "storage");
                var dir = Path.Combine(root, name);
                if (action == "create") { Directory.CreateDirectory(dir); return InfraResult.Ok($"FileSystem: bucket dir '{dir}' created"); }
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                return InfraResult.Ok($"FileSystem: bucket dir '{dir}' deleted");
            }
        }
    }

    // ---------------------------------------------------------------- helpers
    private static StringContent Json(object o) => new(JsonSerializer.Serialize(o), Encoding.UTF8, "application/json");

    private static async Task<InfraResult> ResultAsync(HttpResponseMessage resp, string okMessage) =>
        resp.IsSuccessStatusCode
            ? InfraResult.Ok($"{okMessage} ({(int)resp.StatusCode})")
            : InfraResult.Fail($"{okMessage.Split(':')[0]} failed: {(int)resp.StatusCode} {await resp.Content.ReadAsStringAsync()}");

    /// <summary>GET a collection and return the id of the first item whose 'name' matches.</summary>
    private static async Task<string?> FindByNameAsync(HttpClient http, string url, string collection, string? matchName = null, string idField = "id")
    {
        var resp = await http.GetAsync(url);
        if (!resp.IsSuccessStatusCode) return null;
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        if (!doc.RootElement.TryGetProperty(collection, out var arr) || arr.ValueKind != JsonValueKind.Array) return null;
        foreach (var item in arr.EnumerateArray())
        {
            if (matchName is not null)
            {
                var itemName = item.TryGetProperty("name", out var n) ? n.GetString() : null;
                if (itemName != matchName) continue;
            }
            return item.TryGetProperty(idField, out var id) ? id.GetString() : null;
        }
        return matchName is null && arr.GetArrayLength() > 0 && arr[0].TryGetProperty(idField, out var first) ? first.GetString() : null;
    }
}
