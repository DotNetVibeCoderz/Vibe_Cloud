# Payments (Multi-Gateway)

BlazorCloud mendukung beberapa payment service sekaligus lewat abstraksi `IPaymentGateway`:

| Provider | Integrasi | Konfigurasi |
|---|---|---|
| **Midtrans** | Snap (`/snap/v1/transactions`), cek status `/v2/{order_id}/status` | `Payment:Midtrans:ServerKey`, `IsProduction` |
| **Xendit** | Invoice API (`/v2/invoices`) | `Payment:Xendit:ApiKey` |
| **Stripe** | Checkout Session (`/v1/checkout/sessions`) | `Payment:Stripe:SecretKey` |
| **PayPal** | Orders v2 (OAuth + `/v2/checkout/orders`); IDR dikonversi ke USD via `IdrPerUsd` | `Payment:PayPal:ClientId`, `Secret`, `IsSandbox` |
| **BankTransfer** | Manual — verifikasi oleh Operator/Admin | — |

## Alur

1. **Buat pembayaran** di halaman `/payments` (atau tombol *Bayar Tagihan* di Billing): pilih *bayar tagihan bulan ini* (jumlah otomatis dari usage) atau *top-up/custom*, pilih provider.
2. Bila mode **Real** dan gateway punya API key → transaksi dibuat di gateway, user diarahkan ke `PaymentUrl` asli (Snap/Invoice/Checkout/Approve link).
3. Bila **Simulator** atau key kosong → dibuat **checkout simulasi** internal (`/payments/pay/{id}`) dengan pilihan metode (GoPay/OVO/QRIS/VA/kartu) yang menandai invoice lunas end-to-end.
4. Status diperbarui lewat:
   - **Webhook**: `POST /api/payments/webhook/{midtrans|xendit|stripe|paypal}` — daftarkan URL ini di dashboard gateway; payload dipetakan best-effort (order_id/external_id/id + status).
   - **Poll manual**: tombol 🔄 di halaman Payments (`RefreshStatusAsync`).
   - **Verifikasi operator**: tombol ✔ untuk transfer manual.

Semua transaksi tercatat di tabel `PaymentTransactions` dan setiap perubahan masuk audit log. Clippy Cloud juga bisa: `"buat pembayaran tagihan bulan ini via Xendit"` (fungsi `create_payment`) dan `"daftar invoice"` (`list_payments`).

## API

- `GET /api/payments` — daftar transaksi
- `POST /api/payments` — `{ amount, description, provider }`
- `POST /api/payments/{id}/refresh` — sinkron status dari gateway
