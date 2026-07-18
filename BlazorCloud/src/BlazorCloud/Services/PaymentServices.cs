using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using BlazorCloud.Data;
using BlazorCloud.Domain;
using Microsoft.EntityFrameworkCore;

namespace BlazorCloud.Services;

public record PaymentInitResult(bool Success, string PaymentUrl, string ExternalId, string Message)
{
    public static PaymentInitResult Fail(string msg) => new(false, "", "", msg);
}

/// <summary>
/// One implementation per payment service. A gateway is "configured" when its keys are
/// present in configuration; otherwise PaymentService falls back to the internal
/// simulated checkout so the flow works end-to-end offline.
/// </summary>
public interface IPaymentGateway
{
    PayProvider Provider { get; }
    bool Configured { get; }
    Task<PaymentInitResult> CreateAsync(PaymentTransaction tx);
    /// <summary>Poll the gateway for the current status (used by the Check button; webhooks also update status).</summary>
    Task<PaymentStatus?> CheckAsync(PaymentTransaction tx);
}

// ---------------------------------------------------------------- Midtrans (Snap)
public class MidtransGateway(IConfiguration config, IHttpClientFactory httpFactory) : IPaymentGateway
{
    public PayProvider Provider => PayProvider.Midtrans;
    public bool Configured => !string.IsNullOrWhiteSpace(config["Payment:Midtrans:ServerKey"]);

    private HttpClient Client()
    {
        var http = httpFactory.CreateClient("payment");
        var auth = Convert.ToBase64String(Encoding.UTF8.GetBytes(config["Payment:Midtrans:ServerKey"] + ":"));
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", auth);
        return http;
    }

    private string BaseUrl => config.GetValue("Payment:Midtrans:IsProduction", false)
        ? "https://app.midtrans.com" : "https://app.sandbox.midtrans.com";
    private string ApiUrl => config.GetValue("Payment:Midtrans:IsProduction", false)
        ? "https://api.midtrans.com" : "https://api.sandbox.midtrans.com";

    public async Task<PaymentInitResult> CreateAsync(PaymentTransaction tx)
    {
        var body = new
        {
            transaction_details = new { order_id = tx.InvoiceNumber, gross_amount = (long)tx.Amount },
            item_details = new[] { new { id = "cloud-usage", price = (long)tx.Amount, quantity = 1, name = Truncate(tx.Description, 50) } },
            customer_details = new { first_name = tx.OwnerName },
        };
        var resp = await Client().PostAsync($"{BaseUrl}/snap/v1/transactions",
            new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"));
        var json = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode) return PaymentInitResult.Fail($"Midtrans {(int)resp.StatusCode}: {json}");
        using var doc = JsonDocument.Parse(json);
        return new PaymentInitResult(true,
            doc.RootElement.GetProperty("redirect_url").GetString() ?? "",
            tx.InvoiceNumber,
            "Midtrans Snap transaction dibuat.");
    }

    public async Task<PaymentStatus?> CheckAsync(PaymentTransaction tx)
    {
        var resp = await Client().GetAsync($"{ApiUrl}/v2/{Uri.EscapeDataString(tx.ExternalId)}/status");
        if (!resp.IsSuccessStatusCode) return null;
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var status = doc.RootElement.TryGetProperty("transaction_status", out var s) ? s.GetString() : null;
        return status switch
        {
            "capture" or "settlement" => PaymentStatus.Paid,
            "deny" or "cancel" or "failure" => PaymentStatus.Failed,
            "expire" => PaymentStatus.Expired,
            "refund" or "partial_refund" => PaymentStatus.Refunded,
            _ => PaymentStatus.Pending,
        };
    }

    private static string Truncate(string s, int len) => s.Length <= len ? s : s[..len];
}

// ---------------------------------------------------------------- Xendit (Invoice)
public class XenditGateway(IConfiguration config, IHttpClientFactory httpFactory) : IPaymentGateway
{
    public PayProvider Provider => PayProvider.Xendit;
    public bool Configured => !string.IsNullOrWhiteSpace(config["Payment:Xendit:ApiKey"]);

    private HttpClient Client()
    {
        var http = httpFactory.CreateClient("payment");
        var auth = Convert.ToBase64String(Encoding.UTF8.GetBytes(config["Payment:Xendit:ApiKey"] + ":"));
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", auth);
        return http;
    }

    public async Task<PaymentInitResult> CreateAsync(PaymentTransaction tx)
    {
        var body = new
        {
            external_id = tx.InvoiceNumber,
            amount = (long)tx.Amount,
            description = tx.Description,
            currency = tx.Currency,
        };
        var resp = await Client().PostAsync("https://api.xendit.co/v2/invoices",
            new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"));
        var json = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode) return PaymentInitResult.Fail($"Xendit {(int)resp.StatusCode}: {json}");
        using var doc = JsonDocument.Parse(json);
        return new PaymentInitResult(true,
            doc.RootElement.GetProperty("invoice_url").GetString() ?? "",
            doc.RootElement.GetProperty("id").GetString() ?? tx.InvoiceNumber,
            "Xendit invoice dibuat.");
    }

    public async Task<PaymentStatus?> CheckAsync(PaymentTransaction tx)
    {
        var resp = await Client().GetAsync($"https://api.xendit.co/v2/invoices/{Uri.EscapeDataString(tx.ExternalId)}");
        if (!resp.IsSuccessStatusCode) return null;
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return (doc.RootElement.TryGetProperty("status", out var s) ? s.GetString() : null) switch
        {
            "PAID" or "SETTLED" => PaymentStatus.Paid,
            "EXPIRED" => PaymentStatus.Expired,
            _ => PaymentStatus.Pending,
        };
    }
}

// ---------------------------------------------------------------- Stripe (Checkout Session)
public class StripeGateway(IConfiguration config, IHttpClientFactory httpFactory) : IPaymentGateway
{
    public PayProvider Provider => PayProvider.Stripe;
    public bool Configured => !string.IsNullOrWhiteSpace(config["Payment:Stripe:SecretKey"]);

    private HttpClient Client()
    {
        var http = httpFactory.CreateClient("payment");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", config["Payment:Stripe:SecretKey"]);
        return http;
    }

    public async Task<PaymentInitResult> CreateAsync(PaymentTransaction tx)
    {
        var successUrl = (config["Payment:ReturnUrl"] ?? "http://localhost:5000/payments") + "?paid=" + tx.Id;
        var form = new Dictionary<string, string>
        {
            ["mode"] = "payment",
            ["success_url"] = successUrl,
            ["cancel_url"] = successUrl,
            ["client_reference_id"] = tx.InvoiceNumber,
            ["line_items[0][quantity]"] = "1",
            ["line_items[0][price_data][currency]"] = tx.Currency.ToLowerInvariant(),
            ["line_items[0][price_data][unit_amount]"] = ((long)(tx.Currency == "IDR" ? tx.Amount * 100 : tx.Amount * 100)).ToString(),
            ["line_items[0][price_data][product_data][name]"] = tx.Description.Length > 0 ? tx.Description : tx.InvoiceNumber,
        };
        var resp = await Client().PostAsync("https://api.stripe.com/v1/checkout/sessions", new FormUrlEncodedContent(form));
        var json = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode) return PaymentInitResult.Fail($"Stripe {(int)resp.StatusCode}: {json}");
        using var doc = JsonDocument.Parse(json);
        return new PaymentInitResult(true,
            doc.RootElement.GetProperty("url").GetString() ?? "",
            doc.RootElement.GetProperty("id").GetString() ?? "",
            "Stripe checkout session dibuat.");
    }

    public async Task<PaymentStatus?> CheckAsync(PaymentTransaction tx)
    {
        var resp = await Client().GetAsync($"https://api.stripe.com/v1/checkout/sessions/{Uri.EscapeDataString(tx.ExternalId)}");
        if (!resp.IsSuccessStatusCode) return null;
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return (doc.RootElement.TryGetProperty("payment_status", out var s) ? s.GetString() : null) switch
        {
            "paid" => PaymentStatus.Paid,
            "unpaid" => PaymentStatus.Pending,
            _ => PaymentStatus.Pending,
        };
    }
}

// ---------------------------------------------------------------- PayPal (Orders v2)
public class PayPalGateway(IConfiguration config, IHttpClientFactory httpFactory) : IPaymentGateway
{
    public PayProvider Provider => PayProvider.PayPal;
    public bool Configured => !string.IsNullOrWhiteSpace(config["Payment:PayPal:ClientId"]) &&
                              !string.IsNullOrWhiteSpace(config["Payment:PayPal:Secret"]);

    private string BaseUrl => config.GetValue("Payment:PayPal:IsSandbox", true)
        ? "https://api-m.sandbox.paypal.com" : "https://api-m.paypal.com";

    private async Task<HttpClient> ClientAsync()
    {
        var http = httpFactory.CreateClient("payment");
        var auth = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{config["Payment:PayPal:ClientId"]}:{config["Payment:PayPal:Secret"]}"));
        using var tokenReq = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/v1/oauth2/token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "client_credentials" }),
        };
        tokenReq.Headers.Authorization = new AuthenticationHeaderValue("Basic", auth);
        var tokenResp = await http.SendAsync(tokenReq);
        tokenResp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await tokenResp.Content.ReadAsStringAsync());
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", doc.RootElement.GetProperty("access_token").GetString());
        return http;
    }

    public async Task<PaymentInitResult> CreateAsync(PaymentTransaction tx)
    {
        var http = await ClientAsync();
        // PayPal doesn't support IDR — convert roughly for demo purposes (rate in config).
        var rate = config.GetValue("Payment:PayPal:IdrPerUsd", 16000m);
        var (currency, amount) = tx.Currency == "IDR" ? ("USD", Math.Round(tx.Amount / rate, 2)) : (tx.Currency, tx.Amount);
        var body = new
        {
            intent = "CAPTURE",
            purchase_units = new[]
            {
                new { reference_id = tx.InvoiceNumber, amount = new { currency_code = currency, value = amount.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) } },
            },
        };
        var resp = await http.PostAsync($"{BaseUrl}/v2/checkout/orders",
            new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"));
        var json = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode) return PaymentInitResult.Fail($"PayPal {(int)resp.StatusCode}: {json}");
        using var doc = JsonDocument.Parse(json);
        var approve = doc.RootElement.GetProperty("links").EnumerateArray()
            .FirstOrDefault(l => l.GetProperty("rel").GetString() == "approve");
        return new PaymentInitResult(true,
            approve.ValueKind == JsonValueKind.Object ? approve.GetProperty("href").GetString() ?? "" : "",
            doc.RootElement.GetProperty("id").GetString() ?? "",
            "PayPal order dibuat.");
    }

    public async Task<PaymentStatus?> CheckAsync(PaymentTransaction tx)
    {
        var http = await ClientAsync();
        var resp = await http.GetAsync($"{BaseUrl}/v2/checkout/orders/{Uri.EscapeDataString(tx.ExternalId)}");
        if (!resp.IsSuccessStatusCode) return null;
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return (doc.RootElement.TryGetProperty("status", out var s) ? s.GetString() : null) switch
        {
            "COMPLETED" or "APPROVED" => PaymentStatus.Paid,
            "VOIDED" => PaymentStatus.Failed,
            _ => PaymentStatus.Pending,
        };
    }
}

// ---------------------------------------------------------------- Service
public class PaymentService(
    IDbContextFactory<AppDbContext> factory,
    IEnumerable<IPaymentGateway> gateways,
    OperationModeService mode,
    AuditService audit,
    IConfiguration config)
{
    public record GatewayInfo(PayProvider Provider, bool Configured, string Label);

    public List<GatewayInfo> Gateways()
    {
        var list = gateways.Select(g => new GatewayInfo(g.Provider, g.Configured,
            g.Configured ? "siap (live)" : "simulasi — isi API key di Settings")).ToList();
        list.Add(new GatewayInfo(PayProvider.BankTransfer, false, "manual / verifikasi operator"));
        return list;
    }

    public async Task<List<PaymentTransaction>> ListAsync(string? ownerId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var q = db.PaymentTransactions.AsNoTracking().AsQueryable();
        if (ownerId is not null) q = q.Where(t => t.OwnerId == ownerId);
        return await q.OrderByDescending(t => t.CreatedAt).ToListAsync();
    }

    public async Task<PaymentTransaction?> GetAsync(Guid id)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.PaymentTransactions.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
    }

    public async Task<(PaymentTransaction Tx, string Message)> CreateAsync(
        string ownerId, string ownerName, decimal amount, string description, PayProvider provider, string userName)
    {
        await using var db = await factory.CreateDbContextAsync();
        var count = await db.PaymentTransactions.CountAsync();
        var tx = new PaymentTransaction
        {
            InvoiceNumber = $"INV-{DateTime.UtcNow:yyyyMM}-{count + 1001}",
            OwnerId = ownerId, OwnerName = ownerName,
            Amount = Math.Round(amount, 0), Description = description,
            Currency = config["Payment:Currency"] ?? "IDR",
            Provider = provider,
        };

        var gateway = gateways.FirstOrDefault(g => g.Provider == provider);
        string message;
        // Real gateway only outside Simulator mode and with keys configured; BankTransfer is always manual.
        if (!mode.IsSimulator && gateway is { Configured: true })
        {
            try
            {
                var result = await gateway.CreateAsync(tx);
                if (result.Success)
                {
                    tx.PaymentUrl = result.PaymentUrl;
                    tx.ExternalId = result.ExternalId;
                    message = result.Message;
                }
                else
                {
                    tx.Simulated = true;
                    tx.PaymentUrl = $"/payments/pay/{tx.Id}";
                    message = $"{result.Message} — fallback ke checkout simulasi.";
                }
            }
            catch (Exception ex)
            {
                tx.Simulated = true;
                tx.PaymentUrl = $"/payments/pay/{tx.Id}";
                message = $"Gateway error: {ex.Message} — fallback ke checkout simulasi.";
            }
        }
        else
        {
            tx.Simulated = true;
            tx.ExternalId = $"sim-{tx.Id.ToString()[..8]}";
            tx.PaymentUrl = $"/payments/pay/{tx.Id}";
            message = provider == PayProvider.BankTransfer
                ? "Instruksi transfer dibuat — menunggu verifikasi operator."
                : $"[{(mode.IsSimulator ? "simulator" : "belum dikonfigurasi")}] checkout simulasi {provider} dibuat.";
        }

        db.PaymentTransactions.Add(tx);
        await db.SaveChangesAsync();
        await audit.LogAsync(userName, "CreatePayment", "Billing", $"{tx.InvoiceNumber} Rp {tx.Amount:N0} via {provider}: {message}");
        return (tx, message);
    }

    public async Task<bool> MarkPaidAsync(Guid id, string via, string byUser)
    {
        await using var db = await factory.CreateDbContextAsync();
        var tx = await db.PaymentTransactions.FirstOrDefaultAsync(t => t.Id == id);
        if (tx is null || tx.Status == PaymentStatus.Paid) return false;
        tx.Status = PaymentStatus.Paid;
        tx.PaidAt = DateTime.UtcNow;
        tx.PaidVia = via;
        db.ResourceEvents.Add(new ResourceEvent
        {
            ResourceType = "Billing", ResourceName = tx.InvoiceNumber, EventType = SimEventType.Info,
            Severity = "info", Message = $"Pembayaran Rp {tx.Amount:N0} diterima via {via}",
        });
        await db.SaveChangesAsync();
        await audit.LogAsync(byUser, "PaymentReceived", "Billing", $"{tx.InvoiceNumber} Rp {tx.Amount:N0} via {via}");
        return true;
    }

    /// <summary>Manual "Cek Status" — polls the real gateway when available.</summary>
    public async Task<(PaymentStatus Status, string Message)> RefreshStatusAsync(Guid id, string userName)
    {
        await using var db = await factory.CreateDbContextAsync();
        var tx = await db.PaymentTransactions.FirstOrDefaultAsync(t => t.Id == id);
        if (tx is null) return (PaymentStatus.Failed, "Transaksi tidak ditemukan.");
        if (tx.Simulated) return (tx.Status, "Transaksi simulasi — selesaikan lewat halaman checkout simulasi.");

        var gateway = gateways.FirstOrDefault(g => g.Provider == tx.Provider);
        if (gateway is not { Configured: true }) return (tx.Status, "Gateway tidak dikonfigurasi.");
        try
        {
            var status = await gateway.CheckAsync(tx);
            if (status is null) return (tx.Status, "Gagal mengambil status dari gateway.");
            if (status != tx.Status)
            {
                tx.Status = status.Value;
                if (status == PaymentStatus.Paid) { tx.PaidAt = DateTime.UtcNow; tx.PaidVia = "gateway-poll"; }
                await db.SaveChangesAsync();
                await audit.LogAsync(userName, "PaymentStatusSync", "Billing", $"{tx.InvoiceNumber} → {status}");
            }
            return (tx.Status, $"Status terbaru: {tx.Status}");
        }
        catch (Exception ex)
        {
            return (tx.Status, $"Error: {ex.Message}");
        }
    }

    /// <summary>Webhook entry point — locates the transaction by external/order id and applies the status.</summary>
    public async Task<bool> ApplyWebhookAsync(PayProvider provider, string externalOrInvoiceId, PaymentStatus status, string via)
    {
        await using var db = await factory.CreateDbContextAsync();
        var tx = await db.PaymentTransactions.FirstOrDefaultAsync(t =>
            t.Provider == provider && (t.ExternalId == externalOrInvoiceId || t.InvoiceNumber == externalOrInvoiceId));
        if (tx is null) return false;
        tx.Status = status;
        if (status == PaymentStatus.Paid) { tx.PaidAt = DateTime.UtcNow; tx.PaidVia = via; }
        await db.SaveChangesAsync();
        await audit.LogAsync("webhook", "PaymentWebhook", "Billing", $"{tx.InvoiceNumber} ({provider}) → {status} via {via}");
        return true;
    }
}
