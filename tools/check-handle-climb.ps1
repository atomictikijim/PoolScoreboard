# Compares the stress loop's attempts with each other, so a count that climbs across the loop fails the job rather than
# reading as noise in eight separate logs.
#
# The comparison is between the medians of the two halves, not between single attempts, and the measurement is why. Eight
# identical attempts on the runner ended on 750, 762, 758, 824, 746, 753, 764 and 753 handles: six inside an eighteen-handle
# band and one sixty-six above the attempt before it. The per-caller rows of that 824 attempt sum to 169, lower than the 750
# attempt's 186, and its only large row is the first paint changing pocket - so the sixty-six belongs to no caller, and
# three separate attempts to find it elsewhere (late render work, windows awaiting finalisation, the flag picker's idle
# parsing) each measured zero. A rule comparing single attempts therefore has to clear a spike that means nothing, and at
# 96 it went blind in the other direction: a drift of twelve a run only trips on the tenth attempt, which eight never reach.
#
# Halves do not have that problem. A single spike of 66 moves a median by 0; a drift of twelve a run moves the two halves'
# medians 48 apart, which trips at the eighth attempt. On the two eight-attempt runs measured here the halves came out 7
# apart and 12 apart, so 48 clears both by a wide margin.
#
# Each attempt is a fresh test host, which is worth saying: what can climb from one attempt to the next is what outlives a
# run - a leftover host holding its port and its windows, a temp folder filling, a machine-level handle table - and that
# shape reads the same as a leak's from the outside. A leak inside one host cannot survive its exit, which is what the
# per-caller columns and the repaint fact ask about instead.
param(
    [Parameter(Mandatory)][int]$Attempt,
    [Parameter(Mandatory)][int]$Attempts,
    [Parameter(Mandatory)][string]$SummaryFile,
    [Parameter(Mandatory)][string]$StateFile,
    # Where the one-line verdict goes, so the run page can show it beside the numbers it is about.
    [string]$VerdictFile
)

# A climb is a second half whose median is this far above the first half's.
$HandleClimb = 48
$GdiClimb = 8

# How many attempts each half needs before there is a verdict at all: two medians of two are not a trend, they are the
# single-attempt comparison this replaced.
$Half = 3

function Save-Verdict([string]$text) {
    if (-not $VerdictFile) { return }

    $folder = Split-Path -Parent $VerdictFile
    if ($folder -and -not (Test-Path $folder)) { New-Item -ItemType Directory -Path $folder -Force | Out-Null }

    Set-Content -Path $VerdictFile -Value $text
}

function Get-Median([int[]]$values) {
    $sorted = @($values | Sort-Object)
    $count = $sorted.Count

    if ($count % 2 -eq 1) { return [double]$sorted[[int](($count - 1) / 2)] }

    return ([double]$sorted[$count / 2 - 1] + [double]$sorted[$count / 2]) / 2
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
# brackets matched nothing on a real run and read every count as 0, which passed - so the shape is refused rather than
# half-read, and a row that changes shape is as loud as a row that is missing.
# The GDI end is digits or n/a rather than \S+ for a reason a real row showed: \S+ swallowed the comma before the thread
# count, the optional group then had nothing to match, and a readable 12 came back as "12," and was reported unreadable.
if (-not ($line -match '^  handles (?<start>\d+) -> (?<end>\d+) \([^)]*\), GDI objects (?<gdiStart>\S+) -> (?<gdiEnd>\d+|n/a)(?:, threads (?<threadsStart>\d+) -> (?<threadsEnd>\d+))?')) {
    Save-Verdict "not compared: attempt $Attempt's handles row is not a shape this reads"
    Write-Host "attempt ${Attempt} of ${Attempts}: the handles row is not in the shape this comparison reads: $line"
    exit 2
}

# Read out of $Matches before anything else matches against it: a second -match replaces it, and the GDI count would then be
# read from a match that has no such group - which reads as 0 and passes every comparison it should fail.
$ended = [int]$Matches['end']
$gdiText = $Matches['gdiEnd']
$threadsEnd = if ($Matches.ContainsKey('threadsEnd')) { $Matches['threadsEnd'] } else { $null }
$gdi = if ($gdiText -match '^\d+$') { [int]$gdiText } else { $null }
$shown = if ($null -eq $gdi) { 'GDI objects unreadable' } else { "$gdi GDI objects" }

# The run's thread count rides along in the row but is not compared: it is here so the next dispatch can say whether an
# attempt that ends high is holding threads, which the per-caller columns cannot rule out.
$threads = if ($null -ne $threadsEnd -and $threadsEnd -match '^\d+$') { $threadsEnd } else { $null }
$said = if ($null -eq $threads) { $shown } else { "$shown, $threads threads" }

$state = if (Test-Path $StateFile) { Get-Content $StateFile -Raw | ConvertFrom-Json } else { $null }

$seen = @()
if ($null -ne $state -and $null -ne $state.Attempts) { $seen = @($state.Attempts) }

$seen += [pscustomobject]@{ Attempt = $Attempt; Handles = $ended; Gdi = $gdi }

$folder = Split-Path -Parent $StateFile
if ($folder -and -not (Test-Path $folder)) { New-Item -ItemType Directory -Path $folder -Force | Out-Null }

[pscustomobject]@{ Attempts = $seen } | ConvertTo-Json -Depth 3 | Set-Content -Path $StateFile

$handles = @($seen | ForEach-Object { [int]$_.Handles })
$split = [int][math]::Floor($handles.Count / 2)

if ($split -lt $Half) {
    $verdict = "no verdict yet: attempt $Attempt of $Attempts at $ended handles, $said (the halves need $Half attempts each)"
    Save-Verdict $verdict
    Write-Host "attempt ${Attempt} of ${Attempts}: ended on $ended handles and $said, too early for a verdict"
    exit 0
}

$firstHalf = Get-Median $handles[0..($split - 1)]
$lastHalf = Get-Median $handles[$split..($handles.Count - 1)]
$splitText = "medians of $split and $($handles.Count - $split)"

$problems = @()

if ($lastHalf -ge $firstHalf + $HandleClimb) {
    $problems += "the last half's median is $lastHalf handles against the first half's $firstHalf ($splitText), $($lastHalf - $firstHalf) above the ${HandleClimb} allowed"
}

# GDI objects only when every attempt so far could be read, so the two halves are made of the same attempts as the handles.
$gdiValues = @($seen | ForEach-Object { if ($null -eq $_.Gdi) { $null } else { [int]$_.Gdi } })

if ($gdiValues -notcontains $null) {
    $gdiFirst = Get-Median $gdiValues[0..($split - 1)]
    $gdiLast = Get-Median $gdiValues[$split..($gdiValues.Count - 1)]

    if ($gdiLast -ge $gdiFirst + $GdiClimb) {
        $problems += "the last half's GDI median is $gdiLast against the first half's $gdiFirst ($splitText), $($gdiLast - $gdiFirst) above the ${GdiClimb} allowed"
    }

    $gdiText = ", GDI objects $gdiFirst and $gdiLast"
}
else {
    $gdiText = ', GDI objects not compared'
}

if ($problems.Count -gt 0) {
    Save-Verdict "climbs: $($problems -join '; ')"
    Write-Host "::error::attempt ${Attempt} of ${Attempts}: $($problems -join '; ') - the last half of the loop ended higher than the first, so something is outliving the runs that leaks it"
    exit 1
}

# The thread count goes on the verdict as well as the row above it: it is the one candidate the per-caller columns cannot
# rule out when an attempt ends high, so the line that says "no climb" should say what the run ended up holding.
$threadsText = if ($null -eq $threads) { '' } else { ", $threads threads at the end" }
Save-Verdict "no climb: handles $firstHalf and $lastHalf$gdiText ($splitText)$threadsText, within ${HandleClimb} handles and ${GdiClimb} GDI objects"
Write-Host "attempt ${Attempt} of ${Attempts}: ended on $ended handles and $said; halves $firstHalf and $lastHalf ($splitText), no climb"

exit 0
