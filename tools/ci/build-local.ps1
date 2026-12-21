<#
.SYNOPSIS
  The CI's builds on this machine, while GitHub Actions cannot run them: the launcher's tests and editions for
  Windows (here) and Linux (in a WSL Ubuntu 22.04 distro), from the last commit, into one folder.

.DESCRIPTION
  What .github/workflows/ci.yml does on GitHub, for win-x64 and linux-x64 (macOS needs a Mac):
    1. the last commit (git archive HEAD), not the working files: what CI would build;
    2. tests (JS and .NET), unless -SkipTests;
    3. per edition: the NativeAOT library (dotnet publish), the Tauri shell and its bundles
       (Windows: NSIS installer; Linux: AppImage and .deb, and with -Flatpak the Open edition's Flatpak; Steam: the
       unpacked depot content).
  NetVue's packages come from the local NetVue checkout (-NetVue) as in development: its NuGet feed, its npm
  registry (started here if it is not running, stopped after) and, for Linux, its Tauri shell crate.
  The Linux half runs tools/ci/build-linux.sh in the distro; prepare it once with tools/ci/setup-linux.sh.
  -SignThumbprint: the Windows files are signed (Authenticode, SHA-256, timestamped) with that code-signing
  certificate of the user's store (Cert:\CurrentUser\My): Tauri signs the app's executable before NSIS packs it,
  then the installer (bundle.windows.signCommand); the Steam edition's executable and library are signed directly.
  The Linux files are signed afterwards with GPG (tools/ci/sign-release.sh).

.EXAMPLE
  .\tools\ci\build-local.ps1
  .\tools\ci\build-local.ps1 -Platforms linux -Editions Standalone -SkipTests
#>
param(
    [ValidateSet('windows', 'linux')][string[]]$Platforms = @('windows', 'linux'),
    [ValidateSet('Open', 'Standalone', 'Steam')][string[]]$Editions = @('Open', 'Standalone', 'Steam'),
    [switch]$SkipTests,
    [string]$Out,
    [string]$NetVue = 'F:\NetVue',
    [string]$Distro = 'Ubuntu-22.04',
    [string]$SignThumbprint,
    [string]$TimestampUrl = 'http://timestamp.digicert.com',
    # Linux: the Open edition also as a Flatpak bundle (build-linux.sh --flatpak).
    [switch]$Flatpak,
    # Kept between runs (Tauri's Cargo target folder). Not under AppData: npm's workspace junctions are not
    # followed there on every machine (a junction to the design system read as missing).
    [string]$Work
)
$ErrorActionPreference = 'Stop'
$Platforms = @($Platforms | ForEach-Object { $_ -split ',' })
$Editions = @($Editions | ForEach-Object { $_ -split ',' })
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not $Work) { $Work = Join-Path $root 'dist\work' }
$commit = (git -C $root rev-parse --short HEAD).Trim()
if (-not $Out) { $Out = Join-Path $root "dist\local\$commit" }
New-Item -ItemType Directory -Force $Out, $Work | Out-Null
$logs = Join-Path $Out 'logs'
New-Item -ItemType Directory -Force $logs | Out-Null

function Step($text) { Write-Host "== $text ($(Get-Date -Format HH:mm:ss))" -ForegroundColor Cyan }
function Run($log, [scriptblock]$command) {
    $file = Join-Path $logs "$log.log"
    # The exit code decides: Windows PowerShell turns a native tool's stderr (npm's warnings) into errors, which
    # 'Stop' would make fatal.
    $ErrorActionPreference = 'Continue'
    & $command *> $file
    if ($LASTEXITCODE) { Get-Content $file -Tail 40 | Write-Host; throw "$log failed ($LASTEXITCODE): $file" }
}

$dirty = git -C $root status --porcelain
if ($dirty) { Write-Host "Building commit $commit; uncommitted changes are left out:`n$($dirty -join "`n")" -ForegroundColor Yellow }
$tar = Join-Path $Work 'source.tar'
# As committed (LF), as CI checks it out: core.autocrlf would turn the files to CRLF here (a .mjs shebang then breaks).
git -C $root -c core.autocrlf=false -c core.eol=lf archive HEAD -o $tar
if ($LASTEXITCODE) { throw 'git archive failed' }

if ($Platforms -contains 'windows') {
    $src = Join-Path $Work 'src'
    Step "Windows: source ($commit)"
    # rmdir never follows the junctions npm leaves in node_modules (Remove-Item may, in Windows PowerShell).
    if (Test-Path $src) { cmd /c rmdir /s /q "$src" }
    New-Item -ItemType Directory $src | Out-Null
    tar -xf $tar -C $src
    if ($LASTEXITCODE) { throw 'tar failed' }
    Push-Location $src
    $registry = $null
    try {
        # NetVue's packages: its local NuGet feed and npm registry, as in development.
        (Get-Content nuget.config -Raw) -replace 'value="[^"]*artifacts/nuget"', "value=`"$($NetVue -replace '\\', '/')/artifacts/nuget`"" |
            Set-Content -Encoding UTF8 nuget.config
        try { Invoke-WebRequest http://127.0.0.1:4873/-/ping -UseBasicParsing -TimeoutSec 2 | Out-Null }
        catch {
            Step 'Windows: NetVue npm registry'
            $registry = Start-Process npm -ArgumentList 'run', 'registry' -WorkingDirectory $NetVue -WindowStyle Hidden -PassThru
            foreach ($i in 1..30) {
                Start-Sleep 1
                try { Invoke-WebRequest http://127.0.0.1:4873/-/ping -UseBasicParsing -TimeoutSec 1 | Out-Null; break } catch {}
            }
        }

        Step 'Windows: npm install'
        Run 'win-npm-install' { npm ci --no-audit --no-fund }
        if (-not $SkipTests) {
            Step 'Windows: tests'
            Run 'win-js-build' { npm run build --workspaces --if-present }
            Run 'win-js-tests' { npm test }
            Run 'win-dotnet-tests' { dotnet test app/tests/Any360Launcher.Tests -c Release --disable-build-servers }
        }
        Step 'Windows: restore the modules'
        foreach ($p in Get-ChildItem app\plugins\*\*.csproj, app\src\*\*.csproj) {
            Run "win-restore-$($p.BaseName)" { dotnet restore $p.FullName -r win-x64 }
        }

        # NativeAOT links with the MSVC tools (vswhere); Tauri's target folder kept between runs.
        $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
        $env:PATH = "$vswhere;$(Join-Path $HOME '.cargo\bin');$env:PATH"
        $env:CARGO_TARGET_DIR = Join-Path $Work 'cargo-target'
        # Signing: signtool on the PATH, and a Tauri config fragment merged over the bundle config.
        $signConfig = @()
        if ($SignThumbprint) {
            $kit = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" | Sort-Object FullName | Select-Object -Last 1
            if (-not $kit) { throw 'signtool.exe not found (Windows SDK)' }
            if (-not (Test-Path "Cert:\CurrentUser\My\$SignThumbprint")) { throw "no certificate $SignThumbprint in Cert:\CurrentUser\My" }
            $env:PATH = "$($kit.DirectoryName);$env:PATH"
            $signCommand = "signtool sign /fd SHA256 /sha1 $SignThumbprint /tr $TimestampUrl /td SHA256 %1"
            $fragment = Join-Path $Work 'sign.conf.json'
            @{ bundle = @{ windows = @{ signCommand = $signCommand } } } | ConvertTo-Json -Depth 5 | Set-Content -Encoding ASCII $fragment
            $signConfig = @('--config', $fragment)
        }
        foreach ($edition in $Editions) {
            $lower = $edition.ToLowerInvariant()
            $dest = Join-Path $Out "$edition-win-x64"
            if (Test-Path $dest) { Remove-Item -Recurse -Force $dest }
            New-Item -ItemType Directory $dest | Out-Null
            Step "Windows: $edition"
            Run "win-publish-$lower" { dotnet publish "app/editions/$edition" -c Release -r win-x64 -o "app/publish/$edition" --disable-build-servers }
            $bundle = Join-Path $env:CARGO_TARGET_DIR 'release\bundle'
            if (Test-Path $bundle) { Remove-Item -Recurse -Force $bundle }
            Push-Location "app\editions\$edition\shell"
            try {
                if ($edition -eq 'Steam') {
                    Run "win-tauri-$lower" { npx --yes '@tauri-apps/cli@2' build --config tauri.bundle.conf.json @signConfig --no-bundle }
                } else {
                    Run "win-tauri-$lower" { npx --yes '@tauri-apps/cli@2' build --config tauri.bundle.conf.json @signConfig --bundles nsis }
                }
            } finally { Pop-Location }
            if ($edition -eq 'Steam') {
                Copy-Item -Recurse "app\publish\$edition\*" $dest
                Copy-Item (Join-Path $env:CARGO_TARGET_DIR "release\any360launcher-$lower.exe") $dest
                if ($SignThumbprint) {
                    # No installer for Steam: its files are signed where they ship.
                    $files = Get-ChildItem $dest -File | Where-Object Extension -in '.exe', '.dll' | ForEach-Object FullName
                    Run "win-sign-$lower" { signtool sign /fd SHA256 /sha1 $SignThumbprint /tr $TimestampUrl /td SHA256 @files }
                }
            } else {
                Copy-Item (Join-Path $bundle 'nsis\*.exe') $dest
            }
            if ($SignThumbprint) {
                foreach ($f in Get-ChildItem $dest -File | Where-Object Extension -in '.exe', '.dll') {
                    $sig = Get-AuthenticodeSignature $f.FullName
                    if ($sig.SignerCertificate.Thumbprint -ne $SignThumbprint) { throw "$($f.Name) is not signed with $SignThumbprint" }
                }
            }
            Get-ChildItem $dest | Select-Object Name, Length | Format-Table -AutoSize | Out-String | Write-Host
        }
    } finally {
        Pop-Location
        if ($registry) { Stop-Process -Id $registry.Id -Force -ErrorAction SilentlyContinue; Get-CimInstance Win32_Process -Filter "ParentProcessId=$($registry.Id)" | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue } }
    }
}

if ($Platforms -contains 'linux') {
    Step "Linux: $Distro"
    $toLinux = { param($path) (wsl -d $Distro --exec wslpath -a ($path -replace '\\', '/')).Trim() }
    $script = & $toLinux (Join-Path $root 'tools\ci\build-linux.sh')
    $arguments = @('--source', (& $toLinux $tar), '--out', (& $toLinux $Out), '--netvue', (& $toLinux $NetVue),
                   '--editions', ($Editions -join ' '))
    if ($SkipTests) { $arguments += '--skip-tests' }
    if ($Flatpak) { $arguments += '--flatpak' }
    # --exec: no shell between, so nothing is expanded on the way (and no quoting: Windows PowerShell 5.1 drops the
    # double quotes inside a native command's arguments). The script is LF in every checkout (.gitattributes).
    wsl -d $Distro --exec bash $script @arguments
    if ($LASTEXITCODE) { throw "Linux build failed ($LASTEXITCODE): see $logs" }
}

Step "done: $Out"
Get-ChildItem $Out -Directory | Where-Object Name -ne 'logs' | ForEach-Object {
    Get-ChildItem $_.FullName -File | Where-Object Extension -in '.exe', '.AppImage', '.deb', '.flatpak' | ForEach-Object {
        '{0,-60} {1,10:N1} MB' -f (Join-Path $_.Directory.Name $_.Name), ($_.Length / 1MB)
    }
}
