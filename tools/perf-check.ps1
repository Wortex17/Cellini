<#
.SYNOPSIS
Runs the perf checks of the Avalonia client and compares them with the baseline in perf/. See docs/PerfChecks.md.

.DESCRIPTION
Builds Cellini.Client.AvlGui.PerfCheck in Release, runs the scenarios of Cellini.Testkit headless, in real windows or both,
prints every step next to its baseline and warns about slower steps. Every run is added to perf/results.csv.
Exit code 0 when all checks held (slower steps only warn), 1 for invalid options, 2 for failed checks, timeouts or crashes.

.EXAMPLE
./tools/perf-check.ps1
./tools/perf-check.ps1 -Scenario sort -Repeat 1
./tools/perf-check.ps1 -Mode all -UpdateBaseline
#>
param(
    # headless lays out without drawing; window shows real windows on the desktop and measures frames
    [ValidateSet('headless', 'window', 'all')]
    [string]$Mode = 'headless',
    # Runs only scenarios whose name contains one of these
    [string[]]$Scenario = @(),
    # Runs each scenario this often and reports the median
    [int]$Repeat = 3,
    # Scales the mass data, eg. 0.1 for a quick run; timings are kept apart per scale
    [double]$Scale = 1,
    # Seconds a step may take before it fails
    [int]$Timeout = 120,
    # Stores this run as the new baseline of its machine, client, scale and scenarios
    [switch]$UpdateBaseline,
    # Neither compares with nor adds to perf/, eg. while trying out a scenario
    [switch]$NoRecords
)

$ErrorActionPreference = 'Stop'
$sourceFolder = Split-Path -Parent $PSScriptRoot
$project = Join-Path $sourceFolder 'Cellini.Client.AvlGui.PerfCheck'
$recordsFolder = Join-Path $sourceFolder 'perf'

dotnet build $project -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$commit = (git -C $sourceFolder rev-parse --short HEAD).Trim()
if (git -C $sourceFolder status --porcelain) { $commit = "$commit+dirty" }

$checkArgs = @('--repeat', $Repeat, '--scale', $Scale.ToString([cultureinfo]::InvariantCulture), '--timeout', $Timeout, '--commit', $commit)
foreach ($filter in $Scenario) { $checkArgs += @('--scenario', $filter) }
if (-not $NoRecords) { $checkArgs += @('--records', $recordsFolder) }
if ($UpdateBaseline) { $checkArgs += '--update-baseline' }

$modes = if ($Mode -eq 'all') { @('headless', 'window') } else { @($Mode) }
$exitCode = 0
foreach ($checkMode in $modes) {
    dotnet run --project $project -c Release --no-build -- --mode $checkMode @checkArgs
    $exitCode = [Math]::Max($exitCode, $LASTEXITCODE)
}
exit $exitCode
