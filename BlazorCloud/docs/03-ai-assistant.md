# Clippy Cloud — AI Assistant

Clippy Cloud dibangun dengan **Microsoft Semantic Kernel** dan mendukung provider: **OpenAI, Anthropic, Gemini, Ollama** (dipilih via `Ai:Provider`). Anthropic memakai konektor kustom (`AnthropicChatCompletionService`) yang mengekspos kernel plugins sebagai Anthropic tools dan menyelesaikan `tool_use` dalam loop.

## Mode offline

Bila API key provider terpilih kosong, `SimulatedChatCompletionService` aktif: intent dikenali dari kata kunci (ID/EN) lalu langsung memanggil kernel function terkait — asisten tetap berguna penuh tanpa LLM.

## Kernel Functions

| Plugin | Fungsi | Kegunaan |
|---|---|---|
| `utility` | `current_datetime`, `calculate`, `days_between`, `add_days`, `format_currency` | tanggal/waktu & matematika |
| `web` | `web_search` (Tavily), `scrape_page`, `read_file_from_url` | internet & dokumen |
| `cloud` | `knowledge_base` | jawaban cepat fitur & dokumentasi |
| | `list_vms`, `get_vm_metrics`, `list_databases`, `list_clusters`, `list_storage` | informasi resource |
| | `check_problems`, `get_recent_events` | problem checking (analisis log & status) |
| | `create_vm`, `manage_vm`, `create_database`, `backup_database`, `scale_node_pool`, `deploy_container_app` | provisioning & lifecycle via bahasa natural |
| | `create_ticket`, `list_tickets` | ticketing |
| | `get_billing_summary`, `get_service_prices`, `get_my_quota`, `list_payments`, `create_payment` | billing & pembayaran |
| | `provision_full_stack` | orkestrasi workflow satu instruksi |
| | `remember_preference`, `get_preferences` | memori kontekstual (tersimpan per user) |

## Halaman Chat

- Multi-sesi (buat/hapus), reset sesi.
- Lampiran **gambar** (di-upload lalu disertakan sebagai image content — data URI, sehingga semua provider bisa membaca) dan **dokumen** (link disertakan ke pesan).
- Render markdown penuh via Markdig (tabel, media, kode).
- System prompt (persona), temperature, model, dan max tokens dikonfigurasi di appsettings / halaman Settings.

## API

`POST /api/assistant/chat` — `{ "message": "...", "sessionId": "opsional" }` → `{ sessionId, reply }`.
