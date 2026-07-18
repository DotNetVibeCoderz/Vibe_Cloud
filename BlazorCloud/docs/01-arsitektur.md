# Arsitektur BlazorCloud

## Ringkasan

BlazorCloud adalah aplikasi **Blazor Server (.NET 10)** tunggal (`src/BlazorCloud`) dengan render mode Interactive Server per halaman. Database portal adalah *source of truth* untuk semua resource yang tampil; eksekusi side-effect dipisahkan lewat abstraksi provider Simulator/Real.

```
┌────────────────────────────────────────────────────────────┐
│ Components/ (Blazor UI, neo-brutalism soft, dark/light)    │
│   Pages: Dashboard, VMs, GPU, DB, Storage, K8s, Container, │
│   Gallery, AI Services, Assistant, Terminal, Scripts,      │
│   Tickets, Billing, Payments, Pricing, Audit, Users,       │
│   Settings, Docs, Login                                    │
├────────────────────────────────────────────────────────────┤
│ Api/ (Minimal API + Swagger di /swagger)                   │
├────────────────────────────────────────────────────────────┤
│ Services/                                                  │
│   VmService, DatabaseService, StorageService,              │
│   KubernetesService, ContainerAppService, AppGallery,      │
│   Billing, Pricing, Ticket, Quota, Audit, Payment,         │
│   Terminal, ScriptRunner (Roslyn), SaasAi, Settings,       │
│   SyntheticMetrics, EventSimulator (BackgroundService)     │
│                                                            │
│   Infra/IInfraProvider ──► SimulatorInfraProvider          │
│                        └─► RealInfraProvider (Keystone/    │
│                            Nova HTTP)                      │
├────────────────────────────────────────────────────────────┤
│ AI/ (Semantic Kernel)                                      │
│   KernelFactory (OpenAI/Anthropic/Gemini/Ollama/Simulated) │
│   AnthropicChatCompletionService (custom, tool-calling)    │
│   SimulatedChatCompletionService (offline intent router)   │
│   Plugins: utility, web (Tavily/scrape), cloud (platform)  │
├────────────────────────────────────────────────────────────┤
│ Data/ AppDbContext (EF Core multi-provider) + DbSeeder     │
│   SQLite (default) | SQL Server | MySQL | PostgreSQL       │
└────────────────────────────────────────────────────────────┘
```

## Pola kunci

- **Simulator/Real**: setiap operasi provisioning memanggil `InfraProviderSelector.Current.ExecuteAsync(...)`. `SimulatorInfraProvider` memberi latensi & feedback realistis; `RealInfraProvider` autentikasi Keystone lalu memanggil Nova (VM lifecycle) — resource lain gagal dengan pesan konfigurasi yang jelas.
- **Metrik sintetis**: `SyntheticMetrics` menghitung nilai deterministik dari nama resource + jam dinding (fungsi sinus berlapis) sehingga grafik konsisten tanpa penyimpanan.
- **EventSimulator**: `BackgroundService` yang (hanya di mode Simulator) menuntaskan provisioning, membangkitkan event error/downtime/scaling/failover, menggeser autoscaling node pool, dan menambah pemakaian storage.
- **Settings hot-reload**: `SettingsService` menulis `appsettings.overrides.json` (layer konfigurasi dengan `reloadOnChange: true`), sehingga perubahan dari UI langsung aktif.
- **Charts**: Chart.js 2.9.4 via wrapper `ChartCanvas` (JS interop, konfigurasi objek anonim); topologi memakai D3 v7 force layout.

## Identity & RBAC

ASP.NET Identity Core + cookie. Role: `Admin`, `Operator`, `User`. Policy: `AdminOnly`, `Operators`. Login lewat form POST `/auth/login` (SignInManager), klaim `FullName`/`Tenant` ditambahkan via `AppClaimsPrincipalFactory`. User non-operator hanya melihat resource miliknya di dashboard/billing/tickets.
