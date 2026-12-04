param(
    [string]$GameDir = 'D:/Programs/Steam/steamapps/common/Slay the Spire 2',
    [string]$OutputDir = (Join-Path $PSScriptRoot '../../.godot/timing-tests'),
    [switch]$Smoke,
    [switch]$WithSeedline
)
$ErrorActionPreference = 'Stop'
$game = (Resolve-Path -LiteralPath $GameDir).Path
$output = [IO.Path]::GetFullPath($OutputDir)
$hostDir = Join-Path $output 'production-host'
$runDir = Join-Path $output ('run-' + [guid]::NewGuid().ToString())
$managed = Join-Path $hostDir 'data_sts2_windows_x86_64'
New-Item -ItemType Directory -Path $hostDir, $managed, $runDir -Force | Out-Null
# Own copies, never shared writable runtime files or the installed game's profile/mods.
foreach ($file in Get-ChildItem -LiteralPath $game -File | Where-Object { $_.Extension -in '.exe', '.dll', '.pck', '.json' }) {
    $target = Join-Path $hostDir $file.Name
    $existing = Get-Item -LiteralPath $target -ErrorAction SilentlyContinue
    if (!$existing -or $existing.Length -ne $file.Length -or $existing.LastWriteTimeUtc -ne $file.LastWriteTimeUtc) {
        Copy-Item -LiteralPath $file.FullName -Destination $target -Force
    }
}
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $game 'data_sts2_windows_x86_64') -File) {
    Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $managed $file.Name) -Force
}
dotnet build (Join-Path $PSScriptRoot 'TimingProbe.csproj') -c Release "-p:GameManagedDir=$managed" --nologo
if ($LASTEXITCODE -ne 0) { throw 'Probe build failed' }
$mods = Join-Path $hostDir 'mods/TimingProbe'
New-Item -ItemType Directory -Path $mods -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'bin/Release/net9.0/TimingProbe.dll'), (Join-Path $PSScriptRoot 'TimingProbe.json') -Destination $mods -Force
$modList = @(@{ id = 'TimingProbe'; source = 1; is_enabled = $true })
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
dotnet build (Join-Path $repo 'CFCRacingMod.csproj') -c Release "-p:Sts2Path=$game" -p:DeployToGame=false --nologo
if ($LASTEXITCODE -ne 0) { throw 'Production build failed' }
$productionMod = Join-Path $hostDir 'mods/CFCRacingMod'
New-Item -ItemType Directory -Path $productionMod -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $repo '.godot/mono/temp/bin/Release/CFCRacingMod.dll'), (Join-Path $repo 'CFCRacingMod.json') -Destination $productionMod -Force
$ritsuSource = [IO.Path]::GetFullPath((Join-Path $game '../../workshop/content/2868840/3747602295'))
$ritsuTarget = Join-Path $hostDir 'mods/STS2-RitsuLib'
New-Item -ItemType Directory -Path $ritsuTarget -Force | Out-Null
Get-ChildItem -LiteralPath $ritsuSource | Where-Object Name -ne 'mod_manifest.json' | Copy-Item -Destination $ritsuTarget -Recurse -Force
# ModManager scans every top-level manifest, not just the DLL-matching name.
$duplicateManifest = Join-Path $ritsuTarget 'mod_manifest.json'
if (Test-Path -LiteralPath $duplicateManifest) { Remove-Item -LiteralPath $duplicateManifest }
Copy-Item -LiteralPath (Join-Path $ritsuSource 'mod_manifest.json') -Destination (Join-Path $ritsuTarget 'STS2-RitsuLib.json') -Force
$modList += @{ id = 'STS2-RitsuLib'; source = 1; is_enabled = $true }, @{ id = 'CFCRacingMod'; source = 1; is_enabled = $true }
if ($WithSeedline) {
    $seedlineSource = [IO.Path]::GetFullPath((Join-Path $game '../../workshop/content/2868840/3843171761'))
    $seedlineTarget = Join-Path $hostDir 'mods/Seedline'
    New-Item -ItemType Directory -Path $seedlineTarget -Force | Out-Null
    Get-ChildItem -LiteralPath $seedlineSource | Copy-Item -Destination $seedlineTarget -Recurse -Force
}
$modList += @{ id = 'Seedline'; source = 1; is_enabled = [bool]$WithSeedline }
$packRoot = Join-Path $runDir 'pack'
New-Item -ItemType Directory -Path $packRoot -Force | Out-Null
"config_version=5`n[application]`nconfig/name=`"Timing asset pack`"" | Set-Content -LiteralPath (Join-Path $packRoot 'project.godot')
$files = @(Get-ChildItem -LiteralPath (Join-Path $repo 'CFCRacingMod'), (Join-Path $repo 'src') -File -Recurse | Where-Object { $_.Extension -in '.tscn','.json','.png','.cs','.uid' } | ForEach-Object { [IO.Path]::GetRelativePath($repo, $_.FullName).Replace('\','/') })
$packSpec = Join-Path $packRoot 'spec.json'
@{ root=$repo; temp=$packRoot; output=(Join-Path $productionMod 'CFCRacingMod.pck'); files=$files } | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath $packSpec
$packStart = [Diagnostics.ProcessStartInfo]::new()
$packStart.FileName = Join-Path $hostDir 'SlayTheSpire2.exe'
$packStart.UseShellExecute = $false; $packStart.CreateNoWindow = $true; $packStart.WindowStyle = 'Hidden'
$packStart.Environment['APPDATA'] = $runDir; $packStart.Environment['LOCALAPPDATA'] = $runDir
foreach ($arg in @('--headless','--path',$packRoot,'--script',(Join-Path $PSScriptRoot 'pack-assets.gd'),'--audio-driver','Dummy','--force-steam=off','--log-file',(Join-Path $packRoot 'pack.log'),'--',$packSpec)) { $packStart.ArgumentList.Add($arg) }
$packer = [Diagnostics.Process]::Start($packStart)
if (!$packer.WaitForExit(60000)) { $packer.Kill(); throw 'Resource pack timed out' }
if ($packer.ExitCode -ne 0 -or !(Test-Path -LiteralPath (Join-Path $productionMod 'CFCRacingMod.pck'))) { throw 'Resource pack failed' }
@{
    startedUtc = [DateTime]::UtcNow.ToString('o')
    rendered = $true
    gameAssemblySha256 = (Get-FileHash -LiteralPath (Join-Path $managed 'sts2.dll') -Algorithm SHA256).Hash
    probeAssemblySha256 = (Get-FileHash -LiteralPath (Join-Path $mods 'TimingProbe.dll') -Algorithm SHA256).Hash
    productionAssemblySha256 = (Get-FileHash -LiteralPath (Join-Path $productionMod 'CFCRacingMod.dll') -Algorithm SHA256).Hash
    seedline = [bool]$WithSeedline
    gitRevision = (git -C $PSScriptRoot rev-parse HEAD)
    gitStatus = @(git -C $PSScriptRoot status --short)
    sourceHashes = @(Get-ChildItem -LiteralPath $PSScriptRoot -File | ForEach-Object {
        @{ name = $_.Name; sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
    })
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $runDir 'manifest.json') -Encoding utf8
$settingsDir = Join-Path $runDir 'SlayTheSpire2/default/1'
New-Item -ItemType Directory -Path $settingsDir -Force | Out-Null
@{
    schema_version = 8; volume_master = 0; skip_intro_logo = $true; seen_ea_disclaimer = $true; language = 'eng'
    fullscreen = $false; limit_fps_in_background = $false
    mod_settings = @{ mods_enabled = $true; mod_list = $modList }
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $settingsDir 'settings.save') -Encoding utf8
$start = [Diagnostics.ProcessStartInfo]::new()
$start.FileName = Join-Path $hostDir 'SlayTheSpire2.exe'
$start.WorkingDirectory = $hostDir
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
$start.Environment['APPDATA'] = $runDir
$start.Environment['LOCALAPPDATA'] = $runDir
$start.Environment['RACE_TIMING_ROOT'] = $runDir
$start.Environment['RACE_TIMING_SMOKE'] = [string][int][bool]$Smoke
$start.Environment['RACE_EXPECT_SEEDLINE'] = [string][int][bool]$WithSeedline
$displayArguments = @('--windowed','--resolution','1280x720','--position','-3000,-3000')
foreach ($argument in ($displayArguments + @('--audio-driver', 'Dummy', '--force-steam=off', '--log-file', (Join-Path $runDir 'game.log')))) {
    $start.ArgumentList.Add($argument)
}
$process = [Diagnostics.Process]::Start($start)
Write-Output "PID=$($process.Id) RESULTS=$runDir"
$deadline = [DateTime]::UtcNow.AddMinutes(30)
while (!$process.WaitForExit(1000)) {
    if ([DateTime]::UtcNow -gt $deadline) { $process.Kill(); throw "Probe timed out. See $runDir/game.log" }
}
if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath (Join-Path $runDir 'done.txt'))) {
    throw "Probe failed. See $runDir/error.txt and game.log"
}
Write-Output "PASS $runDir/results.json"
