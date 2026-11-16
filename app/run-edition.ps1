<#
.SYNOPSIS
  Builds and starts one edition of the launcher, as it ships: the NativeAOT
  library (dotnet publish), its Tauri shell (cargo), both in publish/<Edition>.

.EXAMPLE
  .\run-edition.ps1 -Edition Open
  .\run-edition.ps1 -Edition Standalone -Log      # prints every netvue:// request
  .\run-edition.ps1 -Edition Open -NoBuild        # start the last build again

  Also wired as the F5 profile of each editions/<Edition> project.
#>
param(
    [Parameter(Mandatory)][ValidateSet('Open', 'Standalone', 'Steam')][string] $Edition,
    [switch] $NoBuild,
    [switch] $Log
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root "publish\$Edition"
$crate = "any360launcher-$($Edition.ToLowerInvariant())"
$rid = if ($IsLinux) { 'linux-x64' } elseif ($IsMacOS) { 'osx-arm64' } else { 'win-x64' }

if (-not $NoBuild) {
    # NativeAOT links with the MSVC tools, which it finds through vswhere.
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
    if (Test-Path $vswhere) { $env:PATH = "$vswhere;$env:PATH" }
    $cargoBin = Join-Path $HOME '.cargo\bin'
    if (Test-Path $cargoBin) { $env:PATH = "$cargoBin;$env:PATH" }

    Write-Host "== dotnet publish editions/$Edition ($rid)" -ForegroundColor Cyan
    dotnet publish (Join-Path $root "editions\$Edition") -c Release -r $rid -o $out
    if ($LASTEXITCODE) { throw "dotnet publish failed ($LASTEXITCODE)" }

    Write-Host "== cargo build editions/$Edition/shell" -ForegroundColor Cyan
    $cargoArgs = @('build', '--release', '--manifest-path', (Join-Path $root "editions\$Edition\shell\Cargo.toml"))
    if ($env:NETVUE_ROOT) {
        # Build against a local NetVue checkout instead of the git dependency.
        $shellPath = (Join-Path $env:NETVUE_ROOT 'packages/tauri/netvue-shell') -replace '\\', '/'
        $cargoArgs += @('--config', "patch.'https://github.com/GaetanVigner/NetVue'.netvue-shell.path='$shellPath'")
        Write-Host "   netvue-shell from $shellPath" -ForegroundColor DarkGray
    }
    # From editions/: cargo reads editions/.cargo/config.toml (the shared target folder) only from there.
    Push-Location (Join-Path $root 'editions')
    try { cargo @cargoArgs } finally { Pop-Location }
    if ($LASTEXITCODE) { throw "cargo build failed ($LASTEXITCODE)" }

    $exe = if ($IsWindows -or $env:OS -eq 'Windows_NT') { "$crate.exe" } else { $crate }
    Copy-Item (Join-Path $root "editions\target\release\$exe") $out -Force
}

$exePath = Get-ChildItem $out -Filter "$crate*" | Where-Object { $_.Extension -in '', '.exe' } | Select-Object -First 1
if (-not $exePath) { throw "No built shell in $out - run without -NoBuild first." }

if ($Log) { $env:NETVUE_LOG = '1' }
# The store reads the catalog and releases on GitHub. With the GitHub CLI logged in, its token is passed to
# the launcher (this process only): more requests an hour, and repositories a public request cannot see.
if (-not $env:ANY360_GITHUB_TOKEN -and (Get-Command gh -ErrorAction SilentlyContinue)) {
    $token = (& gh auth token 2>$null)
    if ($LASTEXITCODE -eq 0 -and $token) { $env:ANY360_GITHUB_TOKEN = $token.Trim() }
}
Write-Host "== $($exePath.FullName)" -ForegroundColor Cyan
& $exePath.FullName
