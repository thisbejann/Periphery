<#
Starts, checks and stops the Periphery instance a verification run drives.

  session.ps1 launch <Periphery.exe> [-Background]
                                       stop any running Periphery (remembered), start <exe>, wait until usable
  session.ps1 doctor                   read-only: is the instance this run started the one that's running?
  session.ps1 cleanup                  stop the instance this run started; restart the one launch stopped

Periphery is single-instance (a named mutex), so two can't run side by side. launch keeps the
path of whatever instance it replaced and cleanup relaunches it with --background. State lives in
%TEMP%\periphery-verify\session.json; cleanup deletes it and never touches artifacts/.
#>
param([Parameter(Mandatory)][ValidateSet('launch', 'doctor', 'cleanup')][string]$Command, [string]$Exe, [switch]$Background)
$ErrorActionPreference = 'Stop'

$StateDir = Join-Path $env:TEMP 'periphery-verify'
$StateFile = Join-Path $StateDir 'session.json'
$LogFile = Join-Path $env:LOCALAPPDATA 'Periphery\periphery.log'

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$UIA = [System.Windows.Automation.AutomationElement]
$CT = [System.Windows.Automation.ControlType]
$TreeScope = [System.Windows.Automation.TreeScope]

function Read-State { if (Test-Path $StateFile) { Get-Content $StateFile -Raw | ConvertFrom-Json } }

function Get-Ours($state) {
    if (-not $state) { return $null }
    $p = Get-Process -Id $state.Pid -ErrorAction SilentlyContinue
    if ($p -and $p.Name -eq 'Periphery' -and $p.Path -eq $state.Exe) { $p }
}

# Log lines written at or after $since. Periphery.Diag and mouse-state write to the same log, so
# only "Periphery starting" is attributable to the app itself.
function Get-LogSince([datetime]$since) {
    if (-not (Test-Path $LogFile)) { return @() }
    $at = [datetime]::MinValue
    @(Get-Content $LogFile -Encoding UTF8 | Where-Object {
        $_.Length -ge 23 -and
        [datetime]::TryParseExact($_.Substring(0, 23), 'yyyy-MM-dd HH:mm:ss.fff', $null, 'None', [ref]$at) -and
        $at -ge $since
    })
}

# Device tabs in the visible flyout, or $null if the flyout isn't there.
function Get-Tabs([int]$procId) {
    $cond = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($UIA::ProcessIdProperty, $procId)),
        (New-Object System.Windows.Automation.PropertyCondition($UIA::NameProperty, 'Periphery')))
    $win = $UIA::RootElement.FindFirst($TreeScope::Children, $cond)
    if (-not $win -or $win.Current.IsOffscreen) { return $null }
    # The home view has one card per kind ("Mouse: 75%"); a connected device's card has its name as tooltip.
    $all = @($win.FindAll($TreeScope::Descendants, [System.Windows.Automation.Condition]::TrueCondition))
    if (-not ($all | Where-Object { $_.Current.Name -match '^(Headset|Keyboard|Mouse): ' })) { return $null }
    if ($all | Where-Object { $_.Current.Name -eq 'Looking for devices…' }) { return $null }
    $items = @($all | Where-Object { $_.Current.Name -match '^(Headset|Keyboard|Mouse): ' -and $_.Current.HelpText } | ForEach-Object { $_.Current.HelpText })
    $empty = $all | Where-Object { $_.Current.Name -eq 'No devices yet' } | Select-Object -First 1
    [pscustomobject]@{ Items = $items; Empty = [bool]$empty }
}

switch ($Command) {
    'launch' {
        if (-not $Exe) { throw 'usage: session.ps1 launch <path to Periphery.exe>' }
        $Exe = (Resolve-Path $Exe).Path
        if (Read-State) { throw "A session is already recorded in $StateFile. Run 'session.ps1 cleanup' first." }

        $prior = @(Get-Process Periphery -ErrorAction SilentlyContinue)
        $priorExe = if ($prior) { $prior[0].Path } else { $null }
        foreach ($p in $prior) {
            "stopping existing Periphery pid=$($p.Id) ($($p.Path)); cleanup restarts it"
            Stop-Process -Id $p.Id -Force
            $p.WaitForExit(5000) | Out-Null
        }

        $since = Get-Date
        $proc = if ($Background) { Start-Process -FilePath $Exe -ArgumentList '--background' -PassThru } else { Start-Process -FilePath $Exe -PassThru }
        New-Item -ItemType Directory -Force $StateDir | Out-Null
        [pscustomobject]@{ Pid = $proc.Id; Exe = $Exe; Since = $since.ToString('o'); PriorExe = $priorExe } |
            ConvertTo-Json | Set-Content $StateFile -Encoding UTF8

        # Usable = the flyout is up and has finished its first scan (device tabs, or the empty state).
        $deadline = (Get-Date).AddSeconds(30)
        while ((Get-Date) -lt $deadline) {
            Start-Sleep -Milliseconds 500
            if ($proc.HasExited) { throw "Periphery exited with code $($proc.ExitCode) during startup. See $LogFile" }
            if ($Background) {
                # No flyout to inspect: usable once the app logged its start and the hidden flyout stayed hidden.
                if (Get-LogSince $since | Where-Object { $_ -like '*Periphery starting*' }) {
                    Start-Sleep -Seconds 3
                    if ($null -ne (Get-Tabs $proc.Id)) { throw '--background launch showed the flyout' }
                    "ready: pid=$($proc.Id) exe=$Exe --background (flyout hidden)"
                    return
                }
                continue
            }
            $tabs = Get-Tabs $proc.Id
            if ($tabs -and ($tabs.Items.Count -gt 0 -or $tabs.Empty)) {
                "ready: pid=$($proc.Id) exe=$Exe"
                if ($tabs.Items.Count) { $tabs.Items | ForEach-Object { "  tab: $_" } } else { '  no devices detected' }
                return
            }
        }
        throw "Periphery pid=$($proc.Id) did not show a scanned flyout within 30 s. Run 'session.ps1 doctor'."
    }

    'doctor' {
        $state = Read-State
        $problems = @()
        if (-not $state) { 'FAIL no session recorded; run session.ps1 launch <exe>'; exit 1 }
        "session: pid=$($state.Pid) exe=$($state.Exe) since=$($state.Since)"

        $all = @(Get-Process Periphery -ErrorAction SilentlyContinue)
        $ours = Get-Ours $state
        if (-not $ours) { $problems += "our pid $($state.Pid) is not running $($state.Exe)" }
        foreach ($p in $all | Where-Object { $_.Id -ne $state.Pid }) { $problems += "another Periphery is running: pid=$($p.Id) $($p.Path)" }

        $starts = @(Get-LogSince ([datetime]$state.Since) | Where-Object { $_ -like '*Periphery starting*' })
        if ($starts.Count -gt 1) { $problems += "log shows $($starts.Count) 'Periphery starting' lines since launch: someone else relaunched; redo checks made after $($starts[-1].Substring(0, 23))" }

        $vendor = @(Get-Process | Where-Object { $_.Name -match '^(ATK|MCHOSE)' -and $_.MainWindowHandle -ne 0 })
        foreach ($v in $vendor) { $problems += "vendor UI open: $($v.Name) (pid $($v.Id)); it fights Periphery over the device" }

        if ($ours) {
            $tabs = Get-Tabs $ours.Id
            if ($null -eq $tabs) { 'flyout: hidden (launch the exe again to show it)' }
            else { "flyout: visible, tabs: $(if ($tabs.Items.Count) { $tabs.Items -join ' | ' } else { 'none' })" }
        }

        if ($problems) { $problems | ForEach-Object { "FAIL $_" }; exit 1 }
        'OK instance is ours and worth driving'
    }

    'cleanup' {
        $state = Read-State
        if (-not $state) { 'nothing to clean up'; return }
        $ours = Get-Ours $state
        if ($ours) { Stop-Process -Id $ours.Id -Force; $ours.WaitForExit(5000) | Out-Null; "stopped pid=$($ours.Id)" }
        else { "pid=$($state.Pid) already gone" }
        if ($state.PriorExe -and (Test-Path $state.PriorExe) -and -not (Get-Process Periphery -ErrorAction SilentlyContinue)) {
            $p = Start-Process -FilePath $state.PriorExe -ArgumentList '--background' -PassThru
            "restarted the instance launch replaced: pid=$($p.Id) $($state.PriorExe) --background"
        }
        Remove-Item $StateFile -Force
        'session state removed; evidence under artifacts/verification/ is untouched'
    }
}
