using BlazorCloud.Data;
using BlazorCloud.Domain;
using Microsoft.EntityFrameworkCore;

namespace BlazorCloud.Services;

public class AuditService(IDbContextFactory<AppDbContext> factory, OperationModeService mode, IHttpContextAccessor http)
{
    public async Task LogAsync(string userName, string action, string category, string details)
    {
        await using var db = await factory.CreateDbContextAsync();
        db.AuditLogs.Add(new AuditLog
        {
            UserName = userName,
            Action = action,
            Category = category,
            Details = details,
            Mode = mode.Current,
            IpAddress = http.HttpContext?.Connection.RemoteIpAddress?.ToString() ?? "internal",
        });
        await db.SaveChangesAsync();
    }
}
