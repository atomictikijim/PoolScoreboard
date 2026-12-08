#Requires -Version 5.1
<#
.SYNOPSIS
    Builds the release downloads: a self-installing exe that carries PoolScoreboard inside it, and the portable
    single-file exe on its own.

.DESCRIPTION
    Three steps, in this order because each needs the one before it. First the Controller is published as the same
    single self-contained exe the releases have always shipped. Then that exe is packed into a zip, which the setup
    project compiles in as an embedded resource - that is what makes the download one file rather than a folder to
    copy. Finally the setup is published the same way, and the finished installer is smoke-checked by running it
    quietly into a temp folder, confirming what it wrote (and that Settings -> Apps would list it), starting the
    Controller it installed and asking it to refuse a cross-site write while allowing a headerless one, and running
    the uninstaller it left behind.

    The smoke check writes the real HKEY_CURRENT_USER uninstall entry for the length of the check and removes it
    again, and installs with both shortcuts declined so nothing appears on the desktop or Start menu. If this machine
    already lists an installed PoolScoreboard, the check is skipped with a warning rather than overwriting an entry the
    operator is using.

.PARAMETER Configuration
    Build configuration. Release by default; the download is never a Debug build.

.PARAMETER Runtime
    The runtime identifier to publish for. win-x64 is the only one the app ships for.

.PARAMETER OutputDirectory
    Where the two downloads are written, relative to the repository root. dist by default.

.PARAMETER NoSmokeCheck
    Skip running the new installer. For a machine with a PoolScoreboard install worth keeping.

.EXAMPLE
    ./tools/build-installer.ps1

.EXAMPLE
    ./tools/build-installer.ps1 -OutputDirectory C:\temp\release -NoSmokeCheck
#>
[CmdletBinding()]
param(
    [string] $Configuration = 'Release',
    [string] $Runtime = 'win-x64',
    [string] $OutputDirectory = 'dist',
    [switch] $NoSmokeCheck
)

$ErrorActionPreference = 'Stop'

# Loaded by name before use: Windows PowerShell 5.1 does not resolve [System.Net.Http.HttpClient] until this has run,
# and the type then fails at the call rather than at the top. pwsh already has it, so this costs it nothing.
Add-Type -AssemblyName System.Net.Http

$root = Split-Path -Parent $PSScriptRoot

# Sends one JSON POST and hands back the status and the body, whatever the status is. HttpClient rather than
# Invoke-WebRequest because this runs on the developer's Windows PowerShell 5.1 and the job's pwsh alike, and 5.1 has
# no -SkipHttpErrorCheck: a 403 there arrives as a thrown error and the refusal's own words have to be dug back out.
function Send-Json {
    param(
        [Parameter(Mandatory = $true)][string] $Url,
        [hashtable] $Headers = @{},
        [string] $Body = ''
    )

    $handler = [System.Net.Http.HttpClientHandler]::new()
    # A proxy on this machine would be answering, not the app.
    $handler.UseProxy = $false
    $client = [System.Net.Http.HttpClient]::new($handler)
    $response = $null

    try {
        $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Post, $Url)
        foreach ($name in $Headers.Keys) {
            [void]$request.Headers.TryAddWithoutValidation($name, $Headers[$name])
        }

        $request.Content = [System.Net.Http.StringContent]::new($Body, [System.Text.Encoding]::UTF8, 'application/json')
        $response = $client.SendAsync($request).GetAwaiter().GetResult()
        $text = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()

        return [pscustomobject]@{ Status = [int]$response.StatusCode; Body = $text }
    }
    finally {
        if ($response) { $response.Dispose() }
        $client.Dispose()
    }
}

# The version is written in one place and stamped onto every project, so reading it from there is what keeps the
# download's name, the setup's title and the release tag from ever disagreeing.
$props = [xml](Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw)
$version = ($props.Project.PropertyGroup | Where-Object { $_.VersionPrefix } | Select-Object -First 1).VersionPrefix
if (-not $version) {
    throw 'Directory.Build.props names no VersionPrefix, so the download would have no version to be named after.'
}

$artifacts = Join-Path $root 'artifacts'
$appOutput = Join-Path $artifacts 'publish/app'
$setupOutput = Join-Path $artifacts 'publish/setup'
$payload = Join-Path $root 'PoolScoreboard.Setup/Payload/payload.zip'
$dist = Join-Path $root $OutputDirectory

foreach ($folder in @($appOutput, $setupOutput)) {
    if (Test-Path -LiteralPath $folder) {
        Remove-Item -LiteralPath $folder -Recurse -Force
    }
}

# Starts one Controller exe on a port and a %APPDATA% of its own, and proves it serves. Two downloads ship, and a
# download that has never been started has never been seen to work: the setup's copy is installed and started by the
# smoke check, and the portable single-file exe is unpacked from the zip and started the way an operator starts it.
#
# The port is written into a settings file on a temp %APPDATA% before anything binds, because 51234 is very likely
# taken by the Controller a developer is using. The operator's own folder is read before and after, so a launch that
# ignored the temp one is caught rather than reported as a passing check.
function Assert-ControllerServes {
    param(
        [Parameter(Mandatory = $true)][string] $Exe,
        [Parameter(Mandatory = $true)][string] $DataRoot,
        [Parameter(Mandatory = $true)][string] $What
    )

    $appDataRoot = Join-Path $DataRoot 'PoolScoreboard'
    New-Item -ItemType Directory -Path $appDataRoot -Force | Out-Null

    $listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, 0)
    $listener.Start()
    $port = $listener.LocalEndpoint.Port
    $listener.Stop()

    # The profile's port, applied before anything binds. camelCase because that is how the app writes it.
    Set-Content -LiteralPath (Join-Path $appDataRoot 'settings.json') -Encoding UTF8 -Value (@{
        version = 1
        profile = @{ overlayPort = $port }
    } | ConvertTo-Json -Depth 4)

    # What the operator's own data looks like before this launch, so the temp %APPDATA% can be seen to have been the
    # one the app used.
    $operatorData = Join-Path $env:APPDATA 'PoolScoreboard'
    $operatorFiles = @(Get-ChildItem -LiteralPath $operatorData -Recurse -File -ErrorAction SilentlyContinue |
        Select-Object -ExpandProperty FullName)

    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    $startInfo.FileName = $Exe
    $startInfo.UseShellExecute = $false
    $startInfo.EnvironmentVariables['APPDATA'] = $DataRoot

    Write-Host "Launching $What on port $port..."
    $started = [System.Diagnostics.Process]::Start($startInfo)

    try {
        $state = "http://127.0.0.1:$port/overlay/api/scoreboard/state"
        $deadline = (Get-Date).AddSeconds(45)
        $answered = $false

        while (-not $started.HasExited -and (Get-Date) -lt $deadline) {
            try {
                $response = Invoke-WebRequest -Uri $state -UseBasicParsing -TimeoutSec 5
                if ($response.StatusCode -eq 200) {
                    $answered = $true
                    break
                }
            }
            catch {
                # Nothing listening yet, which is the normal state for the first second or two.
                Start-Sleep -Milliseconds 250
            }
        }

        if ($started.HasExited) {
            throw "$What exited with code $($started.ExitCode) instead of serving the overlay."
        }

        if (-not $answered) {
            throw "$What started but $state did not answer 200 within 45 seconds."
        }

        # The cross-site guard, proved against the process the download installs rather than in a test host: the
        # same cue-ball write twice, once with the headers a browser puts on another site's request and once with
        # none, which is what the Stream Deck's own Website action sends. The cue ball is the observable because a
        # write to it needs no started match and lands in the state payload, so a refusal that still moved the dot
        # - the guard answering after the route has run - shows up here instead of passing as a 403.
        $cueWrite = "http://127.0.0.1:$port/overlay/api/cueball/contact"
        $cueRead = "http://127.0.0.1:$port/overlay/api/cueball/state"
        $spin = '{"x":0.25,"y":0.75}'

        $foreignWrite = Send-Json $cueWrite @{ 'Sec-Fetch-Site' = 'cross-site'; Origin = 'http://attacker.example' } $spin
        if ($foreignWrite.Status -ne 403) {
            throw "A cross-site cue-ball write to $What answered $($foreignWrite.Status) rather than 403, so another site's page can move the dot on the stream."
        }

        if ($foreignWrite.Body -notmatch 'another site') {
            throw "$What refused the cross-site write without saying why: '$($foreignWrite.Body)'."
        }

        $cue = Invoke-RestMethod -Uri $cueRead -TimeoutSec 5
        if ($null -ne $cue.x -and [math]::Abs([double]$cue.x - 0.25) -lt 0.01) {
            throw 'The refused cross-site write moved the cue ball anyway, so the guard is behind the route rather than in front of it.'
        }

        $ownWrite = Send-Json $cueWrite @{} $spin
        if ($ownWrite.Status -ne 200) {
            throw "A headerless cue-ball write, as the Stream Deck's Website action sends it, answered $($ownWrite.Status) rather than 200."
        }

        $cue = Invoke-RestMethod -Uri $cueRead -TimeoutSec 5
        if ($null -eq $cue.x -or [math]::Abs([double]$cue.x - 0.25) -gt 0.01 -or
            [math]::Abs([double]$cue.y - 0.75) -gt 0.01) {
            throw "The allowed cue-ball write did not move the dot on $What (x=$($cue.x), y=$($cue.y))."
        }
    }
    finally {
        if (-not $started.HasExited) {
            try { $started.Kill() } catch { }
            $started.WaitForExit(15000) | Out-Null
        }

        $started.Dispose()
    }

    $after = @(Get-ChildItem -LiteralPath $operatorData -Recurse -File -ErrorAction SilentlyContinue |
        Select-Object -ExpandProperty FullName)
    if (($after -join '|') -ne ($operatorFiles -join '|')) {
        throw "$operatorData changed while $What was started on a temp %APPDATA%, so the launch wrote into the operator's own data."
    }
}

# 1. The app: one self-contained exe, no .NET runtime for the operator to install.
Write-Host "Publishing the Controller $version for $Runtime..."
dotnet publish (Join-Path $root 'PoolScoreboard.Controller/PoolScoreboard.Controller.csproj') `
    --configuration $Configuration --runtime $Runtime --self-contained true --output $appOutput
if ($LASTEXITCODE -ne 0) {
    throw 'The Controller publish failed.'
}

$appExe = Join-Path $appOutput 'PoolScoreboard.Controller.exe'
if (-not (Test-Path -LiteralPath $appExe)) {
    throw "$appExe was not produced - the publish did not make a single file."
}

# A single-file publish leaves no assemblies beside the exe. One means the switch was lost and the download would
# need more than the exe it ships.
$stray = @(Get-ChildItem -LiteralPath $appOutput -Filter *.dll)
if ($stray.Count -gt 0) {
    throw "The publish left $($stray.Count) assembly file(s) beside the exe, so it is not a single-file build."
}

# 2. Pack it, because the setup carries the app inside itself.
Write-Host 'Packing the app into the setup...'
New-Item -ItemType Directory -Path (Split-Path -Parent $payload) -Force | Out-Null
if (Test-Path -LiteralPath $payload) {
    Remove-Item -LiteralPath $payload -Force
}

Compress-Archive -LiteralPath $appExe -DestinationPath $payload -Force

# 3. The setup, with that payload compiled in.
Write-Host "Publishing the setup $version for $Runtime..."
dotnet publish (Join-Path $root 'PoolScoreboard.Setup/PoolScoreboard.Setup.csproj') `
    --configuration $Configuration --runtime $Runtime --self-contained true --output $setupOutput
if ($LASTEXITCODE -ne 0) {
    throw 'The setup publish failed.'
}

$setupExe = Join-Path $setupOutput 'PoolScoreboard.Setup.exe'
if (-not (Test-Path -LiteralPath $setupExe)) {
    throw "$setupExe was not produced - the setup publish did not make a single file."
}

$stray = @(Get-ChildItem -LiteralPath $setupOutput -Filter *.dll)
if ($stray.Count -gt 0) {
    throw "The setup publish left $($stray.Count) assembly file(s) beside the exe, so it is not a single-file build."
}

# The payload is most of the download, so a setup no bigger than the app it carries left the resource behind.
$appSize = (Get-Item -LiteralPath $appExe).Length
$setupSize = (Get-Item -LiteralPath $setupExe).Length
if ($setupSize -lt $appSize) {
    throw "The setup is $([math]::Round($setupSize / 1MB, 1)) MB and the app alone is $([math]::Round($appSize / 1MB, 1)) MB, so the app was not packed into it."
}

# 4. The smoke check: the only proof that the download installs, is listed, and uninstalls, rather than only that it
# compiled. Quiet, into a temp folder, with both shortcuts declined.
$entry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\PoolScoreboard'
if ($NoSmokeCheck) {
    Write-Host 'Smoke check skipped (-NoSmokeCheck).'
} elseif (Test-Path -LiteralPath $entry) {
    Write-Warning "This machine already lists an installed PoolScoreboard, and the smoke check would overwrite its uninstall entry and then remove it. Skipped. Run the script on a machine with no install, or pass -NoSmokeCheck to silence this."
} else {
    $probe = Join-Path ([System.IO.Path]::GetTempPath()) ('poolscoreboard-smoke-' + [guid]::NewGuid().ToString('n'))
    # The app's own %APPDATA% for the launch check below, so starting it never opens the operator's settings.
    $probeData = Join-Path ([System.IO.Path]::GetTempPath()) ('poolscoreboard-appdata-' + [guid]::NewGuid().ToString('n'))

    # --dir names the parent, so the app lands in its own folder inside it, the same rule the form's Change button
    # applies. The file left beside that folder is what proves a removal takes the app's folder and not the parent.
    $installed = Join-Path $probe 'PoolScoreboard'
    $neighbour = Join-Path $probe 'kept-by-an-uninstall.txt'

    try {
        New-Item -ItemType Directory -Path $probe -Force | Out-Null
        Set-Content -LiteralPath $neighbour -Value 'this folder is not the install' -Encoding ASCII

        Write-Host "Smoke check: installing into $probe..."
        # Start-Process -Wait, not the call operator: PowerShell does not wait for a windowed exe it launches, and
        # the check below would then run against a folder the install had not written yet.
        $install = Start-Process -FilePath $setupExe -Wait -PassThru -ArgumentList @(
            '--quiet', '--install', "--dir=$probe", '--desktop=false', '--startmenu=false')
        if ($install.ExitCode -ne 0) {
            throw "The setup exited $($install.ExitCode) installing into $probe."
        }

        foreach ($file in @('PoolScoreboard.Controller.exe', 'Uninstall PoolScoreboard.exe', 'install.json')) {
            $written = Join-Path $installed $file
            if (-not (Test-Path -LiteralPath $written)) {
                throw "The install left no '$file' in $installed."
            }
        }

        if (-not (Test-Path -LiteralPath $entry)) {
            throw 'The install wrote no uninstall entry, so Settings -> Apps would not list it.'
        }

        $listed = Get-ItemProperty -LiteralPath $entry
        if ($listed.DisplayName -ne 'PoolScoreboard') {
            throw "The uninstall entry is named '$($listed.DisplayName)' rather than PoolScoreboard."
        }

        if ($listed.DisplayVersion -ne $version) {
            throw "The uninstall entry says version $($listed.DisplayVersion), and this build is $version."
        }

        # A removal with the app open must refuse before it touches anything: the folder delete is the last step, so a
        # removal that started anyway would unlist the app and then fail on the locked exe. The running app is
        # imitated the way Windows presents one - the image held open for writing - because a second Controller here
        # would exit at the single-instance guard and lock nothing.
        # Named for the probe, not $appExe and $uninstaller: those are the published files this script still needs
        # below, and quietly pointing them at a temp folder that gets deleted is how the portable zip stops existing.
        $installedApp = Join-Path $installed 'PoolScoreboard.Controller.exe'
        $installedUninstaller = Join-Path $installed 'Uninstall PoolScoreboard.exe'
        # Retried for a few seconds: a just-written 146 MB exe can spend a moment open to something else - a virus
        # scanner reading the binary it has never seen before is the usual one - and an exclusive open that fails for
        # that reason proves nothing about the uninstaller. The check is what the uninstaller does while the app is
        # open, not how quickly a scanner lets go.
        $running = $null
        $lockDeadline = (Get-Date).AddSeconds(15)
        while ($null -eq $running -and (Get-Date) -lt $lockDeadline) {
            try {
                $running = [System.IO.File]::Open($installedApp, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
            }
            catch [System.IO.IOException] {
                Start-Sleep -Milliseconds 500
            }
        }

        if ($null -eq $running) {
            throw "Could not take an exclusive handle on $installedApp within 15 seconds, so the check that a removal refuses a running app could not be set up. Something outside this script is holding the installed exe open."
        }

        try {
            $refusal = Start-Process -FilePath $installedUninstaller -Wait -PassThru -ArgumentList @('--quiet', '--uninstall')
            if ($refusal.ExitCode -eq 0) {
                throw 'The uninstaller removed an install whose app was open, so it fails halfway instead of saying to close it.'
            }

            foreach ($file in @('PoolScoreboard.Controller.exe', 'Uninstall PoolScoreboard.exe')) {
                if (-not (Test-Path -LiteralPath (Join-Path $installed $file))) {
                    throw "The refused uninstall removed '$file' anyway."
                }
            }

            if (-not (Test-Path -LiteralPath $entry)) {
                throw 'The refused uninstall removed the Settings entry anyway, so the app is still on disk and listed nowhere.'
            }
        }
        finally {
            $running.Dispose()
        }

        # It has to start and serve, not only install, and the portable download gets the same check below: a port
        # and a %APPDATA% of its own, the state endpoint polled until it answers, and the guard asked for two writes.
        if (@(Get-Process -Name 'PoolScoreboard.Controller' -ErrorAction SilentlyContinue).Count -gt 0) {
            Write-Warning 'Another PoolScoreboard Controller is running and only one may run per session, so the launch checks were skipped.'
        } else {
            Assert-ControllerServes -Exe $installedApp -DataRoot $probeData -What 'the installed Controller'
        }
        # Run the copy the install left behind, from inside the folder it has to delete: the hand-off to %TEMP% is
        # part of the path this proves.
        #
        # A quiet uninstaller that refuses says why on stderr - "PoolScoreboard is running from ... it will not remove a
        # copy that is in use" - and the first version of this threw that away, so a release that failed here named an
        # exit code and nothing else. The text is kept and reported.
        #
        # A refusal is also not always a fault. The check above has just killed the Controller it launched, and a 146 MB
        # exe written seconds ago is often still open to a virus scanner, which is exactly the race the lock check above
        # retries for. So the removal is retried on the same terms - fifteen seconds, half a second apart - and only a
        # refusal that outlasts them fails the run. The retry stops early if the uninstaller itself has gone, because a
        # removal that already ran must not be run a second time.
        $said = ''
        $removalAttempts = 0
        $retryRemovalUntil = (Get-Date).AddSeconds(15)
        while ($true) {
            $removalAttempts++
            $said = ''

            # The uninstaller can go between two attempts - the removal it started takes the folder it lives in - and a
            # start against a path that is no longer there is a raw "cannot find the file" error that says nothing about
            # the removal. There is nothing left to run; the checks below judge what it left behind.
            if (-not (Test-Path -LiteralPath $installedUninstaller)) { break }

            # Started through the framework rather than Start-Process: a process `Start-Process` starts with its error
            # stream redirected comes back with no exit code at all in Windows PowerShell, and an empty value compares
            # as a refusal — which is how a removal that had just worked was reported as one. This is the code the
            # uninstaller really returned.
            $startInfo = New-Object System.Diagnostics.ProcessStartInfo
            $startInfo.FileName = $installedUninstaller
            $startInfo.Arguments = '--quiet --uninstall'
            $startInfo.UseShellExecute = $false
            $startInfo.CreateNoWindow = $true
            $startInfo.RedirectStandardError = $true

            $removal = $null
            try {
                $removal = [System.Diagnostics.Process]::Start($startInfo)
            } catch {
                # The same gap, one line later: the file was there when it was checked and gone when it was started, so
                # the removal it was part of has already taken the folder. That is the end state these attempts are for.
                # Caught without a type, because PowerShell wraps a failure to start in its own
                # MethodInvocationException rather than letting the Win32Exception out, and a typed catch would miss it
                # and print exactly the raw "cannot find the file specified" this is here to replace.
                if (-not (Test-Path -LiteralPath $installedUninstaller)) { break }

                throw "The uninstaller could not be started: $($_.Exception.Message)"
            }

            try {
                if (-not $removal.WaitForExit(30000)) {
                    throw 'The uninstaller had not finished 30 seconds after it started, so the removal was abandoned.'
                }

                $said = $removal.StandardError.ReadToEnd().Trim()
                $code = $removal.ExitCode
            } finally {
                $removal.Dispose()
            }

            if ($code -eq 0) { break }

            $cause = if ($said) { $said } else { 'it said nothing on its error stream' }
            if (-not (Test-Path -LiteralPath $installedUninstaller) -or (Get-Date) -ge $retryRemovalUntil) {
                throw "The uninstaller exited $code after $removalAttempts attempt(s): $cause"
            }

            Write-Host "  ..  the removal refused (attempt $($removalAttempts)): $said; trying again"
            Start-Sleep -Milliseconds 500
        }

        # The installed copy hands the removal to a copy in %TEMP% and exits at once, because a running exe cannot
        # delete the folder it sits in. So the end state is what is waited for, not the exit code.
        $deadline = (Get-Date).AddSeconds(30)
        while ((Test-Path -LiteralPath $installed) -and (Get-Date) -lt $deadline) {
            Start-Sleep -Milliseconds 250
        }

        if (Test-Path -LiteralPath $installed) {
            throw "$installed is still there 30 seconds after an uninstall."
        }

        if (-not (Test-Path -LiteralPath $neighbour)) {
            throw "The uninstall deleted $probe, the folder --dir named, and not only the app's folder inside it."
        }

        while ((Test-Path -LiteralPath $entry) -and (Get-Date) -lt $deadline) {
            Start-Sleep -Milliseconds 250
        }

        if (Test-Path -LiteralPath $entry) {
            throw 'The uninstall entry is still there after an uninstall, so Settings -> Apps would list a program that is gone.'
        }

        Write-Host 'Smoke check passed: the installer installs, is listed, and uninstalls cleanly.'
    }
    finally {
        # A check that failed must not leave its entry behind: the next run would read it as an install and skip the
        # check, and Settings would list an app whose folder is already gone. Only the probe's own entry is removed,
        # recognised by the folder it names — a real install on this machine is not this script's to unregister.
        if (Test-Path -LiteralPath $entry) {
            $leftoverEntry = Get-ItemProperty -LiteralPath $entry -ErrorAction SilentlyContinue
            if ($leftoverEntry -and $leftoverEntry.InstallLocation -eq $installed) {
                Remove-Item -LiteralPath $entry -Recurse -Force -ErrorAction SilentlyContinue
            }
        }

        foreach ($leftover in @($probe, $probeData)) {
            if (Test-Path -LiteralPath $leftover) {
                Remove-Item -LiteralPath $leftover -Recurse -Force -ErrorAction SilentlyContinue
            }
        }
    }
}

# 5. The downloads. The installer is what the release points people at; the zip is the portable build for anyone who
# would rather not install anything.
New-Item -ItemType Directory -Path $dist -Force | Out-Null

$installer = Join-Path $dist "PoolScoreboard-Setup-$version-$Runtime.exe"
$portable = Join-Path $dist "PoolScoreboard-$version-$Runtime.zip"

Copy-Item -LiteralPath $setupExe -Destination $installer -Force
Compress-Archive -LiteralPath $appExe -DestinationPath $portable -Force

# The payload is only needed to build the setup; leaving it would be a stale copy of an old app in the tree.
Remove-Item -LiteralPath $payload -Force

# 6. The portable download, started as an operator starts it: unzipped, then run from the folder it came out of. It is
# the same publish the setup carries, but it is packed and unpacked on the way here, and it is the download for anyone
# who would rather not install anything, so the exe inside the zip is the one that has to be seen serving.
if ($NoSmokeCheck) {
    Write-Host 'Portable check skipped (-NoSmokeCheck).'
} elseif (@(Get-Process -Name 'PoolScoreboard.Controller' -ErrorAction SilentlyContinue).Count -gt 0) {
    Write-Warning 'Another PoolScoreboard Controller is running and only one may run per session, so the portable check was skipped.'
} else {
    $unpacked = Join-Path ([System.IO.Path]::GetTempPath()) ('poolscoreboard-portable-' + [guid]::NewGuid().ToString('n'))

    try {
        Expand-Archive -LiteralPath $portable -DestinationPath $unpacked -Force

        $portableExe = Join-Path $unpacked 'PoolScoreboard.Controller.exe'
        if (-not (Test-Path -LiteralPath $portableExe)) {
            $found = @(Get-ChildItem -LiteralPath $unpacked -Recurse -File | Select-Object -ExpandProperty Name) -join ', '
            throw "The portable zip holds no PoolScoreboard.Controller.exe, so the download is not the app (it holds: $found)."
        }

        Write-Host 'Portable check: starting the exe from the zip...'
        Assert-ControllerServes -Exe $portableExe -DataRoot (Join-Path $unpacked 'appdata') -What 'the portable single-file exe from the zip'
    }
    finally {
        Remove-Item -LiteralPath $unpacked -Recurse -Force -ErrorAction SilentlyContinue
    }
}

Write-Host ''
Write-Host "PoolScoreboard $version"
Write-Host ("  installer  {0}  ({1:N1} MB)" -f $installer, ((Get-Item -LiteralPath $installer).Length / 1MB))
Write-Host ("  portable   {0}  ({1:N1} MB)" -f $portable, ((Get-Item -LiteralPath $portable).Length / 1MB))
