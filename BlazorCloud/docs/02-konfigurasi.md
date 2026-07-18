# Konfigurasi

Semua konfigurasi berada di `appsettings.json`. Perubahan dari halaman **Settings** (Admin) disimpan ke `appsettings.overrides.json` dan langsung aktif (hot-reload) — kecuali `Database:Provider` yang membutuhkan restart.

## Database (multi-provider)

```json
"Database": { "Provider": "Sqlite" },
"ConnectionStrings": {
  "Sqlite": "Data Source=blazorcloud.db",
  "SqlServer": "Server=localhost;Database=BlazorCloud;Trusted_Connection=True;TrustServerCertificate=True",
  "MySql": "Server=localhost;Database=blazorcloud;User=root;Password=;",
  "PostgreSql": "Host=localhost;Database=blazorcloud;Username=postgres;Password=postgres"
}
```

Provider: `Sqlite` (default), `SqlServer`, `PostgreSql`, `MySql`. Skema dibuat via `EnsureCreated` + seeding otomatis. Catatan: provider MySQL memakai Pomelo 9 (EF Core 9) berdampingan dengan EF Core 10 — berfungsi best-effort.

## Storage upload/attachment

```json
"Storage": { "Provider": "FileSystem" }
```

`FileSystem` (default, `wwwroot/uploads`), `AzureBlob` (connection string + container), `S3`/`MinIO` (untuk MinIO isi `ServiceUrl`, mis. `http://localhost:9000`).

## AI Assistant (Clippy Cloud)

```json
"Ai": {
  "Provider": "OpenAI",          // OpenAI | Anthropic | Gemini | Ollama
  "SystemPrompt": "…persona…",
  "Temperature": 0.7,
  "MaxTokens": 2048
}
```

- Tanpa API key → mode **demo offline** (intent router simulasi, tetap bisa query resource & provisioning).
- `Ai:OpenAI:BaseUrl` memungkinkan endpoint OpenAI-compatible (OpenRouter, vLLM, dll).
- `Ai:Tavily:ApiKey` mengaktifkan pencarian internet nyata untuk fungsi `web_search`.
- `Ai:SaaS:*` adalah endpoint terpisah untuk halaman **SaaS AI** & API `/api/ai/*`.

## OpenStack (Real Operations)

```json
"OpenStack": { "AuthUrl": "https://keystone:5000/v3", "NovaUrl": "https://nova:8774/v2.1/<project>", ... }
```

Dipakai `RealInfraProvider` saat mode Real: token Keystone → aksi Nova (create/start/stop/reboot/delete VM).

## Payment

```json
"Payment": {
  "DefaultProvider": "Midtrans",
  "Currency": "IDR",
  "Midtrans": { "ServerKey": "", "IsProduction": false },
  "Xendit":   { "ApiKey": "" },
  "Stripe":   { "SecretKey": "" },
  "PayPal":   { "ClientId": "", "Secret": "", "IsSandbox": true, "IdrPerUsd": 16000 }
}
```

Lihat `05-payments.md`.

## API publik

`Api:Key` — bila diisi, semua endpoint `/api/*` untuk klien anonim wajib mengirim header `X-Api-Key`. Kosong = terbuka (cocok untuk demo/simulator).
