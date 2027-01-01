# Only run in a disposable GitHub-hosted Windows profile. Never touch a developer's install.
$ErrorActionPreference = 'Stop'
$install = Join-Path $env:LOCALAPPDATA 'Programs/WattLedger'
$data = Join-Path $env:LOCALAPPDATA 'WattLedger'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or !$IsWindows -or
    (Test-Path $install) -or (Test-Path $data)) {
    throw 'Expected a clean hosted Windows runner'
}

function Install-Desktop([string]$setup) {
    $process = Start-Process $setup -ArgumentList '/S' -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw "Installation failed: $($process.ExitCode)" }
}

$binary = Join-Path $install 'WattLedger.exe'
$preferences = Join-Path $data 'preferences.json'
$ledger = Join-Path $data 'wattledger.db'
$arp = 'HKCU:/Software/Microsoft/Windows/CurrentVersion/Uninstall/WattLedger'
function Test-InstalledVersion([string]$version) {
    if ((Get-ItemProperty $arp).DisplayVersion -ne $version -or
        (Get-Item $binary).VersionInfo.FileVersion -ne "$version.0" -or
        @(Get-ChildItem $install -Recurse -Filter 'WattLedger.exe').Count -ne 1) {
        throw "Expected a single installation at $version"
    }
    $link = Join-Path ([Environment]::GetFolderPath('Programs')) 'WattLedger.lnk'
    if ((New-Object -ComObject WScript.Shell).CreateShortcut($link).TargetPath -ne $binary) {
        throw 'Start menu shortcut points to another installation'
    }
}

function Test-Desktop {
    $app = Start-Process $binary -PassThru
    for ($i = 0; $i -lt 120; $i++) {
        Start-Sleep -Milliseconds 250
        $app.Refresh()
        if ($app.HasExited) { throw 'Desktop exited during startup' }
        if ($app.MainWindowHandle -ne 0 -and (Test-Path $ledger)) { break }
    }
    if (!$app.MainWindowHandle) { throw 'Desktop never showed its window' }
    $second = Start-Process $binary -PassThru
    if (!$second.WaitForExit(10000) -or $second.ExitCode -ne 0 -or $app.HasExited) {
        throw 'Expected a single running desktop'
    }
    Start-Sleep -Seconds 3
    if (!$app.CloseMainWindow() -or !$app.WaitForExit(20000) -or $app.ExitCode -ne 0) {
        throw 'Desktop failed to close normally'
    }
}

$old = Join-Path $env:RUNNER_TEMP 'old-setup.exe'
Invoke-WebRequest 'https://github.com/Nara-F/WattLedger/releases/download/v0.5.0/wattledger-setup-win-x64.exe' -OutFile $old
if ((Get-FileHash $old).Hash -ne 'a26364cc1b46211101c158f1a867625e875c6bc9f0d703f10cc9e42e9f3cea50') {
    throw 'Unexpected 0.5.0 installer digest'
}
Install-Desktop $old
Test-InstalledVersion '0.5.0'
New-Item $data -ItemType Directory -Force | Out-Null
# 0.5.0 predates app tags. Include a forward-compatible preference in the fixture.
'{"theme":"Dark","closeAction":"Quit","appTags":{"example":"Work"},"standbyAlerts":true}' |
    Set-Content $preferences -Encoding utf8NoBOM
$expected = (Get-FileHash $preferences).Hash
Test-Desktop
$backup = Join-Path $env:RUNNER_TEMP 'previous.db'
python -c 'import sqlite3,sys; sqlite3.connect(sys.argv[1]).backup(sqlite3.connect(sys.argv[2]))' $ledger $backup
if ($LASTEXITCODE) { throw 'Could not snapshot the existing ledger' }
Install-Desktop (Resolve-Path 'bundle/wattledger-setup-win-x64.exe').Path
Test-InstalledVersion ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
Test-Desktop
if ((Get-FileHash $preferences).Hash -ne $expected) { throw 'Preferences or tags changed' }
@'
import sqlite3, sys
db = sqlite3.connect(sys.argv[1])
db.execute("ATTACH DATABASE ? AS old", (sys.argv[2],))
assert db.execute("PRAGMA integrity_check").fetchone() == ("ok",)
before = db.execute("SELECT COUNT(*) FROM old.samples").fetchone()[0]
assert before > 0 and db.execute("SELECT COUNT(*) FROM samples").fetchone()[0] > before
for table in ("samples", "sessions", "app_cpu_samples", "app_energy_estimates", "battery_health"):
    assert not db.execute(f"SELECT * FROM old.{table} EXCEPT SELECT * FROM main.{table}").fetchone(), table
print("Upgrade preserved earlier records, preferences and tags. Recording resumed.")
'@ | python - $ledger $backup
if ($LASTEXITCODE) { throw 'Ledger comparison failed' }
