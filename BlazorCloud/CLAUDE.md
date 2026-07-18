# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What This Is

**BlazorCloud** — a Blazor Server (.NET 10) "Cloud Operating System with AI Copilot": OpenStack/Kubernetes/GPU provisioning, SaaS AI services, a Semantic Kernel AI assistant ("Clippy Cloud"), multi-gateway payments, and a Simulator/Real Operations dual mode. Product spec lives in `requirements.md` (Bahasa Indonesia); UI copy is Indonesian.

## Commands

Run from `src/BlazorCloud` unless noted.

```bash
dotnet build                 # from repo root or project dir
dotnet run                   # serves on http://localhost:5295 (see Properties/launchSettings.json)
dotnet run --no-build        # after a separate build
```

- **First run auto-creates & seeds the SQLite DB** (`blazorcloud.db`) via `DbSeeder`. To reset data, delete `blazorcloud.db` and `appsettings.overrides.json`.
- **Login** at `/login`. Demo users all use password `P@ssw0rd!` (e.g. `admin@blazorcloud.io` = Admin, `operator@blazorcloud.io` = Operator, `budi@acme.co.id` = User).
- **Swagger** at `/swagger`; the whole platform is also a Minimal API under `/api`.
- No test project exists yet. To smoke-test, run the app and probe pages/endpoints over HTTP (login via `POST /auth/login` form to get an auth cookie).

There is no CI, lint config, or git repo here.

## Architecture (the load-bearing parts)

- **Simulator vs Real is the central abstraction.** All provisioning/lifecycle side-effects go through `IInfraProvider` (`Services/Infra/InfraProvider.cs`), resolved per-call by `InfraProviderSelector.Current` based on `OperationModeService`. `SimulatorInfraProvider` fakes success with latency; `RealInfraProvider` hits OpenStack Keystone/Nova. **The portal DB is always the source of truth for what the UI shows** — the infra provider only performs the external side-effect. When adding a resource operation, call the selector; never branch on mode inline in a page/service.
- **Resource services** (`Services/CloudResourceServices.cs`, `PlatformServices.cs`) use `IDbContextFactory<AppDbContext>` and create a short-lived context per operation (`await using`). Don't inject `AppDbContext` directly into singletons/background services — use the factory.
- **EF Core is multi-provider** (`Data/AppDbContext.cs` → `AddMultiProviderDb`): SQLite (default) / SqlServer / MySql / PostgreSql, chosen by `Database:Provider`. Schema via `EnsureCreated` (no migrations). If you change entities, existing `blazorcloud.db` must be deleted to pick up the new schema.
- **Config is UI-editable & hot-reloaded.** `SettingsService` writes `appsettings.overrides.json` (a config layer with `reloadOnChange`). Read config through `IConfiguration`/`SettingsService`, never cache values. The Settings page + `Field.razor` drive this; the `AllKeys` array in `SettingsPage.razor` must list any new key you want editable.
- **AI assistant** (`AI/`): `KernelFactory` builds a Semantic Kernel per request wired to the provider in `Ai:Provider` (OpenAI/Anthropic/Gemini/Ollama), falling back to `SimulatedChatCompletionService` (offline keyword intent-router) when no key is set. Anthropic uses the custom `AnthropicChatCompletionService` (implements tool-calling by exposing kernel plugins as Anthropic tools). Platform capabilities are kernel functions in `AI/Plugins/CloudOpsPlugin.cs` — add new assistant abilities there as `[KernelFunction]` methods.
- **Metrics & liveliness are synthetic.** `SyntheticMetrics` derives deterministic CPU/RAM/GPU series from resource name + wall clock (no storage). `EventSimulator` (a `BackgroundService`) only runs in Simulator mode and generates events/autoscaling/usage drift.
- **Payments** (`Services/PaymentServices.cs`): one `IPaymentGateway` per provider (Midtrans/Xendit/Stripe/PayPal). Unconfigured gateways (or Simulator mode) fall back to an internal simulated checkout at `/payments/pay/{id}`. Webhooks at `/api/payments/webhook/{provider}`.
- **Interactivity is global**: `App.razor` sets `<Routes @rendermode="InteractiveServer">` and `<HeadOutlet @rendermode="InteractiveServer">`, so the **entire tree including `MainLayout`, topbar, sidebar and their `@onclick` handlers is interactive** (theme toggle, hamburger, mode toggle all live here — they were dead when only pages were interactive). Prerendering is on, so component `OnInitializedAsync` runs twice (prerender + circuit); keep it idempotent and never do JS interop there (use `OnAfterRenderAsync`, and the existing code wraps stray JS calls in try/catch). Per-page `@rendermode InteractiveServer` directives remain but are now redundant.
- **UI**: pages under `Components/Pages`, reusable bits under `Components/Shared` (`Modal`, `StatusBadge`, `StatCard`, `MarkdownView`, `ChartCanvas`, `Field`). Charts use Chart.js 2.9.4 via the `ChartCanvas` JS-interop wrapper (pass an anonymous config object matching Chart.js 2.x shape, lowercase props); topology uses D3 v7 (`wwwroot/js/app.js`). Design system is **Facebook-style** in `wwwroot/app.css` (blue `#1877f2`, gray `#f0f2f5`, flat cards, pill badges) with full `[data-theme]` dark/light; theme is applied to `<html data-theme>` before paint (inline script in `App.razor`) and toggled by `ThemeToggle` via `bcloud.setTheme`/`initTheme` (persisted in localStorage).
- **Auth pages & flows**: `/login`, `/register`, `/forgot-password` (anonymous, EmptyLayout), `/profile` (change password, update name/tenant). All auth mutations go through form POSTs to Minimal API endpoints in `ApiEndpoints.cs` (`/auth/login|logout|register|change-password|update-profile|reset-password`) because the auth cookie can't be set from an interactive Blazor circuit — `SignInManager`/`UserManager` run in the HTTP context there. `reset-password` is a demo self-service reset (no email infra).

## Conventions

- **Auth-scoped data**: get the caller via `CurrentUserService.GetAsync()`. Operators/Admins (`CanOperate`) see all tenants; regular users see only their own `OwnerId`. Follow this pattern in new pages/queries.
- **Every mutating operation writes an audit log** (`AuditService.LogAsync`) and surfaces a `ToastService` message in the UI.
- **New API enums serialize as strings** — the JSON options add `JsonStringEnumConverter` in `Program.cs`.
- Razor gotcha: inline lambdas with a string literal argument in an event handler need parens — `@onclick="@(() => ActionAsync(vm, \"stop\"))"` — or extract a method.

## Docs

`README.md` (EN) / `README.id.md` (ID) at root; `docs/` has architecture, configuration, ai-assistant, simulator-vs-real, payments, api. The in-app `/docs` page renders these markdown files.
