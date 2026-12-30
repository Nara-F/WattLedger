@echo off
setlocal
rem Optional per-user install for the self-contained Windows desktop ZIP.
set "WATTLEDGER_SOURCE=%~dp0WattLedger.exe"
if not exist "%WATTLEDGER_SOURCE%" (
  echo Extract the entire Windows desktop ZIP before running Install.cmd.
  pause
  exit /b 1
)
powershell.exe -NoProfile -NonInteractive -Command ^
  "$ErrorActionPreference = 'Stop';" ^
  "$dir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Programs\WattLedger';" ^
  "$exe = Join-Path $dir 'WattLedger.exe';" ^
  "$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'WattLedger.lnk';" ^
  "[void][IO.Directory]::CreateDirectory($dir);" ^
  "if ($env:WATTLEDGER_SOURCE -ne $exe) { [IO.File]::Copy($env:WATTLEDGER_SOURCE, $exe, $true) };" ^
  "$link = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut);" ^
  "$link.TargetPath = $exe; $link.WorkingDirectory = $dir; $link.Save();" ^
  "Write-Host 'Installed. Open WattLedger from the Start menu.'"
if errorlevel 1 (
  echo Close WattLedger and try again, or start WattLedger.exe directly.
  pause
  exit /b 1
)
pause
