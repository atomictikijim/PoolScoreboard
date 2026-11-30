# Compares one stress attempt's handle and GDI counts with the attempts before it, so a count that climbs across the
# loop fails the job rather than reading as noise in eight separate logs.
#
# Each attempt is a fresh test host, which is why the comparison has to be written down rather than assumed: what can
# climb from one attempt to the next is what outlives a run - a leftover host holding its port and its windows, a temp
# folder filling up, a machine-level handle table - and that shape is the same as a leak's when it is read from the
# outside. A leak inside one host cannot survive that host's exit, which is what the per-caller columns and the repaint
# fact ask about instead.
#
# The tolerances are measured on the runner, not chosen. Eight identical attempts there ended on 750, 762, 758, 824, 746,
# 753, 764 and 753 handles: six of the eight inside an eighteen-handle band, and one attempt sixty-six above the one before
# it - a mode of its own, not a trend, and the same shape as the earlier 828 among 752, 761. The largest step seen is 67 and
# the whole range 78, so 96 clears either with headroom, and eight attempts still catch an accumulation of twelve handles a
# run. GDI objects stayed between 12 and 18, so 10 covers the six seen.
#
# What it gives up is worth stating: a leak smaller than about twelve handles a run is under this floor, which is why the
# numbers that localise one are the per-caller columns and the repaint fact rather than this comparison.
param(
    [Parameter(Mandatory)][int]$Attempt,
    [Parameter(Mandatory)][int]$Attempts,
    [Parameter(Mandatory)][string]$SummaryFile,
    [Parameter(Mandatory)][string]$StateFile,
    # Where the one-line verdict goes, so the run page can show the trend beside the numbers it is about rather than
    # leaving it at the end of that attempt's log.
    [string]$VerdictFile
)

$HandleClimb = 96
$GdiClimb = 10

function Save-Verdict([string]$text) {
    if (-not $VerdictFile) { return }

    $folder = Split-Path -Parent $VerdictFile
    if ($folder -and -not (Test-Path $folder)) { New-Item -ItemType Directory -Path $folder -Force | Out-Null }

    Set-Content -Path $VerdictFile -Value $text
}

if (-not (Test-Path $SummaryFile)) {
    Save-Verdict "not compared: attempt $Attempt left no queue summary"
    Write-Host "attempt ${Attempt} of ${Attempts}: no queue summary to compare, so this attempt's counts are unknown."
    exit 2
}

$line = Get-Content $SummaryFile | Where-Object { $_ -match '^  handles ' } | Select-Object -First 1

if (-not $line) {
    Save-Verdict "not compared: attempt $Attempt's summary has no handles row"
    Write-Host "attempt ${Attempt} of ${Attempts}: the queue summary has no handles row to compare."
    exit 2
}

# The whole row, growth in brackets and all: `handles 583 -> 740 (+157), GDI objects 0 -> 12`. A pattern that skipped the
# brackets matched nothing on a real run and read every count as 0, which passed -- so the shape is refused rather than
# half-read, and a row that changes shape is as loud as a row that is missing.
if (-not ($line -match '^  handles (?<start>\d+) -> (?<end>\d+) \([^)]*\), GDI objects (?<gdiStart>\S+) -> (?<gdiEnd>\S+)')) {
    Save-Verdict "not compared: attempt $Attempt's handles row is not a shape this reads"
    Write-Host "attempt ${Attempt} of ${Attempts}: the handles row is not in the shape this comparison reads: $line"
    exit 2
}

# Read out of $Matches before anything else matches against it: a second -match replaces it, and the GDI count would then be
# read from a match that has no such group -- which reads as 0 and passes every comparison it should fail.
$ended = [int]$Matches['end']
$gdiText = $Matches['gdiEnd']
$gdi = if ($gdiText -match '^\d+$') { [int]$gdiText } else { $null }

$state = if (Test-Path $StateFile) { Get-Content $StateFile -Raw | ConvertFrom-Json } else { $null }

$first = $null
$firstGdi = $null
$previous = $null
$previousGdi = $null

if ($null -ne $state) {
    if ($null -ne $state.First) { $first = [int]$state.First }
    if ($null -ne $state.FirstGdi) { $firstGdi = [int]$state.FirstGdi }
    if ($null -ne $state.Previous) { $previous = [int]$state.Previous }
    if ($null -ne $state.PreviousGdi) { $previousGdi = [int]$state.PreviousGdi }
}

$problems = @()

# The step first, then the drift from the first attempt: one message per count, because a single jump clears both rules and
# saying it twice reads as two faults.
if ($null -ne $previous -and $ended -gt $previous + $HandleClimb) {
    $problems += "handles ended on $ended, $($ended - $previous) above attempt $($Attempt - 1)'s $previous"
}
elseif ($null -ne $first -and $ended -gt $first + $HandleClimb) {
    $problems += "handles ended on $ended, $($ended - $first) above attempt 1's $first"
}

if ($null -ne $gdi) {
    if ($null -ne $previousGdi -and $gdi -gt $previousGdi + $GdiClimb) {
        $problems += "GDI objects ended on $gdi, $($gdi - $previousGdi) above attempt $($Attempt - 1)'s $previousGdi"
    }
    elseif ($null -ne $firstGdi -and $gdi -gt $firstGdi + $GdiClimb) {
        $problems += "GDI objects ended on $gdi, $($gdi - $firstGdi) above attempt 1's $firstGdi"
    }
}

$folder = Split-Path -Parent $StateFile
if ($folder -and -not (Test-Path $folder)) { New-Item -ItemType Directory -Path $folder -Force | Out-Null }

[pscustomobject]@{
    Attempt     = $Attempt
    First       = if ($null -eq $first) { $ended } else { $first }
    FirstGdi    = if ($null -eq $firstGdi) { $gdi } else { $firstGdi }
    Previous    = $ended
    PreviousGdi = $gdi
} | ConvertTo-Json | Set-Content -Path $StateFile

if ($problems.Count -gt 0) {
    Save-Verdict "climbs: $($problems -join '; ')"
    Write-Host "::error::attempt ${Attempt} of ${Attempts}: $($problems -join '; ') - the counts climb across attempts, so something is outliving the run that leaks it"
    exit 1
}

$shown = if ($null -eq $gdi) { 'GDI objects unreadable' } else { "$gdi GDI objects" }

# On the first attempt there is nothing behind it to climb from, which is a different verdict from a comparison that
# passed: saying "against the first attempt and the first attempt" would read as if a trend had been checked.
$verdict = if ($null -eq $first) {
    "no climb yet: attempt 1 is the baseline at $ended handles, $shown"
}
else {
    "no climb: $ended handles, $shown against attempt 1's $first and the attempt before it ($previous), within ${HandleClimb} handles and ${GdiClimb} GDI objects"
}

Save-Verdict $verdict
Write-Host "attempt ${Attempt} of ${Attempts}: ended on $ended handles and $shown, no climb beyond the measured spread (${HandleClimb} handles, ${GdiClimb} GDI objects)"

exit 0
