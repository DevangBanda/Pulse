# build/publish.ps1 — single-file, self-contained win-x64 release (11 §6)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$out = Join-Path $root 'artifacts\publish'
$version = if ($env:VERSION) { $env:VERSION } else { '0.7.0' }

Write-Host '==> Publishing single-file self-contained win-x64 host'
if (Test-Path $out) { Remove-Item -Recurse -Force $out }

# Build React dashboard into wwwroot
Push-Location web
npm ci --prefer-offline
npm run build
Pop-Location
if (Test-Path "web/dist") {
    Copy-Item -Recurse -Force web/dist/* src/SignalBot.App/wwwroot/
}

dotnet publish src/SignalBot.App -c Release -r win-x64 -f net8.0-windows `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  "-p:Version=$version" `
  "-p:AssemblyInformationalVersion=$version" `
  -o $out

Write-Host '==> Staging editable config/ + empty data/ + logs/ next to the exe'
New-Item -ItemType Directory -Force -Path "$out\config","$out\data","$out\data\backups","$out\logs" | Out-Null
Copy-Item config\manual-levels.json     "$out\config\" -ErrorAction SilentlyContinue
Copy-Item config\signal-thresholds.json "$out\config\" -ErrorAction SilentlyContinue
Copy-Item config\instruments.json       "$out\config\" -ErrorAction SilentlyContinue

# Convenience launcher for the Part A (fake-feed) acceptance pass. The shipped
# appsettings.json defaults Source=dtc (real Sierra Chart); this script flips it to
# the scripted fake feed without editing config, matching manual_testing_guide §A.
# Full-path exe form (this host disables current-dir exe search; a bare name fails),
# pushd so config/ data/ logs/ resolve, written CRLF/ASCII for reliable cmd parsing.
$runFake = @(
  '@echo off',
  'REM Part A acceptance: scripted fake feed (no live market needed).',
  'set "ASPNETCORE_URLS=http://localhost:5000"',
  'pushd "%~dp0"',
  '"%~dp0SignalBot.App.exe" --SignalBot:MarketData:Source=fake %*',
  'popd'
) -join "`r`n"
[IO.File]::WriteAllText("$out\run-part-a.cmd", $runFake + "`r`n", [Text.Encoding]::ASCII)

Write-Host "==> Release ready at $out"
Get-ChildItem $out
