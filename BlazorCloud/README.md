# ☁️ BlazorCloud

**Cloud Operating System with AI Copilot** — a Blazor Server (.NET 10) cloud portal with OpenStack/Kubernetes/GPU support, SaaS AI services, an AI Assistant ("Clippy Cloud") built on Semantic Kernel, multi-provider payments, and a Simulator/Real Operations dual mode.

🇮🇩 [Baca dalam Bahasa Indonesia](README.id.md)

## Quick Start

```bash
cd src/BlazorCloud
dotnet run
```

Open the printed URL (e.g. `http://localhost:5295`). The SQLite database is created and seeded automatically on first run.

**Demo accounts** (password for all: `P@ssw0rd!`)

| Email | Role |
|---|---|
| `admin@blazorcloud.io` | Admin |
| `operator@blazorcloud.io` | Operator |
| `budi@acme.co.id` | User (tenant admin) |
| `maya@datalab.ai` | User (GPU/AI tenant) |

## Features

- **Infrastructure** — VM provisioning with App Gallery templates, GPU VMs (NVIDIA/AMD), Database-as-a-Service (PostgreSQL/MySQL/SQL Server/MongoDB/Redis) with backup & scaling, storage buckets (FileSystem/Azure Blob/S3/MinIO) with quotas.
- **Kubernetes** — cluster provisioning with multi node pools & autoscaling, per-cluster dashboard (pods, deployments, logs, live metrics), Container Apps with a popular Docker image catalog.
- **Clippy Cloud AI Assistant** — Semantic Kernel with selectable providers (OpenAI, Anthropic, Gemini, Ollama). Multi-session chat, image & document attachments, full markdown rendering. Kernel functions: web search (Tavily), page scraping, date/math utilities, plus platform functions for querying resources, billing, problem checking, ticketing, provisioning, workflow orchestration, and contextual memory. Works **offline** with a simulated intent-router when no API key is configured.
- **SaaS AI Services** — LLM chat/completion/embedding, OCR & vision, speech (TTS/STT), creative AI (image & music generation). Simulated by default; real via any OpenAI-compatible API.
- **Simulator vs Real Operations** — Simulator (default) simulates everything with realistic feedback, synthetic metrics and event simulation. Real mode executes against OpenStack (Keystone/Nova) and configured endpoints. Switching to Real requires double confirmation.
- **Payments** — multi-gateway: **Midtrans, Xendit, Stripe, PayPal**, plus manual bank transfer. Gateways without API keys fall back to a full simulated checkout. Webhook endpoints included (`/api/payments/webhook/{provider}`).
- **Governance** — ASP.NET Identity RBAC (Admin/User/Operator), audit logs, per-user quotas, usage-based billing with admin-managed price master data.
- **Web Console** — Linux/Windows CLI syntax, `kubectl`/`docker`/`openstack`, SSH (real via SSH.NET), `ai <question>` helper.
- **Infrastructure Scripts** — C#/Python/JS templates with an execution panel and history. C# runs in-process via Roslyn against a `Cloud` API object.
- **Minimal API + Swagger** — the whole platform is exposed at `/api` with Swagger UI at `/swagger`; optional `X-Api-Key` protection.

## Configuration

Everything lives in `appsettings.json` and can be edited from **Settings** in the app (persisted to `appsettings.overrides.json`, hot-reloaded):

- `Database:Provider` — `Sqlite` (default) | `SqlServer` | `MySql` | `PostgreSql`
- `Storage:Provider` — `FileSystem` (default) | `AzureBlob` | `S3` | `MinIO`
- `Ai:Provider` — `OpenAI` | `Anthropic` | `Gemini` | `Ollama` (+ API keys/models per provider)
- `Payment:*` — Midtrans/Xendit/Stripe/PayPal keys
- `OpenStack:*` — Keystone/Nova endpoints for Real mode

See the [docs](docs/) folder for full documentation.
