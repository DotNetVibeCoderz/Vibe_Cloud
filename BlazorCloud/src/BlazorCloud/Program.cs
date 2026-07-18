using BlazorCloud.AI;
using BlazorCloud.Api;
using BlazorCloud.Components;
using BlazorCloud.Data;
using BlazorCloud.Domain;
using BlazorCloud.Services;
using BlazorCloud.Services.Infra;
using Microsoft.AspNetCore.Identity;

var builder = WebApplication.CreateBuilder(args);

// UI-editable overrides layered on top of appsettings.json
builder.Configuration.AddJsonFile("appsettings.overrides.json", optional: true, reloadOnChange: true);

// Blazor
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Data (multi-provider: Sqlite | SqlServer | MySql | PostgreSql)
builder.Services.AddMultiProviderDb(builder.Configuration);

// Identity + cookie auth, roles: Admin / User / Operator
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.AddIdentityCore<ApplicationUser>(o =>
    {
        o.Password.RequireNonAlphanumeric = false;
        o.Password.RequiredLength = 6;
        o.SignIn.RequireConfirmedAccount = false;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager()
    .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>()
    .AddDefaultTokenProviders();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/login";
    o.AccessDeniedPath = "/login";
    o.ExpireTimeSpan = TimeSpan.FromDays(7);
});
builder.Services.AddAuthorization(o =>
{
    o.AddPolicy("AdminOnly", p => p.RequireRole("Admin"));
    o.AddPolicy("Operators", p => p.RequireRole("Admin", "Operator"));
});
builder.Services.AddCascadingAuthenticationState();
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient();
// Real Operations client — TLS validation honors RealOps:InsecureTls (default: validate).
// Private clouds (OpenStack/Kubernetes) commonly use self-signed certs on internal endpoints.
builder.Services.AddHttpClient("realops").ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    ServerCertificateCustomValidationCallback = (_, _, _, errors) =>
        errors == System.Net.Security.SslPolicyErrors.None || builder.Configuration.GetValue("RealOps:InsecureTls", false),
});

// Platform services
builder.Services.AddSingleton<SettingsService>();
builder.Services.AddSingleton<OperationModeService>();
builder.Services.AddSingleton<SyntheticMetrics>();
builder.Services.AddSingleton<IInfraProvider, SimulatorInfraProvider>();
builder.Services.AddSingleton<IInfraProvider, RealInfraProvider>();
builder.Services.AddSingleton<InfraProviderSelector>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<ToastService>();
builder.Services.AddScoped<CurrentUserService>();
builder.Services.AddScoped<QuotaService>();
builder.Services.AddScoped<VmService>();
builder.Services.AddScoped<DatabaseService>();
builder.Services.AddScoped<StorageService>();
builder.Services.AddScoped<KubernetesService>();
builder.Services.AddScoped<ContainerAppService>();
builder.Services.AddScoped<AppGalleryService>();
builder.Services.AddScoped<BillingService>();
builder.Services.AddScoped<PricingService>();
builder.Services.AddScoped<TicketService>();
builder.Services.AddScoped<TerminalService>();
builder.Services.AddScoped<ScriptRunnerService>();
builder.Services.AddScoped<SaasAiService>();
builder.Services.AddScoped<IPaymentGateway, MidtransGateway>();
builder.Services.AddScoped<IPaymentGateway, XenditGateway>();
builder.Services.AddScoped<IPaymentGateway, StripeGateway>();
builder.Services.AddScoped<IPaymentGateway, PayPalGateway>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddFileStorage();
builder.Services.AddHostedService<EventSimulator>();

// AI Assistant (Semantic Kernel)
builder.Services.AddScoped<KernelFactory>();
builder.Services.AddScoped<AssistantService>();

// Minimal API + Swagger
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o => o.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo
{
    Title = "BlazorCloud API",
    Version = "v1",
    Description = "Minimal API BlazorCloud — provisioning, monitoring, billing, SaaS AI & AI Assistant. Set header X-Api-Key jika Api:Key dikonfigurasi.",
}));

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseStaticFiles();   // serves wwwroot/uploads (chat attachments)
app.MapStaticAssets();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.UseSwagger();
app.UseSwaggerUI(o => o.SwaggerEndpoint("/swagger/v1/swagger.json", "BlazorCloud API v1"));

app.MapPlatformApi();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// create schema + sample data on first run
await DbSeeder.SeedAsync(app.Services);

app.Run();
