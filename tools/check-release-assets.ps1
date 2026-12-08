#Requires -Version 5.1
<#
.SYNOPSIS
    Checks the downloads a release published, the way somebody downloading them would.

.DESCRIPTION
    A release is two files on a page, and until now nothing looked at them after the upload: a missing asset, an upload
    that stopped halfway, or a CDN answer that was an HTML error page all look exactly like a good release from the
    workflow's side, because the step that created it succeeded. The check used to be done by hand after the run, which
    is the kind of check that stops happening.

    This asks the published URLs the same questions a downloader's machine does: the tag is a release, its prerelease
    flag follows the tag's suffix, it carries exactly the two downloads and no others, each answers a ranged request
    with 206, the bytes behind it start with the right signature (MZ for the setup, PK for the zip), the total length
    matches what GitHub lists, and the portable zip really holds a Controller stamped with this version.

    The release workflow runs it after it creates the release, so a bad upload is a red run rather than a report from
    whoever downloaded it. Run it by hand for a release that is already published:

        ./tools/check-release-assets.ps1 -Tag v0.53.59-beta

    It needs `gh` on PATH, signed in, or GH_TOKEN set. Nothing in the repository is written: the zip is unpacked under
    the temp folder and removed again.

.PARAMETER Tag
    The published tag, exactly as it appears: v0.53.59-beta.

.PARAMETER Repo
    owner/name, for a release that is not the current directory's repository. The workflow passes it.

.PARAMETER Runtime
    The runtime the downloads are named for. win-x64 is the only one the app ships for.

.PARAMETER TimeoutSeconds
    How long to keep asking for an asset that is not there yet. GitHub needs a moment after the upload before the
    download URL answers, which is the normal case in the release job rather than a fault.

.EXAMPLE
    ./tools/check-release-assets.ps1 -Tag v0.53.59-beta

.EXAMPLE
    ./tools/check-release-assets.ps1 -Tag v0.53.59-beta -Repo atomictikijim/PoolScoreboard
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $Tag,

    [string] $Repo = '',

    [string] $Runtime = 'win-x64',

    [int] $TimeoutSeconds = 120
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Write-Ok([string]$Message) {
    Write-Host "  ok  $Message" -ForegroundColor Green
}

# gh's failures arrive on stderr, and with $ErrorActionPreference = 'Stop' a redirected stderr line from a native
# command becomes a terminating error whose message is not the one gh wrote. This collects both streams and reports the
# exit code instead, so a refused command can be reported as the answer it was.
function Invoke-Gh {
    param([string[]]$Arguments)

    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $lines = & gh @Arguments 2>&1 | ForEach-Object { "$_" }
        return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = ($lines -join [Environment]::NewLine) }
    } finally {
        $ErrorActionPreference = $previous
    }
}

# The download URL is a redirect to a CDN host, and the ranged request has to be made against that host: whether a
# client carries Range across a redirect is its own business, and a check that depended on it would be testing the
# client. Nothing is downloaded here - only the headers are read.
function Resolve-AssetUrl {
    param([string]$Url)

    $handler = [System.Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect = $false
    $handler.UseProxy = $false
    $client = [System.Net.Http.HttpClient]::new($handler)
    $client.Timeout = [TimeSpan]::FromSeconds(60)
    $response = $null
    try {
        $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Get, $Url)
        $response = $client.SendAsync(
            $request, [System.Net.Http.HttpCompletionOption]::ResponseHeadersRead).GetAwaiter().GetResult()

        $status = [int]$response.StatusCode
        if ($status -ge 300 -and $status -lt 400) {
            $location = $response.Headers.Location
            if (-not $location) { throw "the download answered $status with no Location to follow" }
            if ($location.IsAbsoluteUri) { return $location.AbsoluteUri }
            return ([Uri]::new([Uri]$Url, $location)).AbsoluteUri
        }

        if ($status -ne 200) { throw "the download answered $status" }
        return $Url
    } finally {
        if ($response) { $response.Dispose() }
        $client.Dispose()
    }
}

# The first kilobyte, asked for as a range: the 206 is the proof the CDN will serve part of the file (so a resumed
# download works and the asset is a real object rather than a page in its place), the bytes are the signature, and the
# total in Content-Range is the length against what GitHub lists. Retried until the timeout, because a URL that answers
# 404 in the first seconds after an upload is the normal course of a release rather than a fault.
function Get-AssetStart {
    param([string]$Url, [long]$ExpectedSize, [string]$Name)

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    $lastProblem = 'nothing was asked'
    while ((Get-Date) -lt $deadline) {
        try {
            $final = Resolve-AssetUrl $Url

            $handler = [System.Net.Http.HttpClientHandler]::new()
            $handler.AllowAutoRedirect = $false
            $handler.UseProxy = $false
            $client = [System.Net.Http.HttpClient]::new($handler)
            $client.Timeout = [TimeSpan]::FromSeconds(120)
            $response = $null
            try {
                $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Get, $final)
                [void]$request.Headers.TryAddWithoutValidation('Range', 'bytes=0-1023')
                $response = $client.SendAsync($request).GetAwaiter().GetResult()

                $status = [int]$response.StatusCode
                if ($status -ne 206) { throw "it answered $status to a range request rather than 206" }

                $bytes = $response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
                if ($bytes.Length -eq 0) { throw 'it answered 206 with no bytes' }

                $range = $response.Content.Headers.ContentRange
                if (-not $range -or -not $range.HasLength) { throw 'it answered 206 with no total length' }

                return [pscustomobject]@{ Bytes = $bytes; Total = [long]$range.Length }
            } finally {
                if ($response) { $response.Dispose() }
                $client.Dispose()
            }
        } catch {
            $lastProblem = $_.Exception.Message
            Write-Host "  ..  $Name is not there yet: $lastProblem"
            Start-Sleep -Seconds 3
        }
    }

    throw "$Name did not download within $TimeoutSeconds seconds: $lastProblem"
}

# The portable zip in full, streamed to a file rather than held in memory: it is 80 MB.
function Save-Asset {
    param([string]$Url, [string]$Path)

    $handler = [System.Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect = $true
    $handler.UseProxy = $false
    $client = [System.Net.Http.HttpClient]::new($handler)
    $client.Timeout = [TimeSpan]::FromMinutes(10)
    $response = $null
    $stream = $null
    $file = $null
    try {
        $response = $client.GetAsync(
            $Url, [System.Net.Http.HttpCompletionOption]::ResponseHeadersRead).GetAwaiter().GetResult()
        if (-not $response.IsSuccessStatusCode) {
            throw "the download answered $([int]$response.StatusCode)"
        }

        $stream = $response.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
        $file = [IO.File]::Create($Path)
        $stream.CopyTo($file)
    } finally {
        if ($file) { $file.Dispose() }
        if ($stream) { $stream.Dispose() }
        if ($response) { $response.Dispose() }
        $client.Dispose()
    }
}

function Get-Signature([byte[]]$Bytes) {
    return (($Bytes[0..3] | ForEach-Object { '{0:X2}' -f $_ }) -join ' ')
}

$temp = Join-Path ([IO.Path]::GetTempPath()) ("pool-release-$([guid]::NewGuid().ToString('n'))")
$installed = $null

try {
    if ($Tag -notmatch '^v(?<version>\d+\.\d+\.\d+)(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$') {
        throw "'$Tag' is not a release tag, so there is no version to find downloads for. Use v<major>.<minor>.<patch>, with an optional suffix such as -beta."
    }
    $version = $Matches['version']
    # The suffix is the beta and earns the prerelease flag; the version the files are named after has none of it.
    $suffixed = $Tag.Substring(1).Contains('-')

    $view = Invoke-Gh (@('release', 'view', $Tag, '--json', 'tagName,isPrerelease,assets,url') +
        $(if ($Repo) { @('--repo', $Repo) } else { @() }))
    if ($view.ExitCode -ne 0) {
        throw "gh release view $Tag failed, so there is no published release to check: $($view.Output)"
    }
    $release = $view.Output | ConvertFrom-Json

    $installerName = "PoolScoreboard-Setup-$version-$Runtime.exe"
    $portableName = "PoolScoreboard-$version-$Runtime.zip"
    $expected = @($installerName, $portableName)

    $assets = @($release.assets)
    $names = @($assets | ForEach-Object { $_.name })
    $missing = @($expected | Where-Object { $names -notcontains $_ })
    if ($missing.Count -gt 0) {
        throw "$Tag is published with '$($names -join "', '")' rather than the two downloads; missing: $($missing -join ', ')"
    }
    $extra = @($names | Where-Object { $expected -notcontains $_ })
    if ($extra.Count -gt 0) {
        throw "$Tag carries '$($extra -join "', '")' beside the two downloads; the release page is two files, so an unexpected asset is a mistake rather than a bonus"
    }
    Write-Ok "$Tag is published with both downloads and nothing else"

    if ($suffixed -and -not $release.isPrerelease) {
        throw "$Tag carries a suffix, so it must publish as a prerelease, but the release is marked as the latest version"
    }
    if (-not $suffixed -and $release.isPrerelease) {
        throw "$Tag carries no suffix, so it is a finished version, but the release is marked as a prerelease"
    }
    Write-Ok "the release's prerelease flag is $($release.isPrerelease), as the tag's suffix says"

    $signatures = @{ $installerName = '4D 5A'; $portableName = '50 4B 03 04' }
    foreach ($name in $expected) {
        $asset = $assets | Where-Object { $_.name -eq $name } | Select-Object -First 1
        $start = Get-AssetStart $asset.url ([long]$asset.size) $name

        $signature = Get-Signature $start.Bytes
        # A prefix rather than the whole of it: the setup's signature is its first two bytes, and MZ is a prefix of
        # the DOS stub that follows it.
        if (-not $signature.StartsWith($signatures[$name])) {
            throw "$name starts with $signature, not $($signatures[$name]) - the download is not the file it is named as"
        }

        if ($start.Total -ne [long]$asset.size) {
            throw "$name is $($start.Total) bytes to the CDN and $($asset.size) bytes to GitHub, so the published file is not the one that was uploaded"
        }

        Write-Ok "$name is $($asset.size) bytes, serves a range (206), and starts $signature"
    }

    # The zip is the portable build and the only download whose contents can be read back: if this Controller is not
    # stamped with the version the tag names, the file came from somewhere else.
    New-Item -ItemType Directory -Path $temp -Force | Out-Null
    $zipPath = Join-Path $temp $portableName
    $portable = $assets | Where-Object { $_.name -eq $portableName } | Select-Object -First 1
    Save-Asset $portable.url $zipPath

    $zip = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
    try {
        $entry = $zip.Entries | Where-Object { $_.FullName -eq 'PoolScoreboard.Controller.exe' } | Select-Object -First 1
        if (-not $entry) {
            throw "$portableName holds no PoolScoreboard.Controller.exe at its root, so unzipping it would not give the app the page says it does"
        }

        $exePath = Join-Path $temp 'PoolScoreboard.Controller.exe'
        [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $exePath, $true)
    } finally {
        $zip.Dispose()
    }

    $info = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($exePath)
    if ($info.FileVersion -notlike "$version.*") {
        throw "the Controller in $portableName has file version $($info.FileVersion), and the tag publishes $version"
    }
    if ($info.ProductVersion -notlike "$version*") {
        throw "the Controller in $portableName has product version '$($info.ProductVersion)', and the tag publishes $version"
    }
    Write-Ok "the Controller in $portableName is stamped $($info.FileVersion) (product '$($info.ProductVersion)')"

    Write-Host ''
    Write-Host "Both downloads of $Tag are published and intact." -ForegroundColor Green
    exit 0
} catch {
    Write-Host "::error::$($_.Exception.Message)"
    exit 1
} finally {
    if (Test-Path -LiteralPath $temp) {
        Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
    }
}
