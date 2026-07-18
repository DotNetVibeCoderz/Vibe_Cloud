# Simulator vs Real Operations

## Simulator (default)

- Semua aksi provisioning/lifecycle disimulasikan dengan latensi & pesan sukses realistis (`SimulatorInfraProvider`).
- **Mock resource states** — VM, DB, cluster tampak aktif dengan IP, endpoint, dan status hidup.
- **Synthetic metrics** — CPU/RAM/GPU/disk dihitung deterministik (`SyntheticMetrics`) sehingga grafik live konsisten.
- **Event simulation** — `EventSimulator` membangkitkan error, downtime, scaling, failover, backup secara periodik; menuntaskan provisioning; menggeser autoscaling & pemakaian storage.
- Payment memakai **checkout simulasi internal** (`/payments/pay/{id}`).
- Script Python/JS dieksekusi *dry-run*; C# tetap dieksekusi nyata via Roslyn terhadap objek `Cloud` (yang menghormati mode aktif).

## Real Operations

- Toggle di header (Admin/Operator saja) dengan **konfirmasi ganda**: checklist risiko + mengetik `REAL`.
- Indikator visual: pill merah berdenyut `🔴 REAL OPERATIONS` di header + banner dashboard.
- Eksekusi nyata (semua layanan kini terimplementasi di `RealInfraProvider`):
  - **VM** → OpenStack Keystone + **Nova** (create/start/stop/reboot/**resize**/delete).
  - **Database** → OpenStack **Trove** (create/backup/resize/restart/delete).
  - **Kubernetes cluster** → OpenStack **Magnum** (create/delete); **node pool scale** → Magnum resize.
  - **Pod restart** → **Kubernetes API server** (delete pod → controller membuat ulang).
  - **Container app** → **Docker Engine API** (pull + create + start/stop/delete).
  - **Storage bucket** → sesuai provider bucket: **S3/MinIO** (AWS SDK), **Azure Blob**, atau **FileSystem** (buat/hapus direktori).
  - **SSH console** → koneksi nyata via SSH.NET.
  - **Script Python/JS** → proses `python`/`node` sungguhan.
  - **SaaS AI & payment** → API nyata bila key dikonfigurasi.
- Endpoint & kredensial diatur di **Settings → 🔭 Real Ops** (OpenStack Keystone/Nova/Trove/Magnum, Kubernetes API, Docker Host) dan tab 🪣 Storage.
- Endpoint on-prem sering memakai sertifikat self-signed → aktifkan `RealOps:InsecureTls` bila perlu (default: validasi TLS).
- Layanan yang endpoint-nya belum dikonfigurasi **gagal dengan pesan jelas** yang menyebut kunci konfigurasi yang kurang, tidak berpura-pura sukses.
- Kembali ke Simulator cukup satu konfirmasi.

Mode tersimpan di `Platform:Mode` dan dicatat di audit log setiap kali berganti.
