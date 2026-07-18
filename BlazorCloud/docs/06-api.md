# Minimal API

Swagger UI: **`/swagger`**. Semua endpoint di grup `/api`. Bila `Api:Key` diisi, klien anonim wajib mengirim header `X-Api-Key` (user yang login lewat cookie bebas).

## Ringkasan Endpoint

| Area | Endpoint |
|---|---|
| VMs | `GET /api/vms`, `GET /api/vms/gpu`, `POST /api/vms`, `POST /api/vms/{id}/{start\|stop\|reboot\|delete}`, `GET /api/vms/{id}/metrics` |
| Databases | `GET /api/databases`, `POST /api/databases`, `POST /api/databases/{id}/backup`, `POST /api/databases/{id}/{action}` |
| Kubernetes | `GET /api/k8s/clusters`, `GET /api/k8s/clusters/{id}`, `POST /api/k8s/pools/{poolId}/scale?nodes=N`, `POST /api/k8s/pods/{podId}/restart` |
| Storage | `GET /api/storage` |
| Containers | `GET /api/containerapps`, `DELETE /api/containerapps/{id}`, `GET /api/container-images` |
| App Gallery | `GET /api/gallery` |
| Tickets | `GET /api/tickets`, `POST /api/tickets` |
| Billing | `GET /api/billing/usage?days=30`, `GET /api/billing/summary`, `GET /api/prices` |
| Payments | `GET /api/payments`, `POST /api/payments`, `POST /api/payments/{id}/refresh`, `POST /api/payments/webhook/{provider}` |
| Events | `GET /api/events` |
| SaaS AI | `POST /api/ai/chat`, `/completion`, `/embedding`, `/ocr`, `/vision`, `/speech/tts`, `/image`, `/music` |
| Assistant | `POST /api/assistant/chat` |
| Auth (cookie) | `POST /auth/login`, `POST /auth/logout` |

## Contoh

```bash
# provision VM
curl -X POST http://localhost:5295/api/vms \
  -H "Content-Type: application/json" \
  -d '{"name":"api-vm-01","flavor":"m1.medium"}'

# tanya Clippy Cloud
curl -X POST http://localhost:5295/api/assistant/chat \
  -H "Content-Type: application/json" \
  -d '{"message":"cek masalah"}'

# buat invoice pembayaran
curl -X POST http://localhost:5295/api/payments \
  -H "Content-Type: application/json" \
  -d '{"amount":500000,"description":"top-up","provider":"Midtrans"}'
```

Skrip infrastruktur (Python/JS) di halaman **Scripts** memakai API ini juga — lihat template bawaan.
