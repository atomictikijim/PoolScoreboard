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
# Halves do not have that problem: a single spike of 66 moves a median by 0. On the four eight-attempt dispatches measured
# on the last-turn reading the halves came out 7, 12, 8 and 18 handles apart, and a drift of fourteen a run moves them 56
# apart, which is where the allowance sits - see below for why it is not the 32 the observed gaps alone would suggest.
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

# A climb is a second half whose median is this far above the first half's. The four dispatches on the last-turn reading
# put their complete halves 7, 12, 8 and 18 handles apart, which is what 32 was derived from - and four draws is what the
# 32 understated: shuffle each run's own eight readings and take the halves again, and a no-drift loop moved 32 or more
# apart in 4.7 loops in a hundred over the four runs, one in eight on 46355700477 and one in five on 46427612534. A rule
# that fails a green suite one dispatch in twenty-one is worse than no rule, because the red gets read as noise and the
# next real climb with it.
#
# The noise is not a thread count that pinning could hold still: at a fixed thread count the readings still differ by up
# to 55 (795 and 850 at 38 on 46357139017), and regressing handles on threads over the 32 attempts gives 13.7 a thread
# with R2 0.58 and a residual spread of -57 to 58, which is no tighter. So the band moves instead. The 95th percentile of
# the shuffle is 30, and 56 is the same 1.8x headroom over it that 16 GDI objects is over 9 - one loop in 91 over the
# four runs, one in twelve on the worst of them. What it costs is stated where it is paid: 56 is four times a drift of
# fourteen a run, so a twelve-a-run leak now climbs under the line, where 32 could see twelve and 80 would not false-alarm
# on the worst loop. No threshold does both, and a check that cannot be trusted to be quiet is the one that gets ignored.
#
# GDI gets the same headroom, measured the same way: its complete halves came out 1, 1 and 4 apart, but one run's readings
# swing from 12 objects to 30, and a half of four drawn from those eight moved 9 apart in one loop in twenty with no drift
# in it at all - where an 8 tripped a loop in eleven. Sixteen is the same 1.8x over that 9 that 56 is over 30, it trips in
# one loop in a thousand, and a leak of four objects a run still moves the halves 16 apart on the eighth attempt.
$HandleClimb = 56
$GdiClimb = 16

# How many attempts each half needs before there is a verdict at all. Four, not three: a half of three attempts was what
# turned a dispatch red on numbers that came out level once the run finished - 16 against 24 with three in each half, 19
# against 18 with four - because a median of three is one attempt away from half its value. With the job's eight attempts
# that means the verdict exists on the last one, which costs nothing: the loop runs every attempt regardless of the verdict.
$Half = 4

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

# What this compares is the reading the last turn left, not the one the exit hook prints. Measured over the suite, the exit
# reading is taken while the runtime is still shutting down, and what it catches there is a release still in flight: 14
# handles in a host that showed nothing at all, up to 43 in a full suite, always downwards, and not proportional to the GDI
# objects or threads that leave with it. Comparing it means comparing the suite's state plus however far teardown had got.
# The last turn's reading is taken at a turn boundary - after the last fact's work, before teardown begins - so it is the
# suite's own count, and the exit count stays on the page beside it as the diagnostic it is.
$line = Get-Content $SummaryFile | Where-Object { $_ -match '^  before shutdown' } | Select-Object -First 1

if (-not $line) {
    Save-Verdict "not compared: attempt $Attempt's summary has no last-turn reading"
    Write-Host "attempt ${Attempt} of ${Attempts}: the queue summary has no last-turn reading to compare - only a summary older than this check has that."
    exit 2
}

# No turn finished, so there is nothing to compare: a count of 0 here would pass every comparison it should fail.
if ($line -match 'not taken') {
    Save-Verdict "not compared: attempt $Attempt's last-turn reading was not taken, because no turn finished"
    Write-Host "attempt ${Attempt} of ${Attempts}: no turn finished in that run, so there is no last-turn count to compare."
    exit 2
}

# `before shutdown: handles 803 (+394), GDI objects 26, threads 41` - one count each rather than a pair, so the pattern is
# the whole shape and a row that changes shape is refused as loudly as one that is missing. A pattern that skips part of a
# row matched nothing on a real run once and read every count as 0, which passed.
if (-not ($line -match '^  before shutdown: handles (?<end>\d+) \([^)]*\), GDI objects (?<gdi>\d+|n/a), threads (?<threads>\d+|n/a)')) {
    Save-Verdict "not compared: attempt $Attempt's last-turn row is not a shape this reads"
    Write-Host "attempt ${Attempt} of ${Attempts}: the last-turn row is not in the shape this comparison reads: $line"
    exit 2
}

# Read out of $Matches before anything else matches against it: a second -match replaces it, and a count read from a match
# that has no such group reads as 0 and passes every comparison it should fail.
$ended = [int]$Matches['end']
$gdiText = $Matches['gdi']
$threadsEnd = $Matches['threads']
$gdi = if ($gdiText -match '^\d+$') { [int]$gdiText } else { $null }
$shown = if ($null -eq $gdi) { 'GDI objects unreadable' } else { "$gdi GDI objects" }

# The run's thread count rides along but is not compared: it is here so a dispatch can say whether an attempt that ends
# high is holding threads, which the per-caller columns cannot rule out.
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
    # The last attempt of a loop too short to halve says so rather than passing in silence: a four-attempt dispatch is a
    # legitimate manual run, and it must not read as "no climb".
    if ($Attempt -eq $Attempts) {
        $verdict = "no verdict: $Attempts attempts is short of the $($Half * 2) this comparison needs, so nothing was judged"
        Save-Verdict $verdict
        Write-Host "attempt ${Attempt} of ${Attempts}: the loop is too short to judge - it needs $($Half * 2) attempts and got $Attempts"
        exit 0
    }

    $verdict = "no verdict yet: attempt $Attempt of $Attempts at $ended handles on its last turn, $said (the halves need $Half attempts each)"
    Save-Verdict $verdict
    Write-Host "attempt ${Attempt} of ${Attempts}: last turn held $ended handles and $said, too early for a verdict"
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
Save-Verdict "no climb: last turn handles $firstHalf and $lastHalf$gdiText ($splitText)$threadsText, within ${HandleClimb} handles and ${GdiClimb} GDI objects"
Write-Host "attempt ${Attempt} of ${Attempts}: last turn held $ended handles and $said; halves $firstHalf and $lastHalf ($splitText), no climb"

exit 0
