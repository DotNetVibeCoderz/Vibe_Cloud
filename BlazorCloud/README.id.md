# ☁️ BlazorCloud

**Cloud Operating System dengan AI Copilot** — portal cloud berbasis Blazor Server (.NET 10) dengan dukungan OpenStack/Kubernetes/GPU, layanan SaaS AI, AI Assistant ("Clippy Cloud") berbasis Semantic Kernel, pembayaran multi-gateway, dan mode ganda Simulator/Real Operations.

🇬🇧 [Read in English](README.md)

## Cara Menjalankan

```bash
cd src/BlazorCloud
dotnet run
```

Buka URL yang tercetak (mis. `http://localhost:5295`). Database SQLite dibuat & diisi sample data otomatis saat pertama kali dijalankan.

**Akun demo** (password semua: `P@ssw0rd!`)

| Email | Role |
|---|---|
| `admin@blazorcloud.io` | Admin |
| `operator@blazorcloud.io` | Operator |
| `budi@acme.co.id` | User (tenant admin) |
| `maya@datalab.ai` | User (tenant GPU/AI) |

## Fitur

- **Infrastruktur** — provisioning VM dengan template App Gallery, GPU VM (NVIDIA/AMD), Database-as-a-Service (PostgreSQL/MySQL/SQL Server/MongoDB/Redis) dengan backup & scaling, bucket storage (FileSystem/Azure Blob/S3/MinIO) dengan quota.
- **Kubernetes** — provisioning cluster multi node-pool dengan autoscaling, dashboard per cluster (pods, deployments, logs, metrik live), Container Apps dengan katalog image Docker populer.
- **AI Assistant Clippy Cloud** — Semantic Kernel dengan provider yang bisa dipilih (OpenAI, Anthropic, Gemini, Ollama). Chat multi-sesi, lampiran gambar & dokumen, render markdown lengkap. Kernel functions: pencarian internet (Tavily), scrape halaman, utilitas tanggal/matematika, ditambah fungsi platform untuk query resource, billing, problem checking, ticketing, provisioning, orkestrasi workflow, dan memori kontekstual. Tetap **berfungsi offline** dengan intent-router simulasi bila API key belum diisi.
- **Layanan SaaS AI** — LLM chat/completion/embedding, OCR & vision, speech (TTS/STT), creative AI (generasi gambar & musik). Default simulasi; real via API apa pun yang kompatibel OpenAI.
- **Simulator vs Real Operations** — Simulator (default) mensimulasikan semuanya dengan feedback realistis, metrik sintetis, dan simulasi event. Mode Real mengeksekusi ke OpenStack (Keystone/Nova) dan endpoint terkonfigurasi. Beralih ke Real membutuhkan konfirmasi ganda.
- **Payments** — multi-gateway: **Midtrans, Xendit, Stripe, PayPal**, plus transfer bank manual. Gateway tanpa API key otomatis memakai checkout simulasi end-to-end. Endpoint webhook tersedia (`/api/payments/webhook/{provider}`).
- **Governance** — RBAC ASP.NET Identity (Admin/User/Operator), audit log, quota per user, billing berbasis pemakaian dengan master data harga yang dikelola Admin.
- **Web Console** — syntax CLI Linux/Windows, `kubectl`/`docker`/`openstack`, SSH (real via SSH.NET), bantuan `ai <pertanyaan>`.
- **Infrastructure Scripts** — template C#/Python/JS dengan panel eksekusi dan riwayat. C# dieksekusi in-process via Roslyn terhadap objek API `Cloud`.
- **Minimal API + Swagger** — seluruh platform diekspos di `/api` dengan Swagger UI di `/swagger`; proteksi `X-Api-Key` opsional.

## Konfigurasi

Semua konfigurasi ada di `appsettings.json` dan bisa diubah dari halaman **Settings** dalam aplikasi (disimpan ke `appsettings.overrides.json`, langsung aktif tanpa restart):

- `Database:Provider` — `Sqlite` (default) | `SqlServer` | `MySql` | `PostgreSql`
- `Storage:Provider` — `FileSystem` (default) | `AzureBlob` | `S3` | `MinIO`
- `Ai:Provider` — `OpenAI` | `Anthropic` | `Gemini` | `Ollama` (+ API key/model per provider)
- `Payment:*` — key Midtrans/Xendit/Stripe/PayPal
- `OpenStack:*` — endpoint Keystone/Nova untuk mode Real

Dokumentasi lengkap ada di folder [docs](docs/).
