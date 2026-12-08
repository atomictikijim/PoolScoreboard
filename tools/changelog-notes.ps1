#Requires -Version 5.1
<#
.SYNOPSIS
    Prints the Change Log entry a released version is published as, cut to its headline and first paragraph.

.DESCRIPTION
    The release page's notes were a paragraph typed into .github/workflows/release.yml, and PROGRESS.md held an
    entry about the same change: the two were kept together by whoever remembered, and the pages of the recent
    releases had already drifted from the log - the page's "what is new" was written by hand for the page. The
    entry is the record of the change and the release page is where the people installing it read that record, so
    the page is taken from that entry - its headline and its first paragraph. The paragraphs under those are the
    proof (which fact holds it, what was measured, what was tried and reverted), written for whoever reads the log; a
    page repeating them buries the one thing someone downloading a build needs to know.

    An entry belongs to a version when the last line of the entry ends with that number. That is stricter than it
    looks, and deliberately: an entry's prose names the versions it builds on (0.53.47's names the 0.53.46 change
    it reverts), one older entry names a version of something else after its own, and the entries before 0.53.39
    carry their number in the middle of a sentence - so "the entry that mentions this version" would sometimes be
    a build released days earlier. An entry that does not end with its number earns no version at all, which is
    what makes a missing number a failed tag rather than a page with no news on it.

    Anything but exactly one match is refused: a version no entry claims, and a number two entries both claim.

    The release job asks for the tag's number and ci.yml asks for nothing - the version then comes from
    Directory.Build.props, which is what every push stamps and what the next tag must equal. So a version bump with
    no entry fails on the push that made it, at a second's cost, instead of at tag time.

.PARAMETER Version
    The number being released, as Directory.Build.props stamps it: 0.53.54, without the tag's v or its suffix.
    Defaults to VersionPrefix itself.

.PARAMETER OutFile
    Where to write the entry. Without it the entry is printed. The file is written as UTF-8 with no byte-order
    mark, because it is what `gh release --notes-file` publishes and a mark would be the page's first character.

.PARAMETER ProgressPath
    The changelog to read. Defaults to the repository's PROGRESS.md, so a local run needs only the version.

.EXAMPLE
    ./tools/changelog-notes.ps1 -OutFile "$env:RUNNER_TEMP/release-notes.md"
#>
[CmdletBinding()]
param(
    [string] $Version = '',

    [string] $OutFile = '',

    [string] $ProgressPath = ''
)

$ErrorActionPreference = 'Stop'

# Neither default can be worked out while the parameters bind, because $PSScriptRoot is not filled in yet: the log
# beside this script, and the version it is asked about when the caller does not know one.
if (-not $ProgressPath) {
    $ProgressPath = Join-Path $PSScriptRoot '..\PROGRESS.md'
}

if (-not $Version) {
    $propsPath = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\Directory.Build.props')).Path
    $props = [xml](Get-Content -LiteralPath $propsPath -Raw)
    $prefix = $props.Project.PropertyGroup | Where-Object { $_.VersionPrefix } | Select-Object -First 1

    if (-not $prefix -or -not $prefix.VersionPrefix) {
        Write-Host "::error::No VersionPrefix found in $propsPath, so there is no version to look up in the changelog."
        exit 1
    }

    $Version = [string] $prefix.VersionPrefix
}

# The ::error:: prefix is what turns this into a line on the run's summary page; run by hand it is just part of the
# message.
if ($Version -notmatch '^\d+\.\d+\.\d+$') {
    Write-Host "::error::'$Version' is not a version. Pass the numbers only, as Directory.Build.props stamps them: 0.53.54."
    exit 1
}

$resolved = (Resolve-Path -LiteralPath $ProgressPath).Path

# -Encoding UTF8 explicitly, because this file is UTF-8 with no byte-order mark and Windows PowerShell would
# otherwise read it in the machine's ANSI code page - a mangled em dash on the release page rather than a failure.
$lines = Get-Content -LiteralPath $resolved -Encoding UTF8

# The section the entries live in. Its own heading ends the search: the phases and the ranked list are "### " too,
# and every one of them would otherwise be read as a changelog entry that lost its version.
$start = -1
for ($i = 0; $i -lt $lines.Count; $i++) {
    if ($lines[$i] -match '^##\s+Change Log\s*$') {
        $start = $i + 1
        break
    }
}

if ($start -lt 0) {
    Write-Host "::error::$resolved has no '## Change Log' section, so there is no entry to publish as notes."
    exit 1
}

$end = $lines.Count
for ($i = $start; $i -lt $lines.Count; $i++) {
    if ($lines[$i] -match '^##\s') {
        $end = $i
        break
    }
}

# Each entry runs from its own heading to the next one, collected whole: the rule is about an entry's last line, and
# a search over the file as text has no idea where an entry stops.
$entries = @()
for ($i = $start; $i -lt $end; $i++) {
    if ($lines[$i] -notmatch '^###\s') { continue }

    $stop = $end
    for ($j = $i + 1; $j -lt $end; $j++) {
        if ($lines[$j] -match '^###\s') {
            $stop = $j
            break
        }
    }

    $entries += @{ From = $i; To = $stop }
    $i = $stop - 1
}

# The number has to end the entry's last line. The lookbehind keeps a longer number from being read as this one
# (127.0.0.1 is not a version of this project), and the optional period is the sentence the file writes it in.
$ending = '(?<![0-9.])' + [regex]::Escape($Version) + '\.?\s*$'
$claiming = @()
foreach ($entry in $entries) {
    $last = $entry.To - 1
    while ($last -gt $entry.From -and [string]::IsNullOrWhiteSpace($lines[$last])) { $last-- }

    if ($lines[$last] -match $ending) {
        $claiming += @{ From = $entry.From; Last = $last }
    }
}

if ($claiming.Count -eq 0) {
    Write-Host "::error::$resolved has no Change Log entry for $Version. An entry earns its version by ending with it - the last line of the entry says '... $Version.' - so the release page and the changelog are one text."
    exit 1
}

if ($claiming.Count -gt 1) {
    $headings = ($claiming | ForEach-Object { $lines[$_.From] }) -join '; '
    Write-Host "::error::$resolved has $($claiming.Count) Change Log entries that end with $Version ($headings). One version is one entry."
    exit 1
}

# The page keeps the entry's headline and its first paragraph. That paragraph ends at the first blank line or at the
# next bullet, because the log is written both ways: usually a blank line between every bullet, and in older entries
# (0.53.54's, for one) three bullets run together with only their indentation marking the continuation lines.
$found = $claiming[0]
$page = @($lines[$found.From])
$spaced = $false
$inParagraph = $false
for ($i = $found.From + 1; $i -le $found.Last; $i++) {
    $line = $lines[$i]

    if ([string]::IsNullOrWhiteSpace($line)) {
        if ($inParagraph) { break }

        # The blank line between the headline and its paragraph is the log's, not padding: without it the page draws
        # the bullet against the heading.
        if (-not $spaced) {
            $page += ''
            $spaced = $true
        }

        continue
    }

    if ($inParagraph -and $line -match '^\s*(?:[-*]|\d+\.)\s') { break }

    $inParagraph = $true
    $page += $line
}

$pageText = ($page -join [Environment]::NewLine).TrimEnd() + [Environment]::NewLine

if ($OutFile) {
    [System.IO.File]::WriteAllText($OutFile, $pageText, [System.Text.UTF8Encoding]::new($false))
    Write-Host "$Version is published as '$($lines[$found.From].Substring(4))' from $resolved, headline and first paragraph."
} else {
    Write-Output $pageText
}

exit 0
