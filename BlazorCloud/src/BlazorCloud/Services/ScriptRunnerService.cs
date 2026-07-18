using System.Diagnostics;
using System.Text;
using BlazorCloud.Data;
using BlazorCloud.Domain;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;
using Microsoft.EntityFrameworkCore;

namespace BlazorCloud.Services;

/// <summary>Globals object exposed to C# infrastructure scripts.</summary>
public class CloudScriptGlobals(IServiceProvider services, StringBuilder log, string userName)
{
    public ICloudOps Cloud { get; } = new CloudOps(services, log, userName);
    public void Log(string message) => log.AppendLine(message);
}

public record VmInfo(string Name, string Status, string IpAddress, string Flavor, int GpuCount, string? GpuModel);
public record BucketInfo(string Name, double UsedGb, int QuotaGb, string Provider);
public record PodInfo(string Namespace, string Name, string Status);

public interface ICloudOps
{
    Task<VmInfo> CreateVmAsync(string name, string flavor = "m1.medium", string image = "ubuntu-24.04");
    Task<List<VmInfo>> ListVmsAsync();
    Task StopVmAsync(string name);
    double GetCpuUsage(string vmName);
    Task<List<BucketInfo>> ListBucketsAsync();
    Task<List<PodInfo>> ListPodsAsync(string? status = null);
    Task RestartPodAsync(string name);
}

public class CloudOps(IServiceProvider services, StringBuilder log, string userName) : ICloudOps
{
    private T Svc<T>() where T : notnull => services.GetRequiredService<T>();

    public async Task<VmInfo> CreateVmAsync(string name, string flavor = "m1.medium", string image = "ubuntu-24.04")
    {
        var owner = await FirstAdminAsync();
        var vm = new VirtualMachine { Name = name, Flavor = flavor, Image = image, OwnerId = owner.Id, OwnerName = owner.Name, Vcpus = 2, RamGb = 4 };
        var result = await Svc<VmService>().CreateAsync(vm, userName);
        log.AppendLine(result.Message);
        return new VmInfo(vm.Name, vm.Status.ToString(), vm.IpAddress, vm.Flavor, vm.GpuCount, vm.GpuModel);
    }

    public async Task<List<VmInfo>> ListVmsAsync() =>
        (await Svc<VmService>().ListAsync()).Select(v => new VmInfo(v.Name, v.Status.ToString(), v.IpAddress, v.Flavor, v.GpuCount, v.GpuModel)).ToList();

    public async Task StopVmAsync(string name)
    {
        var vm = (await Svc<VmService>().ListAsync()).FirstOrDefault(v => v.Name == name);
        if (vm is null) { log.AppendLine($"VM '{name}' not found"); return; }
        var result = await Svc<VmService>().LifecycleAsync(vm.Id, "stop", userName);
        log.AppendLine(result.Message);
    }

    public double GetCpuUsage(string vmName) => Svc<SyntheticMetrics>().Now(vmName, "cpu");

    public async Task<List<BucketInfo>> ListBucketsAsync() =>
        (await Svc<StorageService>().ListAsync()).Select(b => new BucketInfo(b.Name, b.UsedGb, b.QuotaGb, b.Provider.ToString())).ToList();

    public async Task<List<PodInfo>> ListPodsAsync(string? status = null)
    {
        await using var db = await Svc<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var q = db.KubePods.AsNoTracking().AsQueryable();
        if (status is not null) q = q.Where(p => p.Status == status);
        return (await q.ToListAsync()).Select(p => new PodInfo(p.Namespace, p.Name, p.Status)).ToList();
    }

    public async Task RestartPodAsync(string name)
    {
        await using var db = await Svc<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var pod = await db.KubePods.FirstOrDefaultAsync(p => p.Name == name);
        if (pod is null) { log.AppendLine($"pod '{name}' not found"); return; }
        var result = await Svc<KubernetesService>().RestartPodAsync(pod.Id, userName);
        log.AppendLine(result.Message);
    }

    private async Task<(string Id, string Name)> FirstAdminAsync()
    {
        await using var db = await Svc<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var u = await db.Users.FirstAsync();
        return (u.Id, u.FullName);
    }
}

/// <summary>
/// Executes infrastructure scripts. C# runs in-process via Roslyn against CloudOps
/// (operations honor the current Simulator/Real mode). Python & JavaScript run as real
/// processes only in Real mode; Simulator produces a dry-run trace instead.
/// </summary>
public class ScriptRunnerService(IServiceProvider services, IDbContextFactory<AppDbContext> factory, OperationModeService mode, AuditService audit)
{
    public async Task<ScriptExecution> RunAsync(string name, ScriptLanguage language, string code, string userName, Guid? templateId = null)
    {
        var sw = Stopwatch.StartNew();
        var log = new StringBuilder();
        var success = false;

        try
        {
            switch (language)
            {
                case ScriptLanguage.CSharp:
                    var options = ScriptOptions.Default
                        .AddReferences(typeof(CloudScriptGlobals).Assembly, typeof(Enumerable).Assembly)
                        .AddImports("System", "System.Linq", "System.Collections.Generic", "System.Threading.Tasks", "BlazorCloud.Services");
                    await CSharpScript.RunAsync(code, options, new CloudScriptGlobals(services, log, userName));
                    success = true;
                    break;

                case ScriptLanguage.Python:
                case ScriptLanguage.JavaScript:
                    if (mode.IsSimulator)
                    {
                        log.AppendLine($"[simulator] dry-run {language} script — tidak ada proses eksternal yang dijalankan.");
                        log.AppendLine("── kode ──");
                        foreach (var l in code.Split('\n').Take(30)) log.AppendLine("  " + l.TrimEnd());
                        log.AppendLine("── hasil simulasi ──");
                        log.AppendLine($"exit code 0 (simulated), {code.Split('\n').Length} lines parsed OK");
                        success = true;
                    }
                    else
                    {
                        (success, var output) = await RunProcessAsync(language, code);
                        log.Append(output);
                    }
                    break;
            }
        }
        catch (CompilationErrorException cex)
        {
            log.AppendLine("Compilation error:");
            foreach (var d in cex.Diagnostics) log.AppendLine("  " + d);
        }
        catch (Exception ex)
        {
            log.AppendLine("Runtime error: " + ex.Message);
        }

        sw.Stop();
        var exec = new ScriptExecution
        {
            TemplateId = templateId, Name = name, Language = language, Code = code,
            Output = log.ToString(), Success = success, Mode = mode.Current,
            RanByName = userName, DurationMs = sw.ElapsedMilliseconds,
        };
        await using (var db = await factory.CreateDbContextAsync())
        {
            db.ScriptExecutions.Add(exec);
            await db.SaveChangesAsync();
        }
        await audit.LogAsync(userName, "RunScript", "Scripts", $"{name} ({language}) → {(success ? "success" : "failed")} in {sw.ElapsedMilliseconds}ms");
        return exec;
    }

    public async Task<List<ScriptExecution>> HistoryAsync(int take = 25)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.ScriptExecutions.AsNoTracking().OrderByDescending(e => e.RanAt).Take(take).ToListAsync();
    }

    private static async Task<(bool, string)> RunProcessAsync(ScriptLanguage language, string code)
    {
        var (exe, ext) = language == ScriptLanguage.Python ? ("python", ".py") : ("node", ".js");
        var file = Path.Combine(Path.GetTempPath(), $"bc-script-{Guid.NewGuid():N}{ext}");
        await File.WriteAllTextAsync(file, code);
        try
        {
            var psi = new ProcessStartInfo(exe, $"\"{file}\"")
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            };
            using var proc = Process.Start(psi);
            if (proc is null) return (false, $"gagal menjalankan {exe} — pastikan terinstall di PATH.");
            var stdout = await proc.StandardOutput.ReadToEndAsync();
            var stderr = await proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync(new CancellationTokenSource(TimeSpan.FromSeconds(60)).Token);
            return (proc.ExitCode == 0, stdout + (stderr.Length > 0 ? "\nstderr:\n" + stderr : "") + $"\nexit code {proc.ExitCode}");
        }
        catch (Exception ex)
        {
            return (false, $"{exe} tidak tersedia: {ex.Message}");
        }
        finally
        {
            try { File.Delete(file); } catch { }
        }
    }
}
