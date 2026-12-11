<#
.SYNOPSIS
    Repeats the live checks that unit tests cannot cover, against the real app.

.DESCRIPTION
    Everything here was, until now, done by hand with throwaway scripts in %TEMP%, which meant nobody
    could repeat or trust it. Each scenario prints an "ok" line per assertion and the script exits
    non-zero if any of them fails.

      crash-resume   start a match, score 2-1, let the debounce write match.json, kill the process with
                     no OnExit (that is the crash), relaunch and check the overlay serves 2-1 again,
                     then RESET MATCH and check the snapshot is deleted.

      banner-retry   hold 127.0.0.1:51234 with a program that is not this app, launch the Controller and
                     check the window says the overlay is off and offers Retry, then free the port,
                     press Retry and check the overlay serves and the banner is gone.

      port-change    move the port from the OVERLAY PORT field and check the overlay follows it, that the
                     choice is saved and a relaunch comes back on it, that Help lists the overlay on that
                     port and no longer on the old one, and that a foreign listener on the *configured*
                     port is named in the banner with Retry recovering once it is freed.

      leftover       run a Controller built from before the single-instance guard, which keeps the port
                     with a window showing. The current build must leave it alone and tell the operator
                     to close that window; hiding the window and pressing Retry must then close the
                     leftover and take the port back.

      rim-look       the bar's 1px rim as pixels, at 50%, 100% and 200% overall scale and at a 12 degree
                     lean: the bar's width proves the capture drew the style under test, and the rows
                     above the band show the rim is still there rather than thinned out by the scale.

      cross-site     the guard against another site's page, over real sockets: a started match, then a
                     ball asked for by five shapes of foreign request, each refused with 403 and the
                     ball still on the table; the same toggle from the four clients that must work,
                     each 200 with the ball pocketed; reads still answered; the cue-ball POSTs; and a
                     cross-site shot-clock start that leaves no clock counting.

      auto-file      win a match on a throwaway %APPDATA% and check the live view files it without a
                     button being pressed: "Saved to history" beside the winner banner, no SAVE TO
                     HISTORY, history.json holding the match, and RESET MATCH leaving that row in the
                     History window.

    The operator's %APPDATA%\PoolScoreboard is backed up first and restored afterwards - auto-file launches
    the Controller on a temp one of its own, so the history it writes is not the operator's - every process
    this script started is stopped, and the pre-guard worktree is removed.

.PARAMETER Scenario
    all (default), or one of the seven names above.

.PARAMETER SecondPort
    Port the port-change scenario moves to. Defaults to 7 above -Port, so the two can never be confused.

.PARAMETER Exe
    Controller to test. Defaults to the Debug build.

.PARAMETER PreGuardCommit
    Commit used for the leftover scenario's old build. It must predate the single-instance guard
    (4cceaff), otherwise the second launch exits instead of holding the port.

.EXAMPLE
    dotnet build
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\verify-live.ps1

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\verify-live.ps1 -Scenario crash-resume
#>
[CmdletBinding()]
param(
    [ValidateSet('all', 'port-change', 'crash-resume', 'banner-retry', 'leftover', 'rim-look', 'cross-site', 'auto-file')]
    [string]$Scenario = 'all',

    [string]$Exe,

    [int]$Port = 51234,

    [int]$SecondPort = 0,

    [string]$PreGuardCommit = '1acddbd'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class VerifyWin32
{
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);

    // UIA's Invoke on the button that opens the modal Help window does not run its command reliably, so the
    // window is opened the way the operator opens it: give the Controller the keyboard, focus the button and
    // press space. This only reports whether the window exists; the caller reads it through UIA.
    public static bool HasWindow(int targetProcessId, string title)
    {
        bool found = false;
        EnumWindows((handle, state) =>
        {
            uint processId;
            GetWindowThreadProcessId(handle, out processId);
            if (processId == targetProcessId && TitleOf(handle) == title)
            {
                found = true;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private delegate bool EnumProc(IntPtr handle, IntPtr state);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr state);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr handle, System.Text.StringBuilder text, int count);

    private static string TitleOf(IntPtr handle)
    {
        var text = new System.Text.StringBuilder(256);
        GetWindowTextW(handle, text, 256);
        return text.ToString();
    }
}
"@

$root = Split-Path $PSScriptRoot -Parent
if (-not $Exe) { $Exe = Join-Path $root 'PoolScoreboard.Controller\bin\Debug\net8.0-windows\PoolScoreboard.Controller.exe' }
$AppData = Join-Path $env:APPDATA 'PoolScoreboard'
$MatchPath = Join-Path $AppData 'match.json'
$SettingsPath = Join-Path $AppData 'settings.json'
$BaseUrl = "http://127.0.0.1:$Port"

$script:Started = New-Object System.Collections.ArrayList
$script:Failures = New-Object System.Collections.ArrayList
$script:Worktree = $null
$script:AppDataBackup = $null
$script:TempScripts = New-Object System.Collections.ArrayList

function Write-Step([string]$Text) {
    Write-Host ''
    Write-Host "== $Text ==" -ForegroundColor Cyan
}

function Assert-That($Condition, [string]$Message) {
    if (-not $Condition) { throw "CHECK FAILED: $Message" }
    Write-Host "  ok  $Message" -ForegroundColor Green
}

function Get-ControllerWindow([int]$TargetPid) {
    $condition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $TargetPid)
    [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
        [System.Windows.Automation.TreeScope]::Children, $condition)
}

function Wait-ControllerWindow([int]$TargetPid, [int]$TimeoutSeconds = 25) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        $window = Get-ControllerWindow $TargetPid
        if ($window) { return $window }
        Start-Sleep -Milliseconds 250
    }
    throw "no window appeared for pid $TargetPid within $TimeoutSeconds s"
}

function Get-ElementText($Element) {
    if (-not $Element) { return '' }
    $all = $Element.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.Condition]::TrueCondition)
    $names = foreach ($item in $all) { if ($item.Current.Name) { $item.Current.Name } }
    return ($names -join ' | ')
}

function Get-WindowText([int]$TargetPid) {
    return Get-ElementText (Get-ControllerWindow $TargetPid)
}

function Get-OverlayPortField([int]$TargetPid) {
    $window = Get-ControllerWindow $TargetPid
    if (-not $window) { return $null }
    $byId = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'OverlayPortBox')
    return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $byId)
}

function Set-OverlayPort([int]$TargetPid, [int]$Value) {
    $field = Get-OverlayPortField $TargetPid
    if (-not $field) { return $false }
    $field.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue("$Value")

    # The field commits when it loses focus, so move focus within the window the way leaving it would.
    $window = Get-ControllerWindow $TargetPid
    $byName = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::NameProperty, 'Help')
    $anchor = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $byName)
    if ($anchor) { $anchor.SetFocus() }
    return $true
}

function Wait-SavedOverlayPort([int]$Expected, [int]$TimeoutSeconds = 15) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-Path $SettingsPath) {
            try {
                $saved = Get-Content $SettingsPath -Raw | ConvertFrom-Json
                if ($saved.profile.overlayPort -eq $Expected) { return $true }
            } catch {
                # A save that is half read is not a failure; read it again on the next pass.
            }
        }
        Start-Sleep -Milliseconds 300
    }
    return $false
}

function Get-HelpWindow([int]$TargetPid) {
    $windows = [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
        [System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($window in $windows) {
        if ($window.Current.ProcessId -eq $TargetPid -and $window.Current.Name -eq 'PoolScoreboard Help') {
            return $window
        }
    }

    # Being owned by the Controller, the dialog is as often a child of that window in the UIA tree as a sibling
    # of it, so look there too before giving up.
    $controller = Get-ControllerWindow $TargetPid
    if ($controller) {
        $byName = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, 'PoolScoreboard Help')
        $nested = $controller.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $byName)
        if ($nested) { return $nested }
    }
    return $null
}

# A window launched by a background process is normally refused the foreground, and without it the space key
# below never reaches the app. Minimizing and restoring is the way round that.
function Show-ControllerForeground([IntPtr]$Handle) {
    [VerifyWin32]::ShowWindow($Handle, 6) | Out-Null   # SW_MINIMIZE
    Start-Sleep -Milliseconds 250
    [VerifyWin32]::ShowWindow($Handle, 9) | Out-Null   # SW_RESTORE
    [VerifyWin32]::SetForegroundWindow($Handle) | Out-Null
    Start-Sleep -Milliseconds 800
}

function Get-FocusedElementName {
    try {
        $focused = [System.Windows.Automation.AutomationElement]::FocusedElement
        if ($focused) { return $focused.Current.Name }
    } catch { }
    return ''
}

function Open-HelpWindow([int]$TargetPid, [int]$TimeoutSeconds = 20) {
    $controller = Get-ControllerWindow $TargetPid
    if (-not $controller) { throw "no Controller window for pid $TargetPid" }

    # The operator's own click: give the Controller the keyboard, focus the button, press space. UIA's Invoke on
    # this button does not run its command dependably - it is what opens the modal dialog, which no other check
    # here has to do - so it is not used.
    Show-ControllerForeground ([IntPtr]$controller.Current.NativeWindowHandle)
    $controller = Get-ControllerWindow $TargetPid
    $byName = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::NameProperty, 'Help')
    $helpButton = $controller.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $byName)
    if (-not $helpButton) { throw 'the Help button is not in the top bar' }
    $helpButton.SetFocus()
    Start-Sleep -Milliseconds 400
    [System.Windows.Forms.SendKeys]::SendWait(' ')

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        $opened = Get-HelpWindow $TargetPid
        if ($opened) { return $opened }
        Start-Sleep -Milliseconds 250
    }

    # Worth keeping: the two ways this fails look identical in the assertions. A window Win32 can see but UIA
    # cannot means the lookup is wrong; a window neither sees means the key never reached the button.
    $visible = [VerifyWin32]::HasWindow($TargetPid, 'PoolScoreboard Help')
    Write-Host "  ..  Help did not open (window seen by Win32: $visible, focused element: '$(Get-FocusedElementName)')"
    return $null
}

function Close-HelpWindow($HelpWindow, [int]$TimeoutSeconds = 10) {
    $targetPid = [int]$HelpWindow.Current.ProcessId
    $handle = [IntPtr]$HelpWindow.Current.NativeWindowHandle
    [VerifyWin32]::PostMessage($handle, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if (-not [VerifyWin32]::HasWindow($targetPid, 'PoolScoreboard Help')) { return $true }
        Start-Sleep -Milliseconds 250
    }
    return $false
}

# Any window of this app by its title, looked for the two ways a dialog can appear: a child of the desktop beside the
# Controller, or a child of the Controller itself.
function Get-AppWindow([int]$TargetPid, [string]$Title) {
    $windows = [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
        [System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($window in $windows) {
        if ($window.Current.ProcessId -eq $TargetPid -and $window.Current.Name -eq $Title) { return $window }
    }

    $controller = Get-ControllerWindow $TargetPid
    if ($controller) {
        $byName = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, $Title)
        return $controller.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $byName)
    }
    return $null
}

# The look's sliders are behind a button that opens a modal dialog, so it is opened the way the operator opens it and
# for the same reason as Help: UIA's Invoke on such a button does not run its command dependably.
function Open-LookWindow([int]$TargetPid, [int]$TimeoutSeconds = 20) {
    $controller = Get-ControllerWindow $TargetPid
    if (-not $controller) { throw "no Controller window for pid $TargetPid" }

    Show-ControllerForeground ([IntPtr]$controller.Current.NativeWindowHandle)
    $controller = Get-ControllerWindow $TargetPid
    $byName = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::NameProperty, 'LOOK')
    $lookButton = $controller.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $byName)
    if (-not $lookButton) { throw 'the LOOK button is not on the setup screen' }
    $lookButton.SetFocus()
    Start-Sleep -Milliseconds 400
    [System.Windows.Forms.SendKeys]::SendWait(' ')

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        $opened = Get-AppWindow $TargetPid 'PoolScoreboard Look'
        if ($opened) { return $opened }
        Start-Sleep -Milliseconds 250
    }

    $visible = [VerifyWin32]::HasWindow($TargetPid, 'PoolScoreboard Look')
    Write-Host "  ..  LOOK did not open (window seen by Win32: $visible, focused element: '$(Get-FocusedElementName)')"
    return $null
}

function Close-AppWindow($AppWindow, [string]$Title, [int]$TimeoutSeconds = 10) {
    $targetPid = [int]$AppWindow.Current.ProcessId
    if ($targetPid -le 0) { return $false }
    $handle = [IntPtr]$AppWindow.Current.NativeWindowHandle
    [VerifyWin32]::PostMessage($handle, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if (-not [VerifyWin32]::HasWindow($targetPid, $Title)) { return $true }
        Start-Sleep -Milliseconds 250
    }
    return $false
}

# A window opened by a top-bar button, opened the way its own command opens it. The keyboard route - give the
# Controller the foreground, focus the button, press space - was tried first and never opened the History window,
# so it is not kept: the command is the route that works, and it needs no foreground. The window is looked for the
# two ways a dialog can appear, through Get-AppWindow.
function Open-ButtonWindow([int]$TargetPid, [string]$ButtonLabel, [string]$Title, [int]$TimeoutSeconds = 20) {
    if (-not (Get-ControllerWindow $TargetPid)) { throw "no Controller window for pid $TargetPid" }
    if (-not (Invoke-WindowButton $TargetPid $ButtonLabel 5)) { throw "the $ButtonLabel button is not in the top bar" }

    $opened = Wait-AppWindow $TargetPid $Title $TimeoutSeconds
    if ($opened) { return $opened }

    # Worth keeping: a window Win32 can see but UIA cannot means the lookup is wrong; a window neither sees means the
    # command never reached the button.
    $visible = [VerifyWin32]::HasWindow($TargetPid, $Title)
    Write-Host "  ..  $Title did not open (window seen by Win32: $visible)"
    return $null
}

# Waits up to the timeout for a window of this app by its title, and returns it when it appears.
function Wait-AppWindow([int]$TargetPid, [string]$Title, [int]$TimeoutSeconds) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        $opened = Get-AppWindow $TargetPid $Title
        if ($opened) { return $opened }
        Start-Sleep -Milliseconds 250
    }
    return $null
}

function Invoke-NamedElement($Root, [string]$Label) {
    $byName = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::NameProperty, $Label)
    $element = $Root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $byName)
    if (-not $element) { return $false }
    $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    return $true
}

function Wait-WindowText([int]$TargetPid, [string]$Pattern, [int]$TimeoutSeconds = 20) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        $text = Get-WindowText $TargetPid
        if ($text -match $Pattern) { return $text }
        Start-Sleep -Milliseconds 300
    }
    return $null
}

# The one button lookup: the button in the Controller whose caption is this, or $null when the window or the button
# is not there. Pressing a button and asking whether it is there both go through it, so the two cannot disagree
# about what a button is.
function Find-WindowButton([int]$TargetPid, [string]$Label) {
    $window = Get-ControllerWindow $TargetPid
    if (-not $window) { return $null }
    $byType = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::Button)
    foreach ($button in $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $byType)) {
        if ($button.Current.Name -eq $Label) { return $button }
    }
    return $null
}

function Invoke-WindowButton([int]$TargetPid, [string]$Label, [int]$TimeoutSeconds = 20) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        $button = Find-WindowButton $TargetPid $Label
        if ($button) {
            $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            return $true
        }
        Start-Sleep -Milliseconds 300
    }
    return $false
}

# Whether the Controller is showing a button with this caption. A button bound to a collapsed Visibility is not in
# the tree at all, so this is how "the win offers no save button" is asked rather than by reading the window text.
function Test-WindowButton([int]$TargetPid, [string]$Label) {
    return $null -ne (Find-WindowButton $TargetPid $Label)
}

function Hide-ProcessWindow([System.Diagnostics.Process]$Process) {
    $Process.Refresh()
    $handle = $Process.MainWindowHandle
    if ($handle -eq [IntPtr]::Zero) { return }

    [VerifyWin32]::ShowWindow($handle, 0) | Out-Null
    for ($i = 0; $i -lt 25; $i++) {
        Start-Sleep -Milliseconds 200
        $Process.Refresh()
        if ($Process.MainWindowHandle -eq [IntPtr]::Zero) { return }
    }
    throw "could not hide the window of pid $($Process.Id)"
}

function Get-PortOwnerPid([int]$OnPort = $Port) {
    $connection = Get-NetTCPConnection -LocalPort $OnPort -State Listen -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($connection) { return [int]$connection.OwningProcess }
    return 0
}

function Wait-PortOwner([int]$ExpectedPid, [int]$TimeoutSeconds = 25, [int]$OnPort = $Port) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if ((Get-PortOwnerPid $OnPort) -eq $ExpectedPid) { return $true }
        Start-Sleep -Milliseconds 250
    }
    return $false
}

function Wait-PortFree([int]$TimeoutSeconds = 20, [int]$OnPort = $Port) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if ((Get-PortOwnerPid $OnPort) -eq 0) { return $true }
        Start-Sleep -Milliseconds 250
    }
    return $false
}

# A listener in another process: not this app, so the Controller can only report it.
function Start-ForeignHolder([int]$OnPort) {
    $path = Join-Path ([IO.Path]::GetTempPath()) ("pool-block-$([guid]::NewGuid().ToString('n')).ps1")
    Set-Content -Path $path -Encoding ASCII -Value @"
`$listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, $OnPort)
`$listener.Start()
try { Start-Sleep -Seconds 300 } finally { `$listener.Stop() }
"@
    $script:TempScripts.Add($path) | Out-Null
    $holder = Start-Process -FilePath 'powershell.exe' `
        -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $path) `
        -WindowStyle Hidden -PassThru
    $script:Started.Add($holder) | Out-Null
    return $holder
}

function Start-Controller([string]$Path) {
    $process = Start-Process -FilePath $Path -PassThru
    $script:Started.Add($process) | Out-Null
    return $process
}

# A Controller whose data folder is the one named rather than the operator's. AppDataFolder honours the APPDATA
# variable, and Start-Process passes the parent's environment only, so the folder is set on the child's own start
# information. That is what keeps a scenario's history out of the operator's, which is the point of it.
function Start-ControllerOn([string]$Path, [string]$AppDataRoot) {
    $info = [System.Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $Path
    $info.UseShellExecute = $false
    $info.EnvironmentVariables['APPDATA'] = $AppDataRoot
    $process = [System.Diagnostics.Process]::Start($info)
    $script:Started.Add($process) | Out-Null
    return $process
}

function Wait-State([int]$TimeoutSeconds = 25, [int]$OnPort = $Port) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        try {
            return Invoke-RestMethod -Uri "http://127.0.0.1:$OnPort/overlay/api/scoreboard/state" -TimeoutSec 3
        } catch {
            Start-Sleep -Milliseconds 300
        }
    }
    return $null
}

function Wait-OverlayDown([int]$TimeoutSeconds = 10, [int]$OnPort = $Port) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        try {
            Invoke-RestMethod -Uri "http://127.0.0.1:$OnPort/overlay/api/scoreboard/state" -TimeoutSec 2 | Out-Null
            Start-Sleep -Milliseconds 300
        } catch {
            return $true
        }
    }
    return $false
}

# The guard is about what a browser says about a request, so a probe has to send exactly those headers and nothing
# else. HttpClient adds none of them, and a redirect is not followed: what is wanted is the status the app answered
# with, not what something in front of it would answer.
function Invoke-Probe {
    param(
        [string]$Path,
        [hashtable]$Headers = @{},
        [string]$Method = 'GET',
        [string]$Body = ''
    )

    $handler = [System.Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect = $false
    # A proxy on this machine would be making the request, not the probe.
    $handler.UseProxy = $false
    $client = [System.Net.Http.HttpClient]::new($handler)
    $response = $null
    try {
        $request = [System.Net.Http.HttpRequestMessage]::new(
            [System.Net.Http.HttpMethod]::new($Method), "$BaseUrl$Path")
        foreach ($name in $Headers.Keys) {
            [void]$request.Headers.TryAddWithoutValidation($name, $Headers[$name])
        }
        if ($Body) {
            $request.Content = [System.Net.Http.StringContent]::new(
                $Body, [System.Text.Encoding]::UTF8, 'application/json')
        }

        $response = $client.SendAsync($request).GetAwaiter().GetResult()
        $text = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        return [pscustomobject]@{ Status = [int]$response.StatusCode; Body = $text }
    } finally {
        if ($response) { $response.Dispose() }
        $client.Dispose()
    }
}

function Test-BallPocketed([int]$Number) {
    $state = Invoke-RestMethod -Uri "$BaseUrl/overlay/api/scoreboard/state" -TimeoutSec 5
    return (@($state.pocketedBalls) -contains $Number)
}

function Invoke-Control([string]$Path) {
    $response = Invoke-WebRequest -Uri "$BaseUrl/api/control/$Path" -UseBasicParsing -TimeoutSec 5
    if ($response.StatusCode -ne 200) { throw "control $Path returned $($response.StatusCode)" }
}

# git writes its progress to stderr, and with $ErrorActionPreference = 'Stop' a redirected stderr line from a
# native command becomes a terminating error. This runs one, collects both streams and reports the exit code
# instead, so a failed build can be reported as a failed build.
function Invoke-Native {
    param([string]$FilePath, [string[]]$Arguments)

    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $lines = & $FilePath @Arguments 2>&1 | ForEach-Object { "$_" }
        return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = ($lines -join [Environment]::NewLine) }
    } finally {
        $ErrorActionPreference = $previous
    }
}

function Stop-ProcessQuietly([System.Diagnostics.Process]$Process) {
    try {
        if (-not $Process.HasExited) {
            Stop-Process -Id $Process.Id -Force -ErrorAction SilentlyContinue
            # Waited for, because the files it held - controller.log, a history being written - are unreadable to
            # the temp cleanup for a moment after the kill, and a folder it could not delete would outlive the run.
            $Process.WaitForExit(10000) | Out-Null
        }
    } catch {
        # Already gone; nothing to stop.
    }
}

function Stop-AllStarted {
    foreach ($process in $script:Started) { Stop-ProcessQuietly $process }
    $script:Started.Clear()
    Wait-PortFree 15 | Out-Null
}

# The style sliders are on the LOOK window now, which is a dialog of its own: it is a child of the Controller in the UIA
# tree as often as a sibling of it, so every window of the process is searched rather than the first one found.
function Set-StyleSlider([int]$TargetPid, [double]$Maximum, [double]$Value) {
    $windows = [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
        [System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
    $byType = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::Slider)
    foreach ($window in $windows) {
        if ($window.Current.ProcessId -ne $TargetPid) { continue }
        foreach ($slider in $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $byType)) {
            $range = $slider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
            if ($range.Current.Maximum -eq $Maximum) {
                $range.SetValue($Value)
                return $true
            }
        }
    }
    return $false
}

function Wait-StyleValue([string]$Property, [int]$Expected, [int]$TimeoutSeconds = 15) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        $state = Wait-State 2
        if ($state -and ($state.style.$Property -eq $Expected)) { return $state }
        Start-Sleep -Milliseconds 250
    }
    return $null
}

# The scale and the lean, set and read back, because a slider write and the frame that carries it are two moments. The
# two sliders are found by the maximum that tells them apart: scale runs 50-200 and the lean is the only 0-12 one.
function Set-Style {
    param([int]$TargetPid, [int]$Scale, [int]$Skew)

    Assert-That (Set-StyleSlider $TargetPid 200 $Scale) "the scale slider took ${Scale}%"
    Assert-That (Set-StyleSlider $TargetPid 12 $Skew) "the skew slider took ${Skew} degrees"
    Assert-That ($null -ne (Wait-StyleValue 'overallScale' $Scale)) "the overlay reports ${Scale}%"
    $state = Wait-StyleValue 'skewAngleDegrees' $Skew
    Assert-That ($null -ne $state) "the overlay reports a ${Skew} degree lean"
    return $state
}

# The bar's rim is a drawing, not a measurement: a transform never changes layout, so every number the overlay
# reports is identical whether the rim was painted or clipped away. The only honest check rasterises the page and
# reads the rows back. That needs a browser with a debugging port, because the CLI's --screenshot fires as soon as
# the page loads - before its event stream has delivered the frame that carries the style under test - while
# --virtual-time-budget never expires at all while that stream is open.
function Get-BrowserExe {
    $candidates = @(
        (Join-Path ${env:ProgramFiles} 'Microsoft\Edge\Application\msedge.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Microsoft\Edge\Application\msedge.exe'),
        (Join-Path $env:LOCALAPPDATA 'Microsoft\Edge\Application\msedge.exe'))
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path $candidate)) { return $candidate }
    }
    return $null
}

# One protocol message back, whole: a screenshot arrives split over several frames, and a half-read answer would be
# read as a different call's. A browser that stops answering throws here rather than hanging the run.
function Receive-CdpFrame($Session) {
    $buffer = New-Object byte[] 262144
    $segment = [ArraySegment[byte]]::new($buffer)
    $builder = [Text.StringBuilder]::new()
    $complete = $false
    while (-not $complete) {
        $source = [Threading.CancellationTokenSource]::new(15000)
        try {
            $result = $Session.Socket.ReceiveAsync($segment, $source.Token).Result
        } finally {
            $source.Dispose()
        }
        if ($result.MessageType -eq [System.Net.WebSockets.WebSocketMessageType]::Close) { return $null }
        $builder.Append([Text.Encoding]::UTF8.GetString($buffer, 0, $result.Count)) | Out-Null
        $complete = $result.EndOfMessage
    }
    return ($builder.ToString() | ConvertFrom-Json)
}

function Invoke-Cdp {
    param($Session, [string]$Method, $Parameters = @{})

    $Session.Id++
    $message = @{ id = $Session.Id; method = $Method; params = $Parameters } | ConvertTo-Json -Depth 10 -Compress
    $bytes = [Text.Encoding]::UTF8.GetBytes($message)
    $Session.Socket.SendAsync(
        [ArraySegment[byte]]::new($bytes),
        [System.Net.WebSockets.WebSocketMessageType]::Text, $true,
        [Threading.CancellationToken]::None).Wait(10000) | Out-Null

    # Nothing here enables an event domain, so the next frame is the answer; a late one to an earlier call is skipped
    # rather than taken for this one's.
    while ($true) {
        $frame = Receive-CdpFrame $Session
        if (-not $frame) { continue }
        if ($frame.PSObject.Properties.Name -contains 'id' -and $frame.id -eq $Session.Id) { return $frame }
    }
}

# A browser of its own, headless and on a throwaway profile, so a capture can neither touch the operator's browser nor
# be affected by it. One device pixel per CSS pixel, so a row of the file is a row of what the page drew.
function Start-HeadlessBrowser {
    param([string]$Browser, [int]$Width, [int]$Height)

    $profile = Join-Path ([IO.Path]::GetTempPath()) ("pool-rim-$([guid]::NewGuid().ToString('n'))")
    $process = Start-Process -FilePath $Browser -PassThru -WindowStyle Hidden -ArgumentList @(
        '--headless=new', '--disable-gpu', '--hide-scrollbars', '--no-first-run', '--no-default-browser-check',
        '--remote-debugging-port=0', "--user-data-dir=$profile", 'about:blank')
    $script:Started.Add($process) | Out-Null
    $script:TempScripts.Add($profile) | Out-Null

    $portFile = Join-Path $profile 'DevToolsActivePort'
    $deadline = (Get-Date).AddSeconds(25)
    while ((Get-Date) -lt $deadline -and -not (Test-Path $portFile)) { Start-Sleep -Milliseconds 200 }
    if (-not (Test-Path $portFile)) { throw "the headless browser never opened a debugging port ($profile)" }

    $port = [int](Get-Content $portFile)[0]
    $target = Invoke-RestMethod -Method Put -Uri "http://127.0.0.1:$port/json/new?about:blank" -TimeoutSec 10
    $socket = [System.Net.WebSockets.ClientWebSocket]::new()
    $socket.ConnectAsync([Uri]$target.webSocketDebuggerUrl, [Threading.CancellationToken]::None).Wait(10000) | Out-Null

    $session = [pscustomobject]@{ Process = $process; Socket = $socket; Id = 0 }
    Invoke-Cdp $session 'Emulation.setDeviceMetricsOverride' @{
        width = $Width; height = $Height; deviceScaleFactor = 1; mobile = $false } | Out-Null
    return $session
}

function Stop-HeadlessBrowser($Session) {
    if (-not $Session) { return }
    try { $Session.Socket.Dispose() } catch { }
    Stop-ProcessQuietly $Session.Process
}

# Waits until the page itself says it has drawn the style under test, from the two variables it sets when a frame
# arrives: --ui-scale is the scale it settled on, --skew the lean. Returns $null once both match, otherwise what the
# page was still showing, so a capture of the wrong style is reported as the stale draw it is rather than as a rim.
function Wait-PageStyle {
    param($Session, [double]$Scale, [int]$Skew, [int]$TimeoutSeconds = 20)

    $expression = "JSON.stringify({ scale: parseFloat(getComputedStyle(document.documentElement)" +
        ".getPropertyValue('--ui-scale')), skew: getComputedStyle(document.documentElement)" +
        ".getPropertyValue('--skew').trim() })"
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    $seen = 'nothing at all'
    while ((Get-Date) -lt $deadline) {
        $answer = Invoke-Cdp $Session 'Runtime.evaluate' @{ expression = $expression; returnByValue = $true }
        $raw = $answer.result.result.value
        if ($raw) {
            $seen = $raw
            $page = $raw | ConvertFrom-Json
            if ([Math]::Abs([double]$page.scale - $Scale) -lt 0.001 -and $page.skew -eq "${Skew}deg") {
                return $null
            }
        }
        Start-Sleep -Milliseconds 250
    }
    return $seen
}

function Save-PageShot {
    param($Session, [string]$Path)

    $answer = Invoke-Cdp $Session 'Page.captureScreenshot' @{ format = 'png' }
    if (-not $answer.result.data) { throw 'the browser returned no screenshot' }
    [IO.File]::WriteAllBytes($Path, [Convert]::FromBase64String($answer.result.data))
    $script:TempScripts.Add($Path) | Out-Null
    return $Path
}

function Get-Luminance($Pixel) {
    return 0.299 * $Pixel.R + 0.587 * $Pixel.G + 0.114 * $Pixel.B
}

# A payload colour (`#rrggbb`) as a pixel, so the page's own accent can be compared against one.
function ConvertTo-Colour([string]$Hex) {
    return [System.Drawing.Color]::FromArgb(
        [Convert]::ToInt32($Hex.Substring(1, 2), 16),
        [Convert]::ToInt32($Hex.Substring(3, 2), 16),
        [Convert]::ToInt32($Hex.Substring(5, 2), 16))
}

# Whether a pixel is a given colour, within what antialiasing and a blend of the line laid over it shift around.
function Test-Colour($Pixel, $Colour, [int]$Tolerance = 24) {
    $away = @(
        [Math]::Abs($Pixel.R - $Colour.R),
        [Math]::Abs($Pixel.G - $Colour.G),
        [Math]::Abs($Pixel.B - $Colour.B)
    )
    return -not ($away | Where-Object { $_ -gt $Tolerance })
}

# The bar's own span: the widest row that is bar rather than page. Luminance rather than one channel, because the
# shooter's ring runs cyan around the ends, where its red channel reads as black. The scan reaches past the 168 px bar
# at 200%, and the page above the bar is brighter than 200 so the drop shadow is not counted as bar.
function Get-BarSpan($Bitmap) {
    $widest = 0; $left = 0; $right = 0
    for ($row = 0; $row -lt [Math]::Min($Bitmap.Height, 220); $row++) {
        $first = -1; $last = -1
        for ($x = 0; $x -lt $Bitmap.Width; $x++) {
            if ((Get-Luminance $Bitmap.GetPixel($x, $row)) -lt 200) {
                if ($first -lt 0) { $first = $x }
                $last = $x
            }
        }
        if ($first -ge 0 -and ($last - $first + 1) -gt $widest) {
            $widest = $last - $first + 1; $left = $first; $right = $last
        }
    }
    if ($widest -eq 0) { throw 'no bar in the capture' }
    return [pscustomobject]@{ Left = $left; Right = $right; Width = $widest }
}

# Down one column: the bar's top edge is the first row that falls away from the page, and the rim is that row. What the
# rim is read against is the darkest row a few rows further down, which is past the line at any scale and past the 3px
# accent band the shooting half is ringed with, so it is the bar's own colour rather than whichever surface happens to
# sit one pixel under the line - where the ring begins, that is the ring, and it is brighter than the rim over the fill
# beside it. Luminance, not one channel: the default accent is cyan, whose red is 0, so a red reading calls the rim over
# it darker than the bar it is drawn on.
function Get-RimColumn($Bitmap, [int]$Column, $Ring) {
    $edge = -1
    for ($y = 8; $y -lt [Math]::Min($Bitmap.Height - 4, 80); $y++) {
        $drop = (Get-Luminance $Bitmap.GetPixel($Column, $y - 1)) - (Get-Luminance $Bitmap.GetPixel($Column, $y))
        if ($drop -gt 40) { $edge = $y; break }
    }
    if ($edge -lt 0) { return $null }

    $base = 255
    for ($y = $edge + 2; $y -le [Math]::Min($Bitmap.Height - 1, $edge + 10); $y++) {
        $base = [Math]::Min($base, (Get-Luminance $Bitmap.GetPixel($Column, $y)))
    }

    # The shooting half's ring runs to the bar's top edge, so where the ring turns — at a cap's straight side — the
    # stroke itself lies under the rim rather than a fill. 25% white over a saturated accent is not the lift a dark fill
    # gives, and the darkest row below is the accent itself, so those columns are marked and left out of the lift. Read a
    # little below the ring's band — 3px at 100%, 6px at 200% — or the band, which runs the length of the half, would be
    # taken for the stroke; and read it as the payload's accent, which is the colour the page draws that border with,
    # rather than by a hue guessed here.
    $first = Test-Colour $Bitmap.GetPixel($Column, [Math]::Min($Bitmap.Height - 1, $edge + 10)) $Ring
    $second = Test-Colour $Bitmap.GetPixel($Column, [Math]::Min($Bitmap.Height - 1, $edge + 14)) $Ring

    return [pscustomobject]@{
        X = $Column
        Edge = $edge
        Rim = [int](Get-Luminance $Bitmap.GetPixel($Column, [Math]::Min($Bitmap.Height - 1, $edge)))
        Base = [int]$base
        OnRing = ($first -and $second)
    }
}

# One capture of the page as the style asks for it: the bar's width, and the rim read down every column of it rather
# than a handful, so a gap anywhere along the line shows up as a column with no lift instead of falling between two
# samples. The rounded ends are left out by their own edge - a column is on the flat top when the bar starts on the same
# row it starts on anywhere else, and on the curve it starts lower, where the rim runs round the end rather than along it.
function Show-Rim {
    param([string]$Browser, [string]$Url, [int]$Width, [int]$Height, [int]$Scale, [int]$Skew, [string]$Tag, $Ring)

    $session = Start-HeadlessBrowser $Browser $Width $Height
    try {
        Invoke-Cdp $session 'Page.navigate' @{ url = $Url } | Out-Null
        $stale = Wait-PageStyle $session ($Scale / 100) $Skew
        if ($stale) { Write-Host "  ..  ${Tag}: the page was still showing $stale" }
        Assert-That ($null -eq $stale) "the page drew ${Scale}% and ${Skew}deg"

        $png = Save-PageShot $session (Join-Path ([IO.Path]::GetTempPath()) "pool-rim-$Tag.png")
        $bitmap = [System.Drawing.Bitmap]::FromFile($png)
        try {
            $span = Get-BarSpan $bitmap
            $columns = @(foreach ($x in $span.Left..$span.Right) {
                $column = Get-RimColumn $bitmap $x $Ring
                if ($column) { $column }
            })
            $top = ($columns | Measure-Object -Property Edge -Minimum).Minimum
            $flat = @($columns | Where-Object { $_.Edge -eq $top })
            if ($flat.Count -eq 0) { throw "${Tag}: no column has a top edge, so there is no bar in the capture" }
            # The weakest column is reported with its x: it is always a place where the rim is over something other than a
            # flat fill or the band - an end cap's flag, or the edge where the band meets a half - so its lift is the
            # smallest on the bar. A line that is missing reads 0 wherever it is missing.
            # The columns the ring itself runs under the rim are not judged for lift (see Get-RimColumn); they are
            # counted, so the weakest reading is still one of the columns it can be about, and the count is reported.
            $judged = @($flat | Where-Object { -not $_.OnRing })
            $exempt = $flat.Count - $judged.Count
            if ($judged.Count -eq 0) { throw "${Tag}: the ring covers every column's top, so no rim is left to read" }
            $worst = $judged | Sort-Object { $_.Rim - $_.Base } | Select-Object -First 1
            $weakest = $worst.Rim - $worst.Base

            # The middle column is taken as the band, which is the one place the rim can be read as a number: over black
            # it is its whole 0.25 and nothing else. That holds because the two halves are the same width on the screen
            # this runs from, so it is asserted rather than assumed - a screen with uneven halves fails here by name
            # instead of reading a fill as the band and quietly getting a different number.
            $band = $flat[[int]($flat.Count / 2)]
            $middle = ($span.Left + $span.Right) / 2
            Assert-That ([Math]::Abs($band.X - $middle) -le 2) "${Tag}: the middle of the bar is the band (x=$($band.X) of a bar centred on $middle), so its rim is the line's own brightness"
            Assert-That ($band.Base -le 10) "${Tag}: the band is black under that rim ($($band.Base) of 255)"

            Write-Host ("  ..  {0}: bar {1} px wide, {2} columns on its flat top ({3} of them under the ring), band at x={4} reads {5} of 255, weakest lift {6} at x={7}" -f
                $Tag, $span.Width, $flat.Count, $exempt, $band.X, $band.Rim, $weakest, $worst.X)
            return [pscustomobject]@{ Width = $span.Width; Flat = $flat; Band = $band; Weakest = $weakest }
        } finally {
            $bitmap.Dispose()
        }
    } finally {
        Stop-HeadlessBrowser $session
    }
}

function Invoke-RimLook {
    Write-Step 'rim-look'

    $browser = Get-BrowserExe
    if (-not $browser) {
        throw 'no Edge on this machine, and the rim is only observable as painted pixels'
    }

    $controller = Start-Controller $Exe
    Wait-ControllerWindow $controller.Id | Out-Null
    Assert-That ($null -ne (Wait-State)) 'the overlay serves'
    $url = "$BaseUrl/overlay/scoreboard"

    # The style lives on the LOOK window now, so the sliders behind it have to be opened before any of them can be set
    # — and opened the way the operator opens them, which is also the only way this has ever worked for a modal one.
    $look = Open-LookWindow $controller.Id
    Assert-That ($null -ne $look) 'LOOK opens on the setup screen'

    # Every reading below is arithmetic on this light and this band rather than a preference: at 180 degrees the rim is
    # one edge carrying all of its 0.25, which is 64 of 255 over black and half that at 50% scale, and the band it is
    # read over has to be black or it adds its own brightness to the line. Both are named here, so a changed default
    # arrives as the default that changed rather than as a strange pixel count.
    $state = Set-Style $controller.Id 100 0
    Assert-That ($state.style.gradientAngleDegrees -eq 180) "Light Angle is 180 degrees, so the top edge carries the rim's whole 0.25 (got $($state.style.gradientAngleDegrees))"
    Assert-That ($state.colors.centerBackground -eq '#000000') "the centre band is black, so the row under the rim is the rim alone (got $($state.colors.centerBackground))"

    # The ring is the shooting side's accent, and the payload is what carries it, so this is the colour that tells a
    # column the ring runs under from one carrying a fill — no hue is guessed here, and another theme's accent reads.
    $ring = ConvertTo-Colour $(if ($state.homeIsCurrentShooter) { $state.colors.homeAccent } else { $state.colors.awayAccent })

    # The bar's width is what proves a capture is of the style asked for rather than the default it draws before the
    # stream's first frame: read once upright, then every other capture has to be that width times its factor.
    $upright = Show-Rim $browser $url 780 420 100 0 'upright' $ring
    Assert-That ($upright.Width -gt 500 -and $upright.Width -lt 760) "the bar drew at its own width ($($upright.Width) px)"
    Assert-That ($upright.Flat.Count -ge $upright.Width * 0.8) "the flat top is nearly the whole bar, so reading it reads the bar ($($upright.Flat.Count) of $($upright.Width) columns)"
    Assert-That ($upright.Band.Rim -ge 45) "the rim is a bright line over the band ($($upright.Band.Rim) of 255)"
    Assert-That ($upright.Weakest -ge 15) "the rim runs along every column of the bar, ends and fills included (weakest lift $($upright.Weakest) of 255)"

    # Nothing is asserted about how many columns the ring covers: the lift already fails on any column that lost its rim,
    # and a ring bowed inward over the fill still puts a stroke or two under the rim on its way round, so the count
    # distinguishes nothing. The corner is the sheet's own guard's business
    # (`TheShootersRingIsSquareWhereTheCapIsTheEndOfTheBar`); the count is printed with each reading instead.

    Set-Style $controller.Id 50 0 | Out-Null
    $half = Show-Rim $browser $url 780 420 50 0 'half' $ring
    $expectedHalf = [int]($upright.Width / 2)
    Assert-That ([Math]::Abs($half.Width - $expectedHalf) -le 15) "the bar drew at half width ($($half.Width) px, expected $expectedHalf)"
    Assert-That ($half.Band.Rim -ge 20) "the rim survives the half scale ($($half.Band.Rim) of 255)"
    Assert-That ($half.Weakest -ge 8) "it survives it along every column too (weakest lift $($half.Weakest) of 255)"

    # 200% needs a source wide enough to hold twice the bar, or the page's own fit rule scales it back down and the
    # capture would be of what the source could hold rather than of 200%.
    Set-Style $controller.Id 200 0 | Out-Null
    $double = Show-Rim $browser $url 1600 600 200 0 'double' $ring
    $expectedDouble = $upright.Width * 2
    Assert-That ([Math]::Abs($double.Width - $expectedDouble) -le 10) "the bar drew at double width ($($double.Width) px, expected $expectedDouble)"
    Assert-That ($double.Band.Rim -ge 45) "the rim is drawn at double scale too ($($double.Band.Rim) of 255)"
    Assert-That ($double.Weakest -ge 15) "and along every column at that scale (weakest lift $($double.Weakest) of 255)"

    Set-Style $controller.Id 100 12 | Out-Null
    Assert-That (Close-AppWindow $look 'PoolScoreboard Look') 'the LOOK window closes again'
    $leaning = Show-Rim $browser $url 780 420 100 12 'leaning' $ring
    Assert-That ([Math]::Abs($leaning.Width - $upright.Width) -le 10) "the leaning bar is the same width ($($leaning.Width) px)"

    # The lean shears the bar sideways, so a column's content moves by the seam and the two captures cannot be compared
    # one column for one. What can be, and is, is that no column lost its rim to the lean and that the band still reads
    # the same over it: the line is the bar's, not something each rasterisation redraws slightly differently.
    Assert-That ($leaning.Weakest -ge 15) "the lean leaves a rim on every column (weakest lift $($leaning.Weakest) of 255)"
    Assert-That ([Math]::Abs($leaning.Band.Rim - $upright.Band.Rim) -le 12) "and the same line over the band ($($upright.Band.Rim) upright, $($leaning.Band.Rim) leaning)"
}

function Invoke-CrashResume {
    Write-Step 'crash-resume'
    Remove-Item $MatchPath -ErrorAction SilentlyContinue

    $controller = Start-Controller $Exe
    $state = Wait-State
    Assert-That ($null -ne $state) 'the overlay answers on 127.0.0.1'
    Assert-That (-not $state.isGameActive) 'a launch with no saved match opens at setup'

    Assert-That (Invoke-WindowButton $controller.Id 'START MATCH') 'START MATCH is on the setup screen'
    Start-Sleep -Milliseconds 500
    Invoke-Control 'score/home/add'
    Invoke-Control 'score/home/add'
    Invoke-Control 'score/away/add'
    Start-Sleep -Milliseconds 1500

    Assert-That (Test-Path $MatchPath) 'the debounced save wrote match.json'
    $saved = Get-Content $MatchPath -Raw | ConvertFrom-Json
    Assert-That ($saved.homeScore -eq 2 -and $saved.awayScore -eq 1) "the snapshot holds 2-1 (got $($saved.homeScore)-$($saved.awayScore))"

    # A forced kill, not a close: this is the crash, and it skips OnExit entirely.
    Stop-ProcessQuietly $controller
    Assert-That (Wait-PortFree 20) 'the killed process released the port'
    Assert-That (Test-Path $MatchPath) 'match.json survived the crash'

    $relaunched = Start-Controller $Exe
    $resumed = Wait-State
    Assert-That ($null -ne $resumed) 'the relaunched Controller serves the overlay'
    Assert-That ($resumed.isGameActive) 'the relaunch is mid-match, not at setup'
    Assert-That ($resumed.home.score -eq 2 -and $resumed.away.score -eq 1) "the scores came back (got $($resumed.home.score)-$($resumed.away.score))"
    Assert-That (Test-Path $MatchPath) 'the resume did not delete the file it was reading'

    Invoke-Control 'match/reset'
    Start-Sleep -Milliseconds 1500
    Assert-That (-not (Test-Path $MatchPath)) 'RESET MATCH deletes the snapshot'
}

function Invoke-BannerRetry {
    Write-Step 'banner-retry'
    Assert-That ((Get-PortOwnerPid) -eq 0) "port $Port is free before the scenario starts"

    $blocker = Start-ForeignHolder $Port
    Assert-That (Wait-PortOwner $blocker.Id 20) "a foreign process ($($blocker.Id)) took port $Port"

    $controller = Start-Controller $Exe
    Wait-ControllerWindow $controller.Id | Out-Null
    $banner = Wait-WindowText $controller.Id 'overlay is off|could not start'
    Assert-That ($null -ne $banner) 'the window says the overlay is off'
    Assert-That ($banner -match "$Port") 'the banner names the port'
    Assert-That (Test-WindowButton $controller.Id 'Retry') 'the banner offers Retry'
    Assert-That ($banner -notmatch 'Close that Controller window') 'it does not tell the operator to close a window that is not ours'
    Assert-That (Wait-OverlayDown) 'nothing is serving the overlay while the port is taken'

    Stop-ProcessQuietly $blocker
    Assert-That (Wait-PortFree 20) 'the port was released'

    Assert-That (Invoke-WindowButton $controller.Id 'Retry') 'Retry was pressed'
    $state = Wait-State
    Assert-That ($null -ne $state) 'the overlay serves after Retry'

    $deadline = (Get-Date).AddSeconds(15)
    while ((Get-Date) -lt $deadline -and (Test-WindowButton $controller.Id 'Retry')) { Start-Sleep -Milliseconds 300 }
    Assert-That (-not (Test-WindowButton $controller.Id 'Retry')) 'the banner and its Retry are gone'
}

function Invoke-PortChange {
    Write-Step 'port-change'
    $target = if ($SecondPort -ne 0) { $SecondPort } else { $Port + 7 }
    Assert-That ((Get-PortOwnerPid) -eq 0) "port $Port is free before the scenario starts"
    Assert-That ((Get-PortOwnerPid $target) -eq 0) "port $target is free before the scenario starts"

    # The runner removed settings.json for this scenario, so the app opens on the default and the field has a
    # default to move away from rather than whatever the previous scenario left saved.
    $controller = Start-Controller $Exe
    Wait-ControllerWindow $controller.Id | Out-Null
    Assert-That ($null -ne (Wait-State)) "the overlay serves on the default $Port"

    $field = Get-OverlayPortField $controller.Id
    Assert-That ($null -ne $field) 'the OVERLAY PORT field is in the top bar'
    $shown = $field.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
    Assert-That ($shown -eq "$Port") "the field shows $Port (got '$shown')"

    Assert-That (Set-OverlayPort $controller.Id $target) 'the field took the new port'
    Assert-That ($null -ne (Wait-State 25 $target)) "the overlay moved to $target without a restart"
    Assert-That (Wait-OverlayDown 15 $Port) "$Port stopped answering"
    Assert-That (Wait-SavedOverlayPort $target) "settings.json records overlayPort $target"

    Stop-ProcessQuietly $controller
    $controller.WaitForExit(10000) | Out-Null
    Assert-That (Wait-PortFree 20) 'the moved process released its port'

    $relaunched = Start-Controller $Exe
    Wait-ControllerWindow $relaunched.Id | Out-Null
    Assert-That ($null -ne (Wait-State 25 $target)) "a relaunch comes back on the saved $target"

    # The only check that reads the Help page on screen. Every URL there is built from the port the app is
    # serving on, so a page still hard-coding the default would show it here.
    $help = Open-HelpWindow $relaunched.Id
    Assert-That ($null -ne $help) 'the Help window opened'
    Assert-That (Invoke-NamedElement $help 'OBS Studio Setup') 'the OBS Studio Setup page was opened'
    Start-Sleep -Milliseconds 800
    $helpText = Get-ElementText $help
    Assert-That ($helpText -match "(?<!\d)$target/overlay/scoreboard") "Help lists the scoreboard overlay on $target"
    Assert-That ($helpText -notmatch "(?<!\d)$Port(?!\d)") "Help shows nothing on the old $Port"
    foreach ($line in ($helpText -split ' \| ' | Where-Object { $_ -match 'overlay/(scoreboard|cueball)' })) {
        Write-Host "  ..  Help shows $($line.Trim())"
    }
    Assert-That (Close-HelpWindow $help) 'the Help window closed'

    Stop-ProcessQuietly $relaunched
    $relaunched.WaitForExit(10000) | Out-Null
    Assert-That (Wait-PortFree 20) 'the relaunched process released its port'

    # A foreign listener on the port that is now configured, not on the default.
    $holder = Start-ForeignHolder $target
    Assert-That (Wait-PortOwner $holder.Id 20 $target) "a foreign process ($($holder.Id)) took port $target"
    $controller = Start-Controller $Exe
    Wait-ControllerWindow $controller.Id | Out-Null
    $banner = Wait-WindowText $controller.Id 'overlay is off|could not start'
    Assert-That ($null -ne $banner) 'the window says the overlay is off'
    Assert-That ($banner -match "(?<!\d)$target(?!\d)") "the banner names the configured port $target"
    Assert-That ($banner -notmatch "(?<!\d)$Port(?!\d)") "the banner does not name the default $Port"

    Stop-ProcessQuietly $holder
    Assert-That (Wait-PortFree 20 $target) 'the configured port was released'
    Assert-That (Invoke-WindowButton $controller.Id 'Retry') 'Retry was pressed'
    Assert-That ($null -ne (Wait-State 25 $target)) "the overlay serves on $target after Retry"
}

# Another site's page cannot score a point, checked over the socket rather than in TestHost: the headers a browser
# really sends, the cue-ball POSTs, and the clock a refused start would have left running behind the score bar. The
# ball toggle is the observable because it is the one write that changes something the state payload carries.
function Invoke-CrossSite {
    Write-Step 'cross-site'

    $controller = Start-Controller $Exe
    Wait-ControllerWindow $controller.Id | Out-Null
    Assert-That ($null -ne (Wait-State)) 'the overlay answers on 127.0.0.1'

    # The ball routes are gated on a running match, so a toggle at setup would be a 200 that changed nothing and every
    # assertion below would pass over an app that never looked at the headers.
    Assert-That (Invoke-WindowButton $controller.Id 'START MATCH') 'START MATCH is on the setup screen'
    Start-Sleep -Milliseconds 700
    Assert-That (-not (Test-BallPocketed 7)) 'ball 7 starts on the table'

    $foreign = @{ 'Sec-Fetch-Site' = 'cross-site'; Origin = 'http://attacker.example' }

    # Five shapes of request a page on another site can make, each of which is all a browser needs to fire a GET: the
    # image tag is the one that needs no permission and no response, which is why the refusal has to be the status and
    # the ball staying put rather than anything the page could notice.
    $refusals = @(
        @{ What = 'an image request from another site'
           Headers = @{ 'Sec-Fetch-Site' = 'cross-site'; 'Sec-Fetch-Mode' = 'no-cors'
                        'Sec-Fetch-Dest' = 'image'; Origin = 'http://attacker.example' } },
        @{ What = 'a page on another localhost port'
           Headers = @{ 'Sec-Fetch-Site' = 'same-site'; Origin = 'http://localhost:3000' } },
        @{ What = 'a browser with only a foreign Origin'
           Headers = @{ Origin = 'http://attacker.example' } },
        @{ What = 'a rebinding page naming its own host in Origin'
           Headers = @{ Origin = 'http://rebind.attacker.example' } },
        @{ What = 'a sandboxed frame whose Origin is null'
           Headers = @{ Origin = 'null' } }
    )

    $last = $null
    foreach ($case in $refusals) {
        $last = Invoke-Probe '/api/control/balls/7/toggle' $case.Headers
        Assert-That ($last.Status -eq 403) "ball 7 is refused for $($case.What) ($($last.Status))"
    }

    Assert-That (-not (Test-BallPocketed 7)) 'none of those five requests scored the point it asked for'
    Assert-That ($last.Body -match 'another site') 'the refusal says why it was refused'

    # The clients the API is for: the Stream Deck's Website action sends no Origin and no Sec-Fetch-*, the app's own
    # pages say same-origin, a typed address says none, and an older browser is judged by its loopback Origin.
    $allowed = @(
        @{ What = 'a headerless Stream Deck button'; Headers = @{}; Ball = 11 },
        @{ What = "the app's own page"; Headers = @{ 'Sec-Fetch-Site' = 'same-origin' }; Ball = 12 },
        @{ What = 'a typed address'; Headers = @{ 'Sec-Fetch-Site' = 'none' }; Ball = 13 },
        @{ What = 'an older browser on loopback'; Headers = @{ Origin = "http://localhost:$Port" }; Ball = 14 }
    )

    foreach ($case in $allowed) {
        $probe = Invoke-Probe "/api/control/balls/$($case.Ball)/toggle" $case.Headers
        Assert-That ($probe.Status -eq 200) "a ball toggle is allowed for $($case.What) ($($probe.Status))"
        Assert-That (Test-BallPocketed $case.Ball) "and ball $($case.Ball) is pocketed by it"
    }

    # Reads are deliberately unguarded: no CORS header exposes the body to a foreign page, and the score is on the
    # stream already, so a 403 here would only break the pages this app serves.
    $read = Invoke-Probe '/overlay/api/scoreboard/state' $foreign
    Assert-That ($read.Status -eq 200) 'a cross-site read is still answered'
    $page = Invoke-Probe '/overlay/scoreboard' $foreign
    Assert-That ($page.Status -eq 200 -and $page.Body -match '<html') 'and so is the scoreboard page OBS loads'

    # The two POSTs on the cue-ball page are guarded by their verb rather than their path - the refused contact is the
    # one that leaves the dot where it was, and the clear refused after an accepted contact proves it did not remove it.
    $contact = Invoke-Probe '/overlay/api/cueball/contact' $foreign 'POST' '{"x":0.5,"y":0.5}'
    Assert-That ($contact.Status -eq 403) "a cross-site cue-ball POST is refused ($($contact.Status))"

    $sent = Invoke-Probe '/overlay/api/cueball/contact' @{} 'POST' '{"x":0.5,"y":0.5}'
    Assert-That ($sent.Status -eq 200) 'the same POST from a program on this machine is allowed'
    $cue = Invoke-RestMethod -Uri "$BaseUrl/overlay/api/cueball/state" -TimeoutSec 5
    Assert-That ($cue.x -eq 0.5) "and the cue ball takes the contact (x=$($cue.x))"

    $cleared = Invoke-Probe '/overlay/api/cueball/clear' $foreign 'POST'
    Assert-That ($cleared.Status -eq 403) 'a cross-site clear is refused too'
    $cue = Invoke-RestMethod -Uri "$BaseUrl/overlay/api/cueball/state" -TimeoutSec 5
    Assert-That ($cue.x -eq 0.5) 'so the contact the refused clear asked to remove is still there'

    $cleared = Invoke-Probe '/overlay/api/cueball/clear' @{} 'POST'
    Assert-That ($cleared.Status -eq 200) 'the clear works for a program on this machine'

    # A started clock keeps counting behind a score bar nobody is watching, so a refusal that still started one would be
    # the fault this guard is for, wearing a 403.
    $clock = Invoke-Probe '/api/control/shotclock/start' $foreign
    Assert-That ($clock.Status -eq 403) 'a cross-site shot-clock start is refused'
    $state = Wait-State 5
    Assert-That ($null -eq $state.shotClockEndsAt) 'and no clock is counting behind the refusal'
}

# The auto-file win end to end, which no unit test reaches: the state change that brings the winner writes
# history.json from the window's own screen, the live view then owes the operator a line rather than a button, and
# RESET MATCH has to leave the file alone. It runs on a throwaway %APPDATA% for two reasons - a run must not add a
# match to the operator's history, and a seeded settings.json is the only way to put names and Race-To 2 on a setup
# screen whose name boxes carry no AutomationId to type into.
function Invoke-AutoFile {
    Write-Step 'auto-file'

    $sandbox = Join-Path ([IO.Path]::GetTempPath()) ("pool-appdata-$([guid]::NewGuid().ToString('n'))")
    $pool = Join-Path $sandbox 'PoolScoreboard'
    New-Item -ItemType Directory -Force -Path $pool | Out-Null
    $script:TempScripts.Add($sandbox) | Out-Null

    $sandboxHistory = Join-Path $pool 'history.json'
    $seed = @{
        version = 1
        profile = @{
            homePlayer = @{ name = 'Alice'; teamName = ''; raceToTarget = 2 }
            awayPlayer = @{ name = 'Bob'; teamName = ''; raceToTarget = 2 }
            overlayPort = $Port
        }
    } | ConvertTo-Json -Depth 6
    [IO.File]::WriteAllText((Join-Path $pool 'settings.json'), $seed)

    # The operator's own files are the control. The runner has already removed settings.json here, so a child that
    # ignored APPDATA would put it back; history.json is never removed, so its hash says the same thing.
    $realHistory = Join-Path $AppData 'history.json'
    $realHistoryBefore = if (Test-Path $realHistory) { (Get-FileHash $realHistory -Algorithm MD5).Hash } else { 'absent' }

    $controller = Start-ControllerOn $Exe $sandbox
    Wait-ControllerWindow $controller.Id | Out-Null
    Assert-That ($null -ne (Wait-State)) 'the overlay serves'

    # The setup screen's name boxes are TextBoxes, and UI Automation reports a TextBox's value through its value
    # pattern rather than its name, so the seeded names are read where they are drawn as text: the live view.
    Assert-That (Invoke-WindowButton $controller.Id 'START MATCH') 'START MATCH is on the setup screen'
    $live = Wait-WindowText $controller.Id 'Alice'
    Assert-That ($null -ne $live -and $live -match 'Bob') 'the seeded profile put Alice and Bob on the live view'
    Assert-That (-not (Test-WindowButton $controller.Id 'SAVE TO HISTORY')) 'no save button is offered mid-match'
    Start-Sleep -Milliseconds 700

    Invoke-Control 'score/home/add'
    Invoke-Control 'score/home/add'
    Assert-That ($null -ne (Wait-WindowText $controller.Id 'Saved to history')) 'the win says "Saved to history" with no button pressed'
    Assert-That (-not (Test-WindowButton $controller.Id 'SAVE TO HISTORY')) 'no SAVE TO HISTORY is offered, because the win filed itself'

    Assert-That (Test-Path $sandboxHistory) 'history.json exists in the temp folder'
    $archive = Get-Content $sandboxHistory -Raw | ConvertFrom-Json
    Assert-That ($archive.fileVersion -eq 1 -and @($archive.matches).Count -eq 1) "the archive holds one match (version $($archive.fileVersion), $(@($archive.matches).Count) records)"
    $record = @($archive.matches)[0]
    Assert-That ($record.homeName -eq 'Alice' -and $record.awayName -eq 'Bob') "the record names Alice and Bob (got '$($record.homeName)' and '$($record.awayName)')"
    Assert-That ($record.homeScore -eq 2 -and $record.awayScore -eq 0 -and $record.homeWon) "and it is Alice's 2-0 win (got $($record.homeScore)-$($record.awayScore), homeWon $($record.homeWon))"

    $savedHash = (Get-FileHash $sandboxHistory -Algorithm MD5).Hash
    $history = Open-ButtonWindow $controller.Id 'History' 'PoolScoreboard Match History'
    Assert-That ($null -ne $history) 'the History window opens'
    $rows = Get-ElementText $history
    # The score's dash is read as a character rather than written here: this script is plain ASCII, and the window
    # draws an en dash between the two numbers.
    $dash = [char]0x2013
    Assert-That ($rows -match 'Alice' -and $rows -match 'Bob') 'the list shows the match'
    Assert-That ($rows -match "2\s+$dash\s+0") 'the row reads 2 - 0'
    Assert-That ([regex]::Matches($rows, 'Alice').Count -ge 2) 'the row and its wins chip both name Alice'
    Assert-That (Close-AppWindow $history 'PoolScoreboard Match History') 'the History window closes'

    Assert-That (Invoke-WindowButton $controller.Id 'RESET MATCH') 'RESET MATCH was pressed'
    Start-Sleep -Milliseconds 1500
    Assert-That ((Get-FileHash $sandboxHistory -Algorithm MD5).Hash -eq $savedHash) 'RESET MATCH leaves history.json byte for byte as it was'
    Assert-That ((Get-WindowText $controller.Id) -notmatch 'Saved to history') 'the line goes with the banner'

    $history = Open-ButtonWindow $controller.Id 'History' 'PoolScoreboard Match History'
    Assert-That ($null -ne $history) 'History opens again after the reset'
    Assert-That ((Get-ElementText $history) -match 'Alice') 'and the row is still there'
    Assert-That (Close-AppWindow $history 'PoolScoreboard Match History') 'it closes again'

    $realHistoryAfter = if (Test-Path $realHistory) { (Get-FileHash $realHistory -Algorithm MD5).Hash } else { 'absent' }
    Assert-That ($realHistoryAfter -eq $realHistoryBefore) "the operator's own history.json is untouched ($realHistoryBefore)"
    Assert-That (-not (Test-Path $SettingsPath)) "nothing was written into $AppData"
}

function Invoke-Leftover {
    Write-Step 'leftover'
    Assert-That ((Get-PortOwnerPid) -eq 0) "port $Port is free before the scenario starts"

    $script:Worktree = Join-Path ([IO.Path]::GetTempPath()) ("pool-pre-guard-$([guid]::NewGuid().ToString('n'))")
    $added = Invoke-Native 'git' @('-C', $root, 'worktree', 'add', '--detach', $script:Worktree, $PreGuardCommit)
    if ($added.ExitCode -ne 0) { throw "could not create a worktree at ${PreGuardCommit}: $($added.Output)" }

    $oldProject = Join-Path $script:Worktree 'PoolScoreboard.Controller\PoolScoreboard.Controller.csproj'
    Write-Host "  ..  building the pre-guard Controller ($PreGuardCommit)"
    $built = Invoke-Native 'dotnet' @('build', $oldProject, '--configuration', 'Debug', '--nologo', '-v', 'quiet')
    if ($built.ExitCode -ne 0) { throw "the pre-guard build failed: $($built.Output)" }
    $oldExe = Join-Path $script:Worktree 'PoolScoreboard.Controller\bin\Debug\net8.0-windows\PoolScoreboard.Controller.exe'
    Assert-That (Test-Path $oldExe) 'the pre-guard build produced a Controller'

    $old = Start-Controller $oldExe
    Assert-That (Wait-PortOwner $old.Id 30) "the old Controller ($($old.Id)) holds port $Port"
    Wait-ControllerWindow $old.Id | Out-Null

    $controller = Start-Controller $Exe
    Wait-ControllerWindow $controller.Id | Out-Null
    $banner = Wait-WindowText $controller.Id 'overlay is off|could not start'
    Assert-That ($null -ne $banner) 'the new Controller reports that it could not start'
    Assert-That ($banner -match "PID $($old.Id)") 'the banner names the process holding the port'
    Assert-That ($banner -match 'Close that Controller window') 'a windowed Controller is left alone, with the advice that closes it'
    $old.Refresh()
    Assert-That (-not $old.HasExited) 'the windowed leftover is still running - somebody could be using it'

    Hide-ProcessWindow $old
    $old.Refresh()
    Assert-That ($old.MainWindowHandle -eq [IntPtr]::Zero) "the leftover's window is gone, so it is now a windowless holder"
    Assert-That (Invoke-WindowButton $controller.Id 'Retry') 'Retry was pressed'
    $state = Wait-State
    Assert-That ($null -ne $state) 'the overlay serves on the port the leftover gave up'
    Assert-That (Wait-PortOwner $controller.Id 15) 'the new Controller owns the port now'

    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline -and -not $old.HasExited) { Start-Sleep -Milliseconds 200; $old.Refresh() }
    Assert-That ($old.HasExited) 'the windowless leftover was closed'
}

# Checked before resolving, so a missing build says what to do instead of throwing from Resolve-Path.
if (-not (Test-Path $Exe)) {
    Write-Host "Controller not found at $Exe. Run 'dotnet build' first, or pass -Exe." -ForegroundColor Red
    exit 1
}
$Exe = (Resolve-Path $Exe).Path

Write-Step "verify-live: $Scenario"
Write-Host "  exe:      $Exe"
Write-Host "  port:     $Port"
Write-Host "  app data: $AppData"

$portOwner = Get-PortOwnerPid
if ($portOwner -ne 0) {
    Write-Host "Port $Port is already in use by pid $portOwner. Close it before running this." -ForegroundColor Red
    exit 1
}

if (Test-Path $AppData) {
    $script:AppDataBackup = Join-Path ([IO.Path]::GetTempPath()) ("pool-appdata-$([guid]::NewGuid().ToString('n'))")
    Copy-Item -Recurse -Force $AppData $script:AppDataBackup
    Write-Host "  backed up %AppData%\PoolScoreboard"
}

$scenarios = if ($Scenario -eq 'all') { @('port-change', 'crash-resume', 'banner-retry', 'leftover', 'rim-look', 'cross-site', 'auto-file') } else { @($Scenario) }

try {
    foreach ($name in $scenarios) {
        try {
            # Every scenario expects a Controller that opens on the port it tests, and port-change leaves 51241
            # saved behind it, so each one starts from no saved profile. The operator's own settings.json is the
            # backup taken above and restored on exit.
            Remove-Item $SettingsPath -ErrorAction SilentlyContinue

            switch ($name) {
                'port-change' { Invoke-PortChange }
                'crash-resume' { Invoke-CrashResume }
                'banner-retry' { Invoke-BannerRetry }
                'leftover' { Invoke-Leftover }
                'rim-look' { Invoke-RimLook }
                'cross-site' { Invoke-CrossSite }
                'auto-file' { Invoke-AutoFile }
            }
        } catch {
            Write-Host "  FAIL  ${name}: $($_.Exception.Message)" -ForegroundColor Red
            $script:Failures.Add("$name - $($_.Exception.Message)") | Out-Null
        } finally {
            Stop-AllStarted
        }
    }
} finally {
    # Every scenario stops what it started in its own finally, so there is nothing left to stop here.
    if ($script:Worktree) {
        # A worktree whose registration is half made (an interrupted add) cannot be removed by git, so fall back to
        # deleting the folder and letting prune drop the stale entry.
        $removed = Invoke-Native 'git' @('-C', $root, 'worktree', 'remove', '--force', $script:Worktree)
        if ($removed.ExitCode -ne 0) {
            Invoke-Native 'git' @('-C', $root, 'worktree', 'unlock', $script:Worktree) | Out-Null
            $removed = Invoke-Native 'git' @('-C', $root, 'worktree', 'remove', '--force', $script:Worktree)
        }
        Remove-Item -Recurse -Force $script:Worktree -ErrorAction SilentlyContinue
        if ($removed.ExitCode -ne 0) { Invoke-Native 'git' @('-C', $root, 'worktree', 'prune') | Out-Null }
    }

    # Retried rather than tried once: a handle can outlive the process by a moment on Windows, and a run that left
    # its temp folders behind would leave the next one reading a seed or a history nobody wrote.
    foreach ($path in $script:TempScripts) {
        for ($attempt = 0; $attempt -lt 20 -and (Test-Path $path); $attempt++) {
            Remove-Item -Recurse -Force $path -ErrorAction SilentlyContinue
            if (Test-Path $path) { Start-Sleep -Milliseconds 250 }
        }
    }

    if ($script:AppDataBackup) {
        if (Test-Path $AppData) { Remove-Item -Recurse -Force $AppData }
        Copy-Item -Recurse -Force $script:AppDataBackup $AppData
        Remove-Item -Recurse -Force $script:AppDataBackup -ErrorAction SilentlyContinue
        Write-Host '  restored %AppData%\PoolScoreboard'
    }
}

Write-Step 'summary'
if ($script:Failures.Count -eq 0) {
    Write-Host '  all live checks passed' -ForegroundColor Green
    exit 0
}

foreach ($failure in $script:Failures) { Write-Host "  FAILED: $failure" -ForegroundColor Red }
exit 1
