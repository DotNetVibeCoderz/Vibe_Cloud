nama:
BlazorCloud

deskripsi:
Portal cloud berbasis Blazor Server (.NET 10) dengan dukungan OpenStack services, Kubernetes, GPU, SaaS/AI APIs, AI Assistant dengan Semantic Kernel, serta mode Simulator/Real Operations.  Fitur:

---

 🗄️ Infrastruktur & Resource Management
- Database as a Service: Provision SQL/NoSQL dengan backup, scaling, monitoring.  
- VM Provisioning: VM dengan App Gallery (ERP, CRM, BI tools, dsb).  
- GPU VM Support: VM dengan GPU NVIDIA/AMD untuk AI/ML.  
- Storage Integration: FileSystem, Blob, S3, MinIO dengan quota.  

---

 ☸️ Container & Orchestration
- Kubernetes Cluster Provisioning: Node pools, autoscaling, multi‑cloud.  
- Kubernetes Dashboard: UI untuk pods, deployments, logs, metrics.  
- Hybrid Deployment: OpenStack, bare metal, multi‑cloud orchestration.  
- Container Apps Gallery: provisioning container apps dari image public (misal: docker hub), berikan banyak sample image docker yang popular

---

 🎨 UI/UX & Visualization
- Rich Dashboards: ChartJs.Blazor.Fork, 3D visual, responsive design, D3JS.  
- App Gallery: Katalog aplikasi siap pakai, bisa di manage (CRUD).
- Responsive Design: Dengan desain neo brutalism soft yang modern dengan dukungan dark theme/light, UI/UX yang mudah digunakan dan micro-interactions, support Desktop, mobile, tablet.   

---

 🤖 SaaS & AI Services
- LLM API Chat: GPT‑style conversational endpoints.  
- Completion & Embedding: Text generation & semantic search.  
- OCR & Computer Vision: Document scanning, image recognition.  
- Speech Services: Voice‑to‑text, text‑to‑voice, multilingual synthesis.  
- Creative AI: Music generation, image generation, multimodal AI.  

---

 🤖 AI Assistant dengan Semantic Kernel
- Informasi & Knowledge Base: Jawaban cepat tentang layanan & dokumentasi.  
- Problem Checking: Analisis log & status layanan.  
- Ticketing System: Membuat & melacak tiket support.  
- Provisioning Service: Perintah natural language untuk provisioning.  
- Manage Service: Lifecycle management (start, stop, scale, backup).  
- Workflow Orchestration: Alur kerja kompleks dengan satu instruksi.  
- Contextual Memory: Menyimpan preferensi pengguna.  
- Nama AI Assistant: 'Clippy Cloud'
- Chat Page dengan tampilan yang keren, multi session (create/delete), reset session, bisa attach gambar (diupload lalu url-nya di jadikan image content) dan dokumen (di upload dan disertakan linknya ke text message).
- System Prompt (persona), temperature, model dan setting lainnya di simpan di appsetting
- Menggunakan Semantic Kernel Library dengan dukungan model: Open AI, Anthropic, Gemini, Ollama (bisa pilih)
- Tambahkan beberapa common functions (kernel functions) yang diperlukan termasuk query ke tavily (search internet), scrap page url, baca file dari url, cek tanggal, Waktu, math calculation, dan beberapa function yang diperlukan lainnya 
- Tambahkan functions untuk query data ke database, services yang dimiliki untuk mengetahui berbagai informasi dan mensupport semua fitur AI Assistant diatas
- Bisa render chat thread dengan mark down dengan baik ke html (baik table, media (image, video, audio), code, dan lainnya dengan baik)

---

 🔀 Simulator vs Real Operations
- Simulator Mode (default): Semua fitur dijalankan sebagai simulasi dengan feedback realistis.  
- Real Operations Mode: Eksekusi penuh ke OpenStack, K8s, GPU, SaaS API.  
- Mock Resource States: VM, DB, cluster terlihat aktif.  
- Synthetic Metrics: CPU, RAM, GPU usage simulasi.  
- Event Simulation: Error, downtime, scaling, failover.  
- Mode Toggle: Switch jelas di dashboard.  
- Visual Indicators: Warna/ikon menandakan mode aktif.  
- Safe Guard: Konfirmasi ganda sebelum Real Operations.  

---

 🔐 Security & Governance
- Identity & Role Management: RBAC, Keystone integration.  
- Audit Logs: Semua interaksi dicatat.  
- Quota & Billing: Usage tracking & cost breakdown.  
- Admin bisa setup Harga service untuk billing (master data Harga service)
- Roles: Admin, User (dev tenant dan admin tenant), Operator
---

 📂 Extensibility & DevOps
- Semantic Kernel Integration: LLM orchestration & AI workflows.  
- Plugin System: Modularisasi fungsi.  
- Minimal APIs: Ekspor layanan untuk integrasi eksternal dengan MinAPI dan Swagger.  
- Docs & Readme: Auto‑generated documentation.  
- Infrastructure Script Support: Script (C#, Python, JS) yang siap pakai untuk memanage infrastruktur, buatkan banyak template script yang banyak dibutuhkan, buatkan juga panel untuk eksekusi dan log hasilnya. 
---

💻 Built‑in Terminal/Console
- Web‑based Console: Terminal langsung di portal.
- Command Prompt Integration: Mendukung syntax Linux/Windows CLI.
- Secure Shell (SSH): Akses VM/cluster via terminal bawaan.
- AI‑Assisted CLI: Asisten AI membantu menulis & menjelaskan command.
- Simulator Mode Console: Command simulasi dengan feedback realistis.
- Real Operations Console: Eksekusi langsung ke resource nyata.

---
Notes:
* Semua konfigurasi disimpan di appsetting dan bisa diubah dari aplikasi
* Tambahkan readme.md (English dan Bahasa Indonesia)
* Database support SQLite, SQLServer, MySQL, Postgre
* Storage Support: FileSystem, AzureBlob, S3, MinIO
* Tambahkan dokumentasi lengkap di folder docs
* Buatkan banyak sample data dan user
* optimasi kode agar aplikasi cepat dan ringan

---
Hasil akhir: portal ini menjadi Cloud Operating System dengan AI Copilot: satu dashboard untuk provisioning, orchestration, SaaS AI, training simulator, dan operasi nyata.  