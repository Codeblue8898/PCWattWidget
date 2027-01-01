@echo off
title Install PC Watt Widget
set "TARGET=%LOCALAPPDATA%\Programs\PCWattWidget"
echo Menginstall PC Watt Widget ke "%TARGET%"...
if not exist "%TARGET%" mkdir "%TARGET%"
xcopy /E /Y /I "%~dp0app\*" "%TARGET%\" >nul
if errorlevel 1 (
    echo.
    echo [GAGAL] Tidak bisa menyalin file. Tutup PCWattWidget yang sedang berjalan dari System Tray terlebih dahulu, lalu jalankan ulang Install.bat.
    pause
    exit /b 1
)

powershell -NoProfile -Command "$ws = New-Object -ComObject WScript.Shell; $sc = $ws.CreateShortcut([Environment]::GetFolderPath('StartMenu') + '\Programs\PC Watt Widget.lnk'); $sc.TargetPath = '%TARGET%\PCWattWidget.exe'; $sc.WorkingDirectory = '%TARGET%'; $sc.IconLocation = '%TARGET%\PCWattWidget.exe,0'; $sc.Description = 'PC Watt, SSD & Gaming OSD Monitor'; $sc.Save()"

echo.
echo Selesai! Shortcut "PC Watt Widget" sudah ditambahkan ke Start Menu Windows.
echo Menjalankan PC Watt Widget...
start "" "%TARGET%\PCWattWidget.exe"
timeout /t 2 >nul
