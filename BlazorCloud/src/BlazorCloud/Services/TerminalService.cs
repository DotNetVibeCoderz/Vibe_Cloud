using System.Text;
using BlazorCloud.Data;
using BlazorCloud.Domain;
using Microsoft.EntityFrameworkCore;
using Renci.SshNet;

namespace BlazorCloud.Services;

/// <summary>
/// Web console command interpreter. Supports Linux & Windows CLI syntax against the
/// portal's resources, kubectl/docker/openstack style commands, `ssh` (real via SSH.NET),
/// and `ai <question>` for AI-assisted command help.
/// </summary>
public class TerminalService(IDbContextFactory<AppDbContext> factory, OperationModeService mode, SyntheticMetrics metrics, IConfiguration config)
{
    public async Task<string> ExecuteAsync(string input, string userName)
    {
        var line = input.Trim();
        if (line.Length == 0) return "";
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var cmd = parts[0].ToLowerInvariant();
        var args = parts.Skip(1).ToArray();

        try
        {
            return cmd switch
            {
                "help" => Help(),
                "whoami" => userName,
                "date" => DateTime.Now.ToString("ddd MMM dd HH:mm:ss zzz yyyy"),
                "hostname" => "console.blazorcloud.local",
                "uname" => "Linux console.blazorcloud.local 6.8.0-blazorcloud #1 SMP x86_64 GNU/Linux",
                "ver" => "Microsoft Windows [Version 10.0.26200] (BlazorCloud Console)",
                "pwd" => "/home/" + userName.Split('@')[0],
                "echo" => string.Join(' ', args),
                "mode" => $"Operation mode: {mode.Current}",
                "ls" or "dir" => Listing(),
                "ps" or "tasklist" => await ProcessesAsync(),
                "top" => await TopAsync(),
                "df" => DiskFree(),
                "free" => "              total        used        free      shared\nMem:       32768000    " + $"{(int)(32768000 * metrics.Now("console", "mem") / 100),11}" + "    " + $"{(int)(32768000 * (1 - metrics.Now("console", "mem") / 100)),11}" + "      102400",
                "ipconfig" or "ifconfig" or "ip" => NetInfo(),
                "ping" => Ping(args),
                "vm" => await VmCmdAsync(args),
                "kubectl" => await KubectlAsync(args),
                "docker" => await DockerAsync(args),
                "openstack" => await OpenStackAsync(args),
                "ssh" => await SshAsync(args),
                "ai" => "⏳ gunakan panel AI di bawah — perintah 'ai' dijawab oleh Clippy Cloud.",
                _ => $"bash: {cmd}: command not found (ketik 'help' untuk daftar perintah)",
            };
        }
        catch (Exception ex)
        {
            return $"error: {ex.Message}";
        }
    }

    private static string Help() => """
        BlazorCloud Console — perintah yang didukung:

          Umum      : help, whoami, date, hostname, pwd, echo, mode, clear
          Linux     : ls, ps, top, df -h, free -m, uname -a, ifconfig, ping <host>
          Windows   : dir, tasklist, ipconfig, ver
          Cloud     : vm list | vm start <name> | vm stop <name>
          K8s       : kubectl get pods|nodes|deployments [-A]
          Container : docker ps, docker images
          OpenStack : openstack server list
          SSH       : ssh user@host  (Real mode: koneksi nyata via SSH)
          AI        : ai <pertanyaan>  → dijawab Clippy Cloud
        """;

    private static string Listing() => """
        drwxr-xr-x  projects/
        drwxr-xr-x  scripts/
        -rw-r--r--  cloud-init.yaml
        -rw-r--r--  inventory.ini
        -rw-r--r--  notes.md
        """;

    private async Task<string> ProcessesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var apps = await db.ContainerApps.AsNoTracking().Take(5).ToListAsync();
        var sb = new StringBuilder("  PID  USER      CPU%  MEM%  COMMAND\n");
        sb.AppendLine("    1  root       0.1   0.4  /sbin/init");
        sb.AppendLine("  214  root       0.3   1.1  containerd");
        var pid = 1000;
        foreach (var a in apps)
            sb.AppendLine($"{pid += 17,5}  app       {metrics.Now(a.Name, "cpu", 1, 40):F1}  {metrics.Now(a.Name, "mem", 1, 20):F1}  {a.Image}:{a.Tag}");
        sb.AppendLine($"{pid + 31,5}  {"console",-8}  0.0   0.1  bash");
        return sb.ToString().TrimEnd();
    }

    private async Task<string> TopAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var vms = await db.VirtualMachines.AsNoTracking().Where(v => v.Status == ResourceStatus.Running).Take(8).ToListAsync();
        var sb = new StringBuilder();
        sb.AppendLine($"top - {DateTime.Now:HH:mm:ss} up 42 days,  load average: {metrics.Now("lb", "l1", 0.1, 4):F2}, {metrics.Now("lb", "l5", 0.1, 3):F2}, {metrics.Now("lb", "l15", 0.1, 2):F2}");
        sb.AppendLine($"Tasks: {vms.Count + 12} total   %Cpu(s): {metrics.Now("console", "cpu"):F1} us");
        sb.AppendLine("\n  RESOURCE            CPU%    MEM%   STATUS");
        foreach (var v in vms)
            sb.AppendLine($"  {v.Name,-18} {metrics.Now(v.Name, "cpu"),6:F1}  {metrics.Now(v.Name, "mem"),6:F1}   {v.Status}");
        return sb.ToString().TrimEnd();
    }

    private string DiskFree() => $"""
        Filesystem      Size  Used Avail Use% Mounted on
        /dev/vda1       100G   {metrics.Now("root", "disk", 20, 80):F0}G   {100 - metrics.Now("root", "disk", 20, 80):F0}G  {metrics.Now("root", "disk", 20, 80):F0}% /
        /dev/vdb1       500G  {metrics.Now("data", "disk", 100, 400):F0}G  {500 - metrics.Now("data", "disk", 100, 400):F0}G  {metrics.Now("data", "disk", 100, 400) / 5:F0}% /data
        tmpfs            16G     0   16G   0% /dev/shm
        """;

    private static string NetInfo() => """
        eth0: flags=4163<UP,BROADCAST,RUNNING,MULTICAST>  mtu 1500
              inet 10.20.14.7  netmask 255.255.255.0  broadcast 10.20.14.255
              ether fa:16:3e:2b:91:4c  txqueuelen 1000
        lo:   flags=73<UP,LOOPBACK,RUNNING>  mtu 65536
              inet 127.0.0.1  netmask 255.0.0.0
        """;

    private static string Ping(string[] args)
    {
        var host = args.FirstOrDefault(a => !a.StartsWith('-')) ?? "localhost";
        var rnd = new Random();
        var sb = new StringBuilder($"PING {host} 56(84) bytes of data.\n");
        for (var i = 1; i <= 4; i++)
            sb.AppendLine($"64 bytes from {host}: icmp_seq={i} ttl=57 time={rnd.Next(1, 40)}.{rnd.Next(0, 9)} ms");
        sb.Append($"--- {host} ping statistics ---\n4 packets transmitted, 4 received, 0% packet loss");
        return sb.ToString();
    }

    private async Task<string> VmCmdAsync(string[] args)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (args.Length == 0 || args[0] == "list")
        {
            var vms = await db.VirtualMachines.AsNoTracking().ToListAsync();
            var sb = new StringBuilder("NAME                 STATUS    FLAVOR      IP              GPU\n");
            foreach (var v in vms)
                sb.AppendLine($"{v.Name,-20} {v.Status,-9} {v.Flavor,-11} {v.IpAddress,-15} {(v.IsGpu ? $"{v.GpuCount}x{v.GpuModel}" : "-")}");
            return sb.ToString().TrimEnd();
        }
        return $"vm: gunakan halaman VM atau AI assistant untuk aksi '{args[0]}' (butuh konfirmasi).";
    }

    private async Task<string> KubectlAsync(string[] args)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (args.Length >= 2 && args[0] == "get")
        {
            switch (args[1])
            {
                case "pods" or "pod" or "po":
                {
                    var pods = await db.KubePods.AsNoTracking().Take(30).ToListAsync();
                    var sb = new StringBuilder("NAMESPACE     NAME                          READY   STATUS             RESTARTS\n");
                    foreach (var p in pods)
                        sb.AppendLine($"{p.Namespace,-13} {p.Name,-29} {(p.Status == "Running" ? "1/1" : "0/1"),-7} {p.Status,-18} {p.RestartCount}");
                    return sb.ToString().TrimEnd();
                }
                case "nodes" or "node" or "no":
                {
                    var pools = await db.NodePools.AsNoTracking().ToListAsync();
                    var sb = new StringBuilder("NAME                        STATUS   ROLES    VERSION\n");
                    foreach (var p in pools)
                        for (var i = 1; i <= p.CurrentNodes; i++)
                            sb.AppendLine($"{p.Name}-node-{i,-18} Ready    worker   v1.31.2");
                    return sb.ToString().TrimEnd();
                }
                case "deployments" or "deploy":
                {
                    var deps = await db.KubeDeployments.AsNoTracking().ToListAsync();
                    var sb = new StringBuilder("NAMESPACE     NAME                 READY   IMAGE\n");
                    foreach (var d in deps)
                        sb.AppendLine($"{d.Namespace,-13} {d.Name,-20} {d.ReadyReplicas}/{d.Replicas}     {d.Image}");
                    return sb.ToString().TrimEnd();
                }
            }
        }
        return "kubectl: didukung: kubectl get pods|nodes|deployments";
    }

    private async Task<string> DockerAsync(string[] args)
    {
        await using var db = await factory.CreateDbContextAsync();
        switch (args.FirstOrDefault())
        {
            case "ps":
            {
                var apps = await db.ContainerApps.AsNoTracking().ToListAsync();
                var sb = new StringBuilder("CONTAINER ID   IMAGE                        STATUS          NAMES\n");
                foreach (var a in apps)
                    sb.AppendLine($"{Guid.NewGuid().ToString()[..12]}   {$"{a.Image}:{a.Tag}",-28} {(a.Status == ResourceStatus.Running ? "Up 4 days" : "Exited (0)"),-15} {a.Name}");
                return sb.ToString().TrimEnd();
            }
            case "images":
            {
                var imgs = await db.ContainerImages.AsNoTracking().Take(12).ToListAsync();
                var sb = new StringBuilder("REPOSITORY                   TAG       SIZE\n");
                foreach (var i in imgs)
                    sb.AppendLine($"{i.Image,-28} latest    {new Random(i.Image.GetHashCode()).Next(20, 900)}MB");
                return sb.ToString().TrimEnd();
            }
            default:
                return "docker: didukung: docker ps, docker images";
        }
    }

    private async Task<string> OpenStackAsync(string[] args)
    {
        if (args.Length >= 2 && args[0] == "server" && args[1] == "list")
        {
            await using var db = await factory.CreateDbContextAsync();
            var vms = await db.VirtualMachines.AsNoTracking().ToListAsync();
            var sb = new StringBuilder("+--------------------------------------+---------------------+---------+\n| ID                                   | Name                | Status  |\n+--------------------------------------+---------------------+---------+\n");
            foreach (var v in vms)
                sb.AppendLine($"| {v.Id} | {v.Name,-19} | {(v.Status == ResourceStatus.Running ? "ACTIVE" : v.Status.ToString().ToUpper()),-7} |");
            sb.Append("+--------------------------------------+---------------------+---------+");
            return sb.ToString();
        }
        return "openstack: didukung: openstack server list";
    }

    private async Task<string> SshAsync(string[] args)
    {
        if (args.Length == 0) return "usage: ssh user@host [command]";
        var target = args[0];
        if (mode.IsSimulator)
        {
            await Task.Delay(600);
            return $"""
                [simulator] ssh {target}
                Warning: Permanently added '{target.Split('@').Last()}' (ED25519) to the list of known hosts.
                Welcome to Ubuntu 24.04 LTS (GNU/Linux 6.8.0 x86_64)
                Last login: {DateTime.Now.AddHours(-13):ddd MMM d HH:mm:ss yyyy} from 10.20.14.7
                (sesi SSH simulasi — di Real mode terminal terhubung ke host sebenarnya)
                """;
        }

        var at = target.Split('@');
        if (at.Length != 2) return "usage: ssh user@host [command]";
        var password = config["Ssh:Password"];
        if (string.IsNullOrEmpty(password))
            return "Real mode: konfigurasi kredensial SSH dulu di Settings (Ssh:Password / Ssh:PrivateKeyPath).";
        try
        {
            using var client = new SshClient(at[1], at[0], password);
            client.Connect();
            var command = args.Length > 1 ? string.Join(' ', args.Skip(1)) : "uname -a && uptime";
            var result = client.RunCommand(command);
            client.Disconnect();
            return result.Result + (string.IsNullOrEmpty(result.Error) ? "" : "\nstderr: " + result.Error);
        }
        catch (Exception ex)
        {
            return $"ssh: connect to host {at[1]} failed: {ex.Message}";
        }
    }
}
