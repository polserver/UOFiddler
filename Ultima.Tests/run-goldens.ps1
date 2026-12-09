#Requires -Version 7
<#
.SYNOPSIS
    Captures or checks the Ultima SDK golden hashes against real client installs.

.DESCRIPTION
    Builds Ultima.Tests once (Release), then runs the test executable once per client directory,
    because the golden tests open one client per process, named by UOFIDDLER_CLIENT_DIR. Each client's
    golden file is Ultima.Tests/Golden/Data/<client folder name>.txt.

.PARAMETER Clients
    Client folders. Defaults to every F:\UOClients\UOClassic_* folder. A folder whose data sits one or
    two levels down is followed to the directory that holds art.mul/artidx.mul or artLegacyMUL.uop;
    folders without one are skipped. The top-level folder name is the client name.

.PARAMETER Update
    Write the golden files instead of comparing against them.

.PARAMETER Slow
    Also run the saves that take long (UOFIDDLER_GOLDEN_SLOW=1).

.PARAMETER Filter
    TUnit tree-node filter selecting the golden tests to run. Defaults to every golden test. With
    -Update only the sections of the selected tests are rewritten, so a new section can be captured
    on its own, e.g. -Filter '/*/Ultima.Tests.Golden/ClientGoldenTests/MapSaveGolden'.

.EXAMPLE
    ./run-goldens.ps1 -Update
    ./run-goldens.ps1 -Clients F:\UOClients\UOClassic_7.0.114.4
    ./run-goldens.ps1 -Update -Filter '/*/Ultima.Tests.Golden/ClientGoldenTests/MapSaveGolden'
#>
param(
    [string[]] $Clients,
    [switch] $Update,
    [switch] $Slow,
    [string] $Filter = '/*/Ultima.Tests.Golden/*/*'
)

$ErrorActionPreference = 'Stop'

$configuration = 'Release'
$project = Join-Path $PSScriptRoot 'Ultima.Tests.csproj'
$exe = Join-Path $PSScriptRoot "bin\$configuration\net10.0-windows\Ultima.Tests.exe"
$logRoot = Join-Path ([System.IO.Path]::GetTempPath()) 'UOFiddler.Golden'

function Find-DataDirectory([string] $root) {
    $candidates = @(Get-Item -LiteralPath $root) +
        @(Get-ChildItem -LiteralPath $root -Directory -Recurse -Depth 1 -ErrorAction SilentlyContinue)

    foreach ($dir in $candidates) {
        $hasMul = (Test-Path -LiteralPath (Join-Path $dir.FullName 'art.mul')) -and
            (Test-Path -LiteralPath (Join-Path $dir.FullName 'artidx.mul'))
        $hasUop = Test-Path -LiteralPath (Join-Path $dir.FullName 'artLegacyMUL.uop')
        if ($hasMul -or $hasUop) {
            return $dir.FullName
        }
    }

    return $null
}

# pwsh -File passes "a,b" as one string.
$Clients = @($Clients | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })

if ($Clients.Count -eq 0) {
    $Clients = @(Get-ChildItem -LiteralPath 'F:\UOClients' -Directory -Filter 'UOClassic_*' | Sort-Object Name | ForEach-Object FullName)
}

Write-Host "Building $project ($configuration)..."
dotnet build $project -c $configuration --nologo -v quiet
if ($LASTEXITCODE -ne 0) {
    Write-Error 'Build failed.'
    exit 1
}

New-Item -ItemType Directory -Force -Path $logRoot | Out-Null

$results = [System.Collections.Generic.List[object]]::new()

foreach ($client in $Clients) {
    $name = Split-Path -Leaf ($client.TrimEnd('\', '/'))

    if (-not (Test-Path -LiteralPath $client -PathType Container)) {
        $results.Add([pscustomobject]@{ Client = $name; Result = 'skipped'; Seconds = 0; Note = 'folder not found' })
        continue
    }

    $dataDir = Find-DataDirectory $client
    if (-not $dataDir) {
        $archives = @(Get-ChildItem -LiteralPath $client -File -Recurse -Depth 1 -Include '*.zip', '*.7z', '*.rar', '*.exe' -ErrorAction SilentlyContinue)
        $note = if ($archives.Count -gt 0) { 'no art files (archive or installer only)' } else { 'no art files' }
        $results.Add([pscustomobject]@{ Client = $name; Result = 'skipped'; Seconds = 0; Note = $note })
        continue
    }

    $log = Join-Path $logRoot "run-$name.log"
    Write-Host "== $name ($dataDir)"

    $env:UOFIDDLER_CLIENT_DIR = $dataDir
    $env:UOFIDDLER_CLIENT_NAME = $name
    $env:UOFIDDLER_GOLDEN_UPDATE = if ($Update) { '1' } else { $null }
    $env:UOFIDDLER_GOLDEN_SLOW = if ($Slow) { '1' } else { $null }

    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    try {
        # Only the golden tests: the synthetic ones re-point the SDK's process-wide state.
        & $exe --treenode-filter $Filter --output Detailed --progress off *> $log
        $exitCode = $LASTEXITCODE
    }
    finally {
        $watch.Stop()
        Remove-Item Env:UOFIDDLER_CLIENT_DIR, Env:UOFIDDLER_CLIENT_NAME, Env:UOFIDDLER_GOLDEN_UPDATE, Env:UOFIDDLER_GOLDEN_SLOW -ErrorAction SilentlyContinue
    }

    $summary = Select-String -LiteralPath $log -Pattern '^\s*(total|failed|succeeded|skipped):' | ForEach-Object { $_.Line.Trim() }
    $result = if ($exitCode -eq 0) { 'passed' } else { 'FAILED' }
    $results.Add([pscustomobject]@{
        Client  = $name
        Result  = $result
        Seconds = [math]::Round($watch.Elapsed.TotalSeconds, 1)
        Note    = ($summary -join ', ')
    })

    if ($exitCode -ne 0) {
        Write-Host "   failed, log: $log" -ForegroundColor Red
        Select-String -LiteralPath $log -Pattern '^failed ' | Select-Object -First 25 | ForEach-Object { Write-Host "   $($_.Line)" }
    }
}

Write-Host ''
$results | Format-Table -AutoSize | Out-String -Width 200 | Write-Host
Write-Host "Logs and per-client reports (timings, SDK exceptions): $logRoot"

if ($results | Where-Object Result -eq 'FAILED') {
    exit 1
}

exit 0
