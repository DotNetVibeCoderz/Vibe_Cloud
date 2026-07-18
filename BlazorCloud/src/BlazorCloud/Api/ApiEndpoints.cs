using BlazorCloud.AI;
using BlazorCloud.Data;
using BlazorCloud.Domain;
using BlazorCloud.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BlazorCloud.Api;

public record CreateVmRequest(string Name, string Flavor = "m1.medium", string Image = "ubuntu-24.04", int Vcpus = 2, int RamGb = 4, int DiskGb = 50, string? GpuModel = null, int GpuCount = 0);
public record CreateDbRequest(string Name, string Engine = "PostgreSQL", string Version = "16", int SizeGb = 20);
public record CreateTicketRequest(string Title, string Description, string Priority = "Medium", string Category = "General");
public record AiPromptRequest(string Prompt, string? Model = null);
public record AiTextRequest(string Text);
public record AiImageRequest(string Prompt);
public record AiVisionRequest(string Prompt, string ImageUrl);
public record AssistantChatRequest(string Message, Guid? SessionId = null);
public record CreatePaymentRequest(decimal Amount, string Description = "", string Provider = "Midtrans");

public static class ApiEndpoints
{
    public static void MapPlatformApi(this WebApplication app)
    {
        // ---------- auth (cookie) ----------
        app.MapPost("/auth/login", async (HttpContext ctx, SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users, AuditService audit) =>
        {
            var form = await ctx.Request.ReadFormAsync();
            var email = form["email"].ToString();
            var password = form["password"].ToString();
            var user = await users.FindByEmailAsync(email);
            if (user is not null)
            {
                var result = await signIn.PasswordSignInAsync(user, password, isPersistent: true, lockoutOnFailure: false);
                if (result.Succeeded)
                {
                    await audit.LogAsync(email, "Login", "Security", "Login berhasil");
                    return Results.Redirect("/");
                }
            }
            return Results.Redirect("/login?error=1");
        }).DisableAntiforgery().ExcludeFromDescription();

        app.MapPost("/auth/logout", async (SignInManager<ApplicationUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.Redirect("/login");
        }).DisableAntiforgery().ExcludeFromDescription();

        app.MapPost("/auth/register", async (HttpContext ctx, SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users, QuotaService quotas, AuditService audit) =>
        {
            var form = await ctx.Request.ReadFormAsync();
            var email = form["email"].ToString().Trim();
            var fullName = form["fullName"].ToString().Trim();
            var tenant = form["tenant"].ToString().Trim();
            var password = form["password"].ToString();
            var confirm = form["confirm"].ToString();

            if (password.Length < 6) return Results.Redirect("/register?error=" + Uri.EscapeDataString("Password minimal 6 karakter."));
            if (password != confirm) return Results.Redirect("/register?error=" + Uri.EscapeDataString("Konfirmasi password tidak cocok."));
            if (await users.FindByEmailAsync(email) is not null) return Results.Redirect("/register?error=" + Uri.EscapeDataString("Email sudah terdaftar."));

            var user = new ApplicationUser
            {
                UserName = email, Email = email, EmailConfirmed = true,
                FullName = string.IsNullOrWhiteSpace(fullName) ? email : fullName,
                TenantName = string.IsNullOrWhiteSpace(tenant) ? "self-service" : tenant,
                IsTenantAdmin = true,
            };
            var result = await users.CreateAsync(user, password);
            if (!result.Succeeded)
                return Results.Redirect("/register?error=" + Uri.EscapeDataString(string.Join("; ", result.Errors.Select(e => e.Description))));
            await users.AddToRoleAsync(user, "User");
            await quotas.SaveAsync(new UserQuota { OwnerId = user.Id });
            await audit.LogAsync(email, "Register", "Security", "Registrasi mandiri berhasil");
            await signIn.SignInAsync(user, isPersistent: true);
            return Results.Redirect("/");
        }).DisableAntiforgery().ExcludeFromDescription();

        app.MapPost("/auth/change-password", async (HttpContext ctx, SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users, AuditService audit) =>
        {
            if (ctx.User.Identity?.IsAuthenticated != true) return Results.Redirect("/login");
            var form = await ctx.Request.ReadFormAsync();
            var user = await users.GetUserAsync(ctx.User);
            if (user is null) return Results.Redirect("/login");
            var result = await users.ChangePasswordAsync(user, form["current"].ToString(), form["next"].ToString());
            if (!result.Succeeded)
                return Results.Redirect("/profile?msg=" + Uri.EscapeDataString(string.Join("; ", result.Errors.Select(e => e.Description))) + "&ok=0");
            await signIn.RefreshSignInAsync(user);
            await audit.LogAsync(user.Email!, "ChangePassword", "Security", "Password diubah");
            return Results.Redirect("/profile?msg=" + Uri.EscapeDataString("Password berhasil diubah.") + "&ok=1");
        }).DisableAntiforgery().ExcludeFromDescription();

        app.MapPost("/auth/update-profile", async (HttpContext ctx, SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users, AuditService audit) =>
        {
            if (ctx.User.Identity?.IsAuthenticated != true) return Results.Redirect("/login");
            var form = await ctx.Request.ReadFormAsync();
            var user = await users.GetUserAsync(ctx.User);
            if (user is null) return Results.Redirect("/login");
            user.FullName = form["fullName"].ToString().Trim();
            user.TenantName = form["tenant"].ToString().Trim();
            await users.UpdateAsync(user);
            await signIn.RefreshSignInAsync(user); // refresh FullName/Tenant claims
            await audit.LogAsync(user.Email!, "UpdateProfile", "Security", "Profil diperbarui");
            return Results.Redirect("/profile?msg=" + Uri.EscapeDataString("Profil diperbarui.") + "&ok=1");
        }).DisableAntiforgery().ExcludeFromDescription();

        // Demo self-service password reset (no email infra): verify email then set a new password.
        app.MapPost("/auth/reset-password", async (HttpContext ctx, UserManager<ApplicationUser> users, AuditService audit) =>
        {
            var form = await ctx.Request.ReadFormAsync();
            var email = form["email"].ToString().Trim();
            var password = form["password"].ToString();
            var confirm = form["confirm"].ToString();
            if (password.Length < 6) return Results.Redirect("/forgot-password?error=" + Uri.EscapeDataString("Password minimal 6 karakter."));
            if (password != confirm) return Results.Redirect("/forgot-password?error=" + Uri.EscapeDataString("Konfirmasi tidak cocok."));
            var user = await users.FindByEmailAsync(email);
            if (user is null) return Results.Redirect("/forgot-password?error=" + Uri.EscapeDataString("Email tidak ditemukan."));
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var result = await users.ResetPasswordAsync(user, token, password);
            if (!result.Succeeded)
                return Results.Redirect("/forgot-password?error=" + Uri.EscapeDataString(string.Join("; ", result.Errors.Select(e => e.Description))));
            await audit.LogAsync(email, "ResetPassword", "Security", "Reset password (self-service)");
            return Results.Redirect("/login?reset=1");
        }).DisableAntiforgery().ExcludeFromDescription();

        // ---------- REST API ----------
        var api = app.MapGroup("/api").AddEndpointFilter(async (ctx, next) =>
        {
            // optional API-key gate: set Api:Key to protect the public API
            var config = ctx.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
            var required = config["Api:Key"];
            if (!string.IsNullOrEmpty(required) &&
                ctx.HttpContext.Request.Headers["X-Api-Key"].ToString() != required &&
                ctx.HttpContext.User.Identity?.IsAuthenticated != true)
                return Results.Unauthorized();
            return await next(ctx);
        });

        const string apiUser = "api-client";

        // --- compute ---
        var vms = api.MapGroup("/vms").WithTags("Virtual Machines");
        vms.MapGet("/", async (VmService svc) => await svc.ListAsync());
        vms.MapGet("/gpu", async (VmService svc) => await svc.ListAsync(gpuOnly: true));
        vms.MapPost("/", async (CreateVmRequest req, VmService svc, AppDbContext db) =>
        {
            var owner = await db.Users.FirstAsync();
            var vm = new VirtualMachine
            {
                Name = req.Name, Flavor = req.Flavor, Image = req.Image, Vcpus = req.Vcpus, RamGb = req.RamGb,
                DiskGb = req.DiskGb, OwnerId = owner.Id, OwnerName = owner.FullName,
                GpuModel = req.GpuModel, GpuCount = req.GpuCount,
                GpuVendor = req.GpuCount > 0 ? (req.GpuModel?.Contains("AMD") == true ? GpuVendor.Amd : GpuVendor.Nvidia) : GpuVendor.None,
            };
            var result = await svc.CreateAsync(vm, apiUser);
            return result.Success ? Results.Created($"/api/vms/{vm.Id}", vm) : Results.BadRequest(result);
        });
        vms.MapPost("/{id:guid}/{action}", async (Guid id, string action, VmService svc) =>
        {
            if (action is not ("start" or "stop" or "reboot" or "delete")) return Results.BadRequest("action must be start|stop|reboot|delete");
            var result = await svc.LifecycleAsync(id, action, apiUser);
            return result.Success ? Results.Ok(result) : Results.BadRequest(result);
        });
        vms.MapGet("/{id:guid}/metrics", async (Guid id, AppDbContext db, SyntheticMetrics metrics) =>
        {
            var vm = await db.VirtualMachines.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id);
            if (vm is null) return Results.NotFound();
            return Results.Ok(new
            {
                vm.Name,
                cpu = metrics.Now(vm.Name, "cpu"),
                memory = metrics.Now(vm.Name, "mem"),
                disk = metrics.Now(vm.Name, "disk", 10, 85),
                gpu = vm.IsGpu ? metrics.Now(vm.Name, "gpu", 20, 99) : (double?)null,
                cpuSeries = metrics.Series(vm.Name, "cpu"),
            });
        });

        // --- databases ---
        var dbs = api.MapGroup("/databases").WithTags("Databases");
        dbs.MapGet("/", async (DatabaseService svc) => await svc.ListAsync());
        dbs.MapPost("/", async (CreateDbRequest req, DatabaseService svc, AppDbContext db) =>
        {
            if (!Enum.TryParse<DbEngine>(req.Engine, true, out var engine)) return Results.BadRequest("unknown engine");
            var owner = await db.Users.FirstAsync();
            var inst = new DatabaseInstance { Name = req.Name, Engine = engine, Version = req.Version, SizeGb = req.SizeGb, OwnerId = owner.Id, OwnerName = owner.FullName };
            var result = await svc.CreateAsync(inst, apiUser);
            return result.Success ? Results.Created($"/api/databases/{inst.Id}", inst) : Results.BadRequest(result);
        });
        dbs.MapPost("/{id:guid}/backup", async (Guid id, DatabaseService svc) => await svc.ActionAsync(id, "backup", apiUser));
        dbs.MapPost("/{id:guid}/{action}", async (Guid id, string action, DatabaseService svc) =>
        {
            if (action is not ("start" or "stop" or "scale" or "delete")) return Results.BadRequest("action must be start|stop|scale|delete");
            var result = await svc.ActionAsync(id, action, apiUser);
            return result.Success ? Results.Ok(result) : Results.BadRequest(result);
        });

        // --- kubernetes ---
        var k8s = api.MapGroup("/k8s").WithTags("Kubernetes");
        k8s.MapGet("/clusters", async (KubernetesService svc) => await svc.ListAsync());
        k8s.MapGet("/clusters/{id:guid}", async (Guid id, KubernetesService svc) =>
            await svc.GetAsync(id) is { } c ? Results.Ok(c) : Results.NotFound());
        k8s.MapPost("/pools/{poolId:guid}/scale", async (Guid poolId, [FromQuery] int nodes, KubernetesService svc) =>
            await svc.ScalePoolAsync(poolId, nodes, apiUser));
        k8s.MapPost("/pods/{podId:guid}/restart", async (Guid podId, KubernetesService svc) => await svc.RestartPodAsync(podId, apiUser));

        // --- storage / containers / gallery ---
        api.MapGet("/storage", async (StorageService svc) => await svc.ListAsync()).WithTags("Storage");
        api.MapGet("/containerapps", async (ContainerAppService svc) => await svc.ListAsync()).WithTags("Containers");
        api.MapDelete("/containerapps/{id:guid}", async (Guid id, ContainerAppService svc) => await svc.ActionAsync(id, "delete", apiUser)).WithTags("Containers");
        api.MapGet("/container-images", async (ContainerAppService svc) => await svc.CatalogAsync()).WithTags("Containers");
        api.MapGet("/gallery", async (AppGalleryService svc) => await svc.ListAsync()).WithTags("App Gallery");

        // --- tickets ---
        var tickets = api.MapGroup("/tickets").WithTags("Tickets");
        tickets.MapGet("/", async (TicketService svc) => await svc.ListAsync());
        tickets.MapPost("/", async (CreateTicketRequest req, TicketService svc, AppDbContext db) =>
        {
            var owner = await db.Users.FirstAsync();
            var priority = Enum.TryParse<TicketPriority>(req.Priority, true, out var p) ? p : TicketPriority.Medium;
            var ticket = await svc.CreateAsync(owner.Id, apiUser, req.Title, req.Description, req.Category, priority);
            return Results.Created($"/api/tickets/{ticket.Id}", ticket);
        });

        // --- billing / pricing / events / audit ---
        api.MapGet("/billing/usage", async ([FromQuery] int days, BillingService svc) => await svc.GetUsageAsync(null, days == 0 ? 30 : days)).WithTags("Billing");
        api.MapGet("/billing/summary", async (BillingService svc) => new
        {
            monthToDate = await svc.GetMonthToDateAsync(null),
            breakdown = await svc.GetBreakdownAsync(null),
        }).WithTags("Billing");
        api.MapGet("/prices", async (PricingService svc) => await svc.ListAsync()).WithTags("Billing");
        api.MapGet("/events", async (AppDbContext db) =>
            await db.ResourceEvents.AsNoTracking().OrderByDescending(e => e.Timestamp).Take(50).ToListAsync()).WithTags("Events");

        // --- SaaS AI ---
        var ai = api.MapGroup("/ai").WithTags("SaaS AI");
        ai.MapPost("/chat", async (AiPromptRequest req, SaasAiService svc) => new { content = await svc.ChatAsync(req.Prompt, req.Model) });
        ai.MapPost("/completion", async (AiPromptRequest req, SaasAiService svc) => new { content = await svc.CompleteAsync(req.Prompt) });
        ai.MapPost("/embedding", async (AiTextRequest req, SaasAiService svc) => new { embedding = await svc.EmbedAsync(req.Text) });
        ai.MapPost("/ocr", async (AiVisionRequest req, SaasAiService svc) => new { text = await svc.OcrAsync("api-upload", req.ImageUrl) });
        ai.MapPost("/vision", async (AiVisionRequest req, SaasAiService svc) => new { analysis = await svc.VisionAsync(req.Prompt, req.ImageUrl) });
        ai.MapPost("/speech/tts", async (AiTextRequest req, SaasAiService svc) =>
            Results.File(await svc.TextToSpeechAsync(req.Text), "audio/wav", "speech.wav"));
        ai.MapPost("/image", async (AiImageRequest req, SaasAiService svc) => new { image = await svc.GenerateImageAsync(req.Prompt) });
        ai.MapPost("/music", async (AiImageRequest req, SaasAiService svc) => new { audio = await svc.GenerateMusicAsync(req.Prompt) });

        // --- payments ---
        var pay = api.MapGroup("/payments").WithTags("Payments");
        pay.MapGet("/", async (PaymentService svc) => await svc.ListAsync());
        pay.MapPost("/", async (CreatePaymentRequest req, PaymentService svc, AppDbContext db) =>
        {
            var owner = await db.Users.FirstAsync();
            if (!Enum.TryParse<PayProvider>(req.Provider, true, out var provider)) return Results.BadRequest("unknown provider");
            var (tx, message) = await svc.CreateAsync(owner.Id, owner.FullName, req.Amount, req.Description, provider, apiUser);
            return Results.Created($"/api/payments/{tx.Id}", new { tx, message });
        });
        pay.MapPost("/{id:guid}/refresh", async (Guid id, PaymentService svc) =>
        {
            var (status, message) = await svc.RefreshStatusAsync(id, apiUser);
            return new { status = status.ToString(), message };
        });

        // Webhook endpoints (register these URLs at each payment provider's dashboard).
        app.MapPost("/api/payments/webhook/{provider}", async (string provider, HttpContext ctx, PaymentService svc) =>
        {
            if (!Enum.TryParse<PayProvider>(provider, true, out var p)) return Results.BadRequest();
            using var doc = await System.Text.Json.JsonDocument.ParseAsync(ctx.Request.Body);
            var root = doc.RootElement;
            // best-effort extraction across gateway payload shapes
            string? id =
                Get(root, "order_id") ?? Get(root, "external_id") ?? Get(root, "id") ??
                (root.TryGetProperty("data", out var d) ? Get(d, "id") ?? Get(d, "external_id") : null);
            string? rawStatus =
                Get(root, "transaction_status") ?? Get(root, "status") ?? Get(root, "payment_status") ??
                (root.TryGetProperty("data", out var d2) ? Get(d2, "status") : null);
            if (id is null) return Results.BadRequest("no transaction id in payload");
            var status = (rawStatus?.ToLowerInvariant()) switch
            {
                "capture" or "settlement" or "paid" or "settled" or "completed" or "succeeded" => PaymentStatus.Paid,
                "expire" or "expired" => PaymentStatus.Expired,
                "deny" or "cancel" or "failed" or "failure" or "voided" => PaymentStatus.Failed,
                "refund" or "refunded" or "partial_refund" => PaymentStatus.Refunded,
                _ => PaymentStatus.Pending,
            };
            var applied = await svc.ApplyWebhookAsync(p, id, status, $"webhook-{provider}");
            return applied ? Results.Ok(new { ok = true }) : Results.NotFound();

            static string? Get(System.Text.Json.JsonElement el, string name) =>
                el.ValueKind == System.Text.Json.JsonValueKind.Object &&
                el.TryGetProperty(name, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String
                    ? v.GetString() : null;
        }).WithTags("Payments").DisableAntiforgery();

        // --- AI Assistant (Clippy Cloud) ---
        api.MapPost("/assistant/chat", async (AssistantChatRequest req, AssistantService assistant, AppDbContext db) =>
        {
            var owner = await db.Users.FirstAsync();
            var sessionId = req.SessionId ?? (await assistant.CreateSessionAsync(owner.Id)).Id;
            var reply = await assistant.SendAsync(sessionId, owner.Id, owner.FullName, req.Message, []);
            return new { sessionId, reply = reply.Content };
        }).WithTags("AI Assistant");
    }
}
