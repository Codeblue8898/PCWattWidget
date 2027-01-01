# ⚡ PC Watt Widget (Windows 11)

Aplikasi monitoring daya (Watt), suhu, SSD, dan **Gaming OSD pengganti MSI Afterburner** untuk Windows 11 (.NET 8 WPF) dengan engine **LibreHardwareMonitor** tertanam langsung — ringan, native, dan 100% aman untuk **G-Sync, V-Sync, dan Exclusive Fullscreen**.

> **Download siap pakai (`.exe` & installer):**  
> 👉 [**Download Versi Terbaru di GitHub Releases**](https://github.com/Codeblue8898/PCWattWidget/releases/latest)

---

## ✨ Fitur Lengkap

### 1. Taskbar Mini Bar (Menyatu di Taskbar Windows 11)
- Menempel rapi dan transparan di sebelah ikon System Tray Windows 11 (dengan highlight hover native).
- **Auto-hide cerdas (250 ms)** saat masuk game Fullscreen / Borderless agar tidak menembus ke atas game.
- 3 mode tampilan: **Ringkas (Label Pendek)**, **Super Ringkas (Total Watt saja)**, dan **Lengkap**.
- Ukuran font taskbar bisa diatur (`9.5 – 14 pt`), mendukung tema **Auto (Ikuti Windows 11)**, **Dark**, **Light**, dan **Glass**.
- Ikon System Tray dinamis menampilkan angka Watt real-time dengan warna indikator beban.

### 2. Floating Card — Versi 1 (Desktop & Game HUD Tembus Klik)
- Kartu desktop modern menampilkan **Total Watt**, **Sparkline 60 detik**, **CPU/GPU Watt**, **SSD Temp & Read/Write**, **biaya listrik hari ini**, **sensor pilihan**, dan banner **FPS / Frametime / 1% Low** otomatis saat game 3D berjalan.
- **Mode Kunci Tembus Klik (`🔒 HUD`)**: klik mouse tembus langsung ke game dan tidak mencuri fokus, tanpa efek blur berat agar ramah MPO/VRR.
- Slider transparansi (`40% – 100%`) dan penyimpanan posisi otomatis.

### 3. RTSS In-Game OSD (Tata Letak Tabel MSI Afterburner)
- Mengirim data langsung ke **RivaTuner Statistics Server (`RTSSSharedMemoryV2`)** — 0% gangguan ke G-Sync, FreeSync, V-Sync, maupun anti-cheat, dan tampil di DirectX 9/11/12, Vulkan, serta OpenGL.
- Tata letak tabel rapi dengan perataan kolom native (`<A0>/<A1>/<A2>`), warna khas MSI Afterburner, satuan *superscript*, dan nama API otomatis (`D3D12` / `VULKAN`):
  ```text
  GPU    74 °C    99 %   136.6 W    51 %   1748 RPM
  MEM  5756 MB
  CPU    53 °C    36 %    4450 MHz  46.8 W
  RAM 20550 MB
  SSD    53 °C     5 %   R 18 MB/s  W 120 KB/s
  D3D12  60 FPS  18.0 ms
  ```
- Mendukung **Grafik Frametime real-time** (`0–40 ms`), mode **Multi-Baris** atau **1 Baris Tipis**, serta **Auto-Launch RTSS** otomatis di background saat widget dibuka.

### 4. Pemilih Semua Sensor Terpadu (`⚙ Pilih Sensor`)
- Engine **LibreHardwareMonitorLib** sudah tertanam langsung (tidak perlu membuka LibreHardwareMonitor maupun MSI Afterburner).
- Menampilkan seluruh sensor hardware (Motherboard, CPU, GPU, VRAM, RAM, SSD/NVMe, Network, Fan, Clock, Voltage) + sensor built-in (**FPS, Frametime, 1% Low, Frametime Graph, Total PC Power**) dalam tampilan tree yang rapi.
- 4 kolom centang independen per sensor: **`Taskbar`**, **`Detail`**, **`RTSS`**, dan **`LOG`**.
- Dilengkapi tombol **`⇅ Atur Urutan`** (`▲ / ▼`), **`Preset Afterburner (RTSS)`**, dan **`Preset Analisa (LOG)`**.

### 5. Rekam Log CSV untuk Analisa Bottleneck (`Ctrl + Shift + R`)
- Interval update sensor dapat diatur mulai dari **`0.2 detik (200 ms)`** hingga `5 detik` (CPU/GPU/SSD di-update cepat tiap 200 ms, sensor lambat di-throttle 1 detik).
- Merekam **20 kolom inti** (FPS, Frametime, 1% Low, Watt, CPU, GPU, VRAM, RAM, SSD Load/Temp/Read/Write) + semua sensor tambahan yang dicentang di kolom **`LOG`** dan **`RTSS`** tanpa memenuhi layar game.
- Tersimpan otomatis ke `Documents\PCWattWidget_Logs\` siap dianalisa di Excel / Google Sheets.

### 6. Kalkulator Listrik (KWh & Rupiah), Alert, & Pengaturan Lengkap
- Menghitung konsumsi **KWh & estimasi biaya (Rp)** untuk **Sesi ini**, **Hari ini**, dan **Estimasi 30 Hari (`/bulan`)**.
- Mendukung **Overhead PC (+W)**, **Efisiensi PSU (%)**, dan **Monitor & Speaker (+W)** (dihitung langsung ke colokan tanpa melewati efisiensi PSU).
- **Peringatan Suhu & Daya** (notifikasi Windows + highlight merah untuk batas suhu SSD, CPU/GPU, dan Watt).
- **Auto-Start Mode Admin (Tanpa UAC)** melalui Windows Task Scheduler (`Highest Privileges`) + manifest `requireAdministrator`.
- **Export / Import Profil (`.json`)** untuk backup semua pilihan sensor, hotkey, tarif listrik, dan tema.

---

## ⌨️ Hotkey Global Bawaan (Bisa Diubah)

Buka **Klik Kanan → `Atur Hotkey Global...`** untuk mengubah semua shortcut:

| Fungsi | Hotkey Bawaan |
| :--- | :---: |
| Toggle RTSS In-Game OSD | `Ctrl + Shift + O` |
| Toggle Floating Card (Versi 1) | `Ctrl + Shift + W` |
| Kunci / Buka Tembus Klik (Game HUD) | `Ctrl + Shift + L` |
| Mulai / Stop Rekam Log CSV | `Ctrl + Shift + R` |

---

## 🚀 Cara Install (Setelah Install Ulang Windows)

### Kebutuhan Sistem
- **Windows 11 / Windows 10 (64-bit)**
- [.NET 8.0 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)
- *(Opsional, untuk OSD di dalam game)* [RivaTuner Statistics Server (RTSS)](https://www.guru3d.com/download/rtss-rivatuner-statistics-server-download/)

### Langkah Install
1. Download **`PCWattWidget-v1.0.0-win-x64.zip`** dari halaman [**Releases**](https://github.com/Codeblue8898/PCWattWidget/releases/latest) (atau langsung download **`PCWattWidget.exe`** versi single-file).
2. Ekstrak file `.zip`, lalu jalankan **`Install.bat`** — otomatis menyalin aplikasi ke `%LocalAppData%\Programs\PCWattWidget`, membuat shortcut **PC Watt Widget** di Start Menu Windows, dan menjalankan aplikasi.
3. Klik **Yes** pada UAC → klik kanan widget → centang **`Auto-Start Mode Admin (Tanpa UAC)`** agar otomatis menyala setiap restart PC.
4. *(Opsional)* Jika punya backup profil `.json`, buka **`☰ Pengaturan Lengkap` → `Import Profil`**.

---

## 🛠️ Build dari Source Code

```powershell
git clone https://github.com/Codeblue8898/PCWattWidget.git
cd PCWattWidget
dotnet publish PCWattWidget.csproj -c Release -r win-x64 --self-contained false -o dist
```
