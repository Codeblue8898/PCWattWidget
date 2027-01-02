# ⚡ PC Watt Widget (Windows 11)

A lightweight, native Windows 11 (.NET 8 WPF) power, SSD, hardware monitor, and **RTSS In-Game OSD replacement for MSI Afterburner**, powered by an embedded **LibreHardwareMonitor** engine — 100% safe for **G-Sync, FreeSync, V-Sync, and Exclusive Fullscreen** gaming.

> **Ready-to-use binaries (`.exe` & installer):**  
> 👉 [**Download Latest Release on GitHub**](https://github.com/Codeblue8898/PCWattWidget/releases/latest)

---

## ✨ Features

### 1. Windows 11 Taskbar Mini Bar
- Seamlessly docks directly into the Windows 11 taskbar next to the system tray with native transparent hover styling.
- **Fast Fullscreen Auto-Hide (250 ms)**: automatically hides when entering Fullscreen or Borderless games so it never pokes through gameplay.
- 3 display modes: **Compact (Short Labels)**, **Total Power Only**, and **Full**.
- Configurable taskbar font size (`9.5 – 14 pt`) and themes: **Auto (Follow Windows 11)**, **Dark**, **Light**, and **Glass**.
- Dynamic System Tray icon displaying real-time total wattage with load-based color coding.

### 2. Floating Card — Version 1 (Desktop & Click-Through Game HUD)
- Sleek Windows 11 translucent card displaying **Total Power**, a **60-second live Sparkline graph**, **CPU/GPU power**, **SSD temp & Read/Write**, **daily electricity cost**, **custom selected sensors**, and an automatic **FPS / Frametime / 1% Low** banner while a 3D game is running.
- **Click-Through Game HUD Lock (`🔒 HUD`)**: lets mouse clicks pass directly through to your game without stealing focus, with zero heavy blur shaders to stay MPO/VRR-friendly.
- Adjustable opacity slider (`40% – 100%`) with automatic position persistence.

### 3. RTSS In-Game OSD (MSI Afterburner Tabular Layout)
- Writes directly to **RivaTuner Statistics Server (`RTSSSharedMemoryV2`)** — zero impact on G-Sync, V-Sync, frame pacing, or anti-cheat, supporting DirectX 9/11/12, Vulkan, and OpenGL.
- Classic MSI Afterburner tabular alignment (`<A0>/<A1>/<A2>`), signature colors, superscript units, and automatic graphics API label (`D3D12` / `VULKAN`):
  ```text
  GPU    74 °C    99 %   136.6 W    51 %   1748 RPM
  MEM  5756 MB
  CPU    53 °C    36 %    4450 MHz  46.8 W
  RAM 20550 MB
  SSD    53 °C     5 %   R 18 MB/s  W 120 KB/s
  D3D12  60 FPS  18.0 ms
  ```
- Includes a live **Frametime Graph** (`0–40 ms`), **Multi-Line** or **Compact Single-Line** modes, and automatic **Auto-Launch RTSS** in the background on startup.

### 4. Unified Sensor Picker (`⚙`)
- Built-in **LibreHardwareMonitorLib** engine — no need to keep LibreHardwareMonitor or MSI Afterburner open.
- Browse all hardware sensors (Motherboard, CPU, GPU, VRAM, RAM, Storage/SSD, Network, Fans, Clocks, Voltages) plus built-in game telemetry (**FPS, Frametime, 1% Low FPS, Frametime Graph, Total PC Power**) in an expandable tree view.
- 4 independent checkboxes per sensor: **`Taskbar`**, **`Detail`**, **`RTSS`**, and **`LOG`**.
- Includes **`⇅ Reorder (▲/▼)`** for Taskbar & Detail sensors, plus 1-click **`Preset Afterburner (RTSS)`** and **`Preset Analysis (LOG)`**.

### 5. CSV Session Logging for Bottleneck Analysis (`Ctrl + Shift + R`)
- Configurable sensor update interval down to **`0.2s (200 ms)`** (CPU, GPU, and SSD poll at full speed while slower motherboard/network sensors are throttled to ~1s to stay ultra-light).
- Logs **20 core columns** (FPS, Frametime, 1% Low, Total/Wall Watts, CPU, GPU, VRAM, RAM, SSD Load/Temp/Read/Write) **plus** every extra sensor checked in **`LOG`** and **`RTSS`** without cluttering your on-screen OSD.
- Saves clean, Excel/Sheets-ready `.csv` files to `Documents\PCWattWidget_Logs\`.

### 6. Electricity Calculator (KWh & Cost), Alerts, & Profile Backup
- Tracks **Session**, **Today**, and **Estimated 30-Day Monthly** energy usage (`KWh`) and electricity cost.
- Supports **PC System Overhead (+W)**, **PSU Efficiency (%)**, and **Monitor & Speaker (+W)** (added directly to wall power outside PSU efficiency).
- **Thermal & Power Alerts** (Windows notifications + red highlight when SSD temp, CPU/GPU temp, or total wattage exceeds your thresholds).
- **Admin Auto-Start (No UAC Prompt)** via Windows Task Scheduler (`Highest Privileges`) + `requireAdministrator` manifest.
- **Export / Import Profile (`.json`)** to back up and restore all sensor selections, hotkeys, tariff, and theme settings.

---

## ⌨️ Default Global Hotkeys (Customizable)

Right-click the widget → **`Atur Hotkey Global...`** to customize any shortcut:

| Action | Default Hotkey |
| :--- | :---: |
| Toggle RTSS In-Game OSD | `Ctrl + Shift + O` |
| Toggle Floating Card (Version 1) | `Ctrl + Shift + W` |
| Lock / Unlock Click-Through (Game HUD) | `Ctrl + Shift + L` |
| Start / Stop CSV Session Log | `Ctrl + Shift + R` |

---

## 🚀 Installation (Fresh Windows Setup)

### Requirements
- **Windows 11 / Windows 10 (64-bit)**
- [.NET 8.0 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)
- *(Optional, for in-game OSD)* [RivaTuner Statistics Server (RTSS)](https://www.guru3d.com/download/rtss-rivatuner-statistics-server-download/)

### Quick Install
1. Download **`PCWattWidget-v1.0.2-win-x64.zip`** from [**Releases**](https://github.com/Codeblue8898/PCWattWidget/releases/latest) (or download the standalone single-file **`PCWattWidget.exe`**).
2. Extract the `.zip` and double-click **`Install.bat`** — this installs the app to `%LocalAppData%\Programs\PCWattWidget`, creates a **PC Watt Widget** Start Menu shortcut with custom icon, and launches it.
3. Click **Yes** on the UAC prompt → right-click the widget → enable **`Auto-Start Mode Admin (Tanpa UAC)`** so it starts automatically on every boot without a UAC prompt.
4. *(Optional)* Restore your saved settings via **`☰ Settings → Import Profile`**.

---

## 🛠️ Build from Source

```powershell
git clone https://github.com/Codeblue8898/PCWattWidget.git
cd PCWattWidget
dotnet publish PCWattWidget.csproj -c Release -r win-x64 --self-contained false -o dist
```
