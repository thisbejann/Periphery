<#
Drives the Periphery flyout through UI Automation, plus real mouse input for the tray icon.

  ui.ps1 show                         show the flyout (the app's own ShowFlyout signal) and wait until visible
  ui.ps1 dump                         list every element in the flyout (index, type, name, state)
  ui.ps1 tab <n|name>                 open device n (0-based) or the one whose name or kind matches, and its All settings panel
  ui.ps1 select <label> <item>        pick <item> in the ComboBox that follows the row label <label>
  ui.ps1 toggle <label> [on|off]      flip (or force) the switch that follows <label>
  ui.ps1 slide <label> <value>        set the slider that follows <label>
  ui.ps1 slidetoggle <slider label> <switch label> <value>
                                      set a slider, then flip a switch at once (debounce race check)
  ui.ps1 slideat <index> <value>     same, for the slider at dump index <index> (unlabelled rows, EQ bands)
  ui.ps1 type <label> <text>         type into the TextBox that follows <label>, then commit (Enter)
  ui.ps1 typeat <index> <text>        same, for the element at dump index <index> (e.g. DPI stage boxes)
  ui.ps1 press <index>                select / toggle / invoke the element at dump index <index>
  ui.ps1 invoke <tooltip|name>       press a button or flip a toggle button (e.g. "Close", "Mute microphone")
  ui.ps1 key <keys>                   send keys to the flyout (SendKeys syntax, e.g. "{ESC}", "{TAB}")
  ui.ps1 altf4                        send the flyout what Alt+F4 sends (safely, to its own window)
  ui.ps1 status                   print the device header: name, detail and status/warning line
  ui.ps1 visible                      print "visible" or "hidden"
  ui.ps1 tray left|right              real mouse click on Periphery's notification-area icon
  ui.ps1 menu <item>                  invoke an item of the open tray menu ("Start with Windows", "Exit", ...)
  ui.ps1 clickat <x> <y>             real left click at physical screen coordinates
  ui.ps1 tooltip                      print the tray icon's tooltip text

Row labels are matched exactly against the TextBlock that precedes the control (e.g. "Polling rate").
When the same label appears twice in the flyout, the first one wins; use typeat / dump indexes instead.
#>
param([string]$Command, [string]$A, [string]$B, [string]$C)
$ErrorActionPreference = 'Stop'

if (-not $Command) {
    $usage = (Get-Content -LiteralPath $PSCommandPath -Raw) -replace '(?s)^<#\s*(.*?)#>.*', '$1'
    Write-Output "Usage: ui.ps1 <command> [args]`n`n$usage"
    exit 0
}

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class Native {
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint x, uint y, uint d, IntPtr e);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    public static void Click(int x, int y, bool right) {
        SetCursorPos(x, y);
        System.Threading.Thread.Sleep(60);
        mouse_event(right ? 0x0008u : 0x0002u, 0, 0, 0, IntPtr.Zero);
        mouse_event(right ? 0x0010u : 0x0004u, 0, 0, 0, IntPtr.Zero);
    }
}
'@
[void][Native]::SetProcessDpiAwarenessContext([IntPtr]-4)  # per-monitor v2: UIA rects are physical pixels

$UIA = [System.Windows.Automation.AutomationElement]
$CT = [System.Windows.Automation.ControlType]
$TreeScope = [System.Windows.Automation.TreeScope]

function Get-Flyout {
    $proc = Get-Process Periphery -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $proc) { throw 'Periphery.exe is not running' }
    $cond = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($UIA::ProcessIdProperty, $proc.Id)),
        (New-Object System.Windows.Automation.PropertyCondition($UIA::NameProperty, 'Periphery')))
    $UIA::RootElement.FindFirst($TreeScope::Children, $cond)
}

function Get-All($root) {
    @($root.FindAll($TreeScope::Descendants, [System.Windows.Automation.Condition]::TrueCondition))
}

function Describe($e) {
    # The page redraws a control when the app echoes the change back, which retires this element.
    $c = $e.Current
    if (-not $c.ControlType) { return '(redrawn; dump to see the new state)' }
    $state = ''
    $p = $null
    if ($e.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern, [ref]$p)) { $state = "toggle=$($p.Current.ToggleState)" }
    elseif ($e.TryGetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern, [ref]$p)) { $state = "value=$($p.Current.Value)" }
    elseif ($e.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$p)) { $state = "value='$($p.Current.Value)'" }
    elseif ($e.TryGetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern, [ref]$p)) {
        $sel = $p.Current.GetSelection() | ForEach-Object { $_.Current.Name }
        $state = "selected='$($sel -join ',')'"
    }
    if (-not $c.IsEnabled) { $state += ' disabled' }
    $help = if ($c.HelpText) { " help='$($c.HelpText)'" } else { '' }
    '{0} name=''{1}''{2} {3}' -f $c.ControlType.ProgrammaticName.Replace('ControlType.', ''), $c.Name, $help, $state
}

function Find-AfterLabel($root, [string]$label, [string[]]$types) {
    $all = Get-All $root
    for ($i = 0; $i -lt $all.Count; $i++) {
        if ($all[$i].Current.ControlType -eq $CT::Text -and $all[$i].Current.Name -eq $label) {
            for ($j = $i + 1; $j -lt $all.Count; $j++) {
                $t = $all[$j].Current.ControlType.ProgrammaticName.Replace('ControlType.', '')
                if ($types -contains $t) { return $all[$j] }
            }
        }
    }
    throw "No $($types -join '/') after label '$label'"
}

# A real click at the element's centre. The flyout is a web page: a UIA Invoke or Toggle moves focus out of the
# flyout, which then hides, while a click is what a user does and keeps it open.
function Click-Element($e) {
    # A row scrolled out of a panel still reports a rectangle, under whatever covers that spot, so a click there misses it.
    $scroll = $null
    if ($e.TryGetCurrentPattern([System.Windows.Automation.ScrollItemPattern]::Pattern, [ref]$scroll)) {
        $scroll.ScrollIntoView()
        Start-Sleep -Milliseconds 200
    }
    if ($e.Current.IsOffscreen) { throw "'$($e.Current.Name)' is scrolled out of view" }
    $r = $e.Current.BoundingRectangle
    if ($r.Width -le 0) { throw "'$($e.Current.Name)' is not on screen" }
    [Native]::Click([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2), $false)
    Start-Sleep -Milliseconds 400
}

# Setting a value through a UIA pattern (slider, list, text box) also moves focus out and hides the flyout;
# bring it back so the next command finds it.
function Show-Again {
    $w = Get-Flyout
    if ($w -and -not $w.Current.IsOffscreen) { return }
    $signal = $null
    if ([System.Threading.EventWaitHandle]::TryOpenExisting('Periphery.ShowFlyout', [ref]$signal)) { [void]$signal.Set() }
    Start-Sleep -Milliseconds 500
}

function Commit-Text($e, [string]$text) {
    $e.SetFocus()
    $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($text)
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
    Start-Sleep -Milliseconds 300
    Show-Again
    Describe $e
}

function Find-ShellButton([string]$hostClass, [string]$automationId, [string]$namePattern) {
    $host_ = $UIA::RootElement.FindFirst($TreeScope::Children,
        (New-Object System.Windows.Automation.PropertyCondition($UIA::ClassNameProperty, $hostClass)))
    if (-not $host_) { return }
    $cond = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($UIA::ControlTypeProperty, $CT::Button)),
        (New-Object System.Windows.Automation.PropertyCondition($UIA::AutomationIdProperty, $automationId)))
    $host_.FindAll($TreeScope::Descendants, $cond) | Where-Object { $_.Current.Name -like $namePattern -and -not $_.Current.IsOffscreen } | Select-Object -First 1
}

$Overflow = 'TopLevelWindowForOverflowXamlIsland', 'NotifyItemIcon', 'Periphery*'
# Set when `tray right` opened the hidden-icons flyout, so the `menu` call that follows closes it.
$OverflowMarker = Join-Path $env:TEMP 'periphery-ui-opened-overflow'
$script:OpenedOverflow = $false

function Click-HiddenIconsButton {
    $chevron = Find-ShellButton 'Shell_TrayWnd' 'SystemTrayIcon' '*Hidden Icons*'
    if (-not $chevron) { throw 'No Periphery icon and no "Show Hidden Icons" button in the taskbar. Is the taskbar hidden (full-screen app or auto-hide)?' }
    $r = $chevron.Current.BoundingRectangle
    [Native]::Click([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2), $false)
}

# The hidden-icons flyout's window exists only while it's open.
function Close-Overflow {
    $open = $UIA::RootElement.FindFirst($TreeScope::Children,
        (New-Object System.Windows.Automation.PropertyCondition($UIA::ClassNameProperty, $Overflow[0])))
    if ($open) { Click-HiddenIconsButton; Start-Sleep -Milliseconds 300 }
}

# With an auto-hidden taskbar, a visible Periphery flyout covers the hidden-icons button,
# so close the flyout first and bring it back after.
function Close-OverflowUnderFlyout {
    $visible = { $f = if (Get-Process Periphery -ErrorAction SilentlyContinue) { Get-Flyout }; $f -and -not $f.Current.IsOffscreen }
    $shown = & $visible
    if ($shown) {
        $close = (Get-All (Get-Flyout)) | Where-Object { $_.Current.ControlType -eq $CT::Button -and $_.Current.Name -eq 'Close' } | Select-Object -First 1
        # A click right after the flyout opens can be lost, so click until it's gone.
        for ($i = 0; $i -lt 3 -and (& $visible); $i++) { Click-Element $close }
    }
    Close-Overflow
    if ($shown) { Show-Again }
}

# Taskbar buttons ("Periphery - 1 running window") share the name, so never match on the name alone.
function Find-TrayButton {
    $hit = Find-ShellButton 'Shell_TrayWnd' 'NotifyItemIcon' 'Periphery*'
    if (-not $hit) { $hit = Find-ShellButton @Overflow }
    if ($hit) { return $hit }
    Click-HiddenIconsButton
    $script:OpenedOverflow = $true
    for ($i = 0; $i -lt 10 -and -not $hit; $i++) {
        Start-Sleep -Milliseconds 200
        $hit = Find-ShellButton @Overflow
    }
    if (-not $hit) {
        Close-Overflow
        throw 'Periphery tray icon is in neither the notification area nor the hidden-icons flyout. Is Periphery running?'
    }
    $hit
}

if ($Command -notin 'show', 'visible', 'tray', 'menu', 'tooltip', 'clickat') { Show-Again }

switch ($Command) {
    'show' {
        # The flyout hides whenever another window takes focus. This is the signal a second launch sends.
        $signal = $null
        if (-not [System.Threading.EventWaitHandle]::TryOpenExisting('Periphery.ShowFlyout', [ref]$signal)) { throw 'Periphery is not running' }
        [void]$signal.Set()
        for ($i = 0; $i -lt 20; $i++) {
            Start-Sleep -Milliseconds 150
            $w = Get-Flyout
            if ($w -and -not $w.Current.IsOffscreen) { 'visible'; return }
        }
        throw 'flyout did not become visible'
    }
    'dump' {
        $all = Get-All (Get-Flyout)
        for ($i = 0; $i -lt $all.Count; $i++) { '{0,3} {1}' -f $i, (Describe $all[$i]) }
    }
    'tab' {
        # Back twice reaches the home view from anywhere (closes a panel, then leaves the device).
        $root = Get-Flyout
        $back = (Get-All $root) | Where-Object { $_.Current.ControlType -eq $CT::Button -and $_.Current.Name -eq 'Back' } | Select-Object -First 1
        1..2 | ForEach-Object { if ($back.Current.BoundingRectangle.Width -gt 0) { Click-Element $back } }
        # The page's accessibility tree catches up with its DOM a moment later.
        for ($i = 0; $i -lt 15; $i++) {
            $cards = @((Get-All $root) | Where-Object { $_.Current.Name -match '^(Headset|Keyboard|Mouse): ' -and $_.Current.IsEnabled })
            if ($cards.Count) { break }
            Start-Sleep -Milliseconds 200
        }
        $card = if ($A -match '^\d+$') { $cards[[int]$A] } else { $cards | Where-Object { $_.Current.HelpText -like "*$A*" -or $_.Current.Name -like "$A*" } | Select-Object -First 1 }
        if (-not $card) { throw "No device '$A' (have: $(($cards | ForEach-Object { $_.Current.HelpText }) -join ' | '))" }
        $name = $card.Current.HelpText
        Click-Element $card
        Start-Sleep -Milliseconds 400
        # Its All settings panel has every setting as a labelled row, like the old tab did.
        $all = (Get-All $root) | Where-Object { $_.Current.ControlType -eq $CT::Button -and $_.Current.Name -like '*All settings*' } | Select-Object -First 1
        if ($all) { Click-Element $all }
        "opened $name$(if ($all) { ' · All settings' } else { ' (no settings panel: asleep, off or unsupported)' })"
    }
    'select' {
        # The page's lists are native <select>s, whose items UIA can't reach; pick one as a user does: open the
        # list, type the start of the item (its number for "5 · Breathing"), press Enter.
        $combo = Find-AfterLabel (Get-Flyout) $A @('ComboBox')
        $typed = if ($B -match '^(\d+) ') { $Matches[1] } else { $B }
        Click-Element $combo
        [System.Windows.Forms.SendKeys]::SendWait(($typed -replace '[+^%~(){}\[\]]', '{$0}'))
        [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
        Start-Sleep -Milliseconds 500
        Show-Again
        $now = (Find-AfterLabel (Get-Flyout) $A @('ComboBox')).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
        if ($now -notlike "$B*") { throw "'$A' shows '$now' after picking '$B'" }
        "$A = $now"
    }
    'toggle' {
        $box = Find-AfterLabel (Get-Flyout) $A @('CheckBox', 'Button')
        $t = $box.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
        $want = switch ($B) { 'on' { 'On' } 'off' { 'Off' } default { $null } }
        if (-not $want -or $t.Current.ToggleState -ne $want) { Click-Element $box }
        Describe $box
    }
    'slide' {
        $s = Find-AfterLabel (Get-Flyout) $A @('Slider')
        $s.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue([double]$B)
        Start-Sleep -Milliseconds 300
        Show-Again
        Describe $s
    }
    'slidetoggle' {
        # Slider then switch with no pause: the switch write lands inside the slider's debounce window.
        $root = Get-Flyout
        $s = Find-AfterLabel $root $A @('Slider')
        $box = Find-AfterLabel $root $B @('CheckBox', 'Button')
        $s.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue([double]$C)
        $box.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
        Start-Sleep -Milliseconds 600
        Show-Again
        Describe $s
        Describe $box
    }
    'slideat' {
        $s = (Get-All (Get-Flyout))[[int]$A]
        $s.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue([double]$B)
        Start-Sleep -Milliseconds 300
        Show-Again
        Describe $s
    }
    'type' { Commit-Text (Find-AfterLabel (Get-Flyout) $A @('Edit')) $B }
    'typeat' { Commit-Text (Get-All (Get-Flyout))[[int]$A] $B }
    'press' {
        $e = (Get-All (Get-Flyout))[[int]$A]
        Click-Element $e
        Describe $e
    }
    'invoke' {
        $btn = (Get-All (Get-Flyout)) | Where-Object {
            $_.Current.ControlType -eq $CT::Button -and ($_.Current.Name -eq $A -or $_.Current.HelpText -eq $A)
        } | Select-Object -First 1
        if (-not $btn) { throw "No button '$A'" }
        Click-Element $btn
        "clicked $A"
    }
    'key' {
        $w = Get-Flyout
        [void][Native]::SetForegroundWindow([IntPtr]$w.Current.NativeWindowHandle)
        Start-Sleep -Milliseconds 150
        [System.Windows.Forms.SendKeys]::SendWait($A)
        Start-Sleep -Milliseconds 300
        "sent $A"
    }
    'altf4' {
        # What Alt+F4 sends (WM_SYSCOMMAND SC_CLOSE), posted to the flyout itself. SendKeys "%{F4}"
        # would close whatever window has focus if the flyout lost it.
        $h = [IntPtr](Get-Flyout).Current.NativeWindowHandle
        [void][Native]::PostMessage($h, 0x0112, [IntPtr]0xF060, [IntPtr]::Zero)
        Start-Sleep -Milliseconds 500
        "sent SC_CLOSE; window still exists: $([Native]::IsWindow($h))"
    }
    'status' {
        $texts = (Get-All (Get-Flyout)) | Where-Object { $_.Current.ControlType -eq $CT::Text } | ForEach-Object { $_.Current.Name }
        $texts | Select-Object -First 6
    }
    'visible' {
        $w = Get-Flyout
        if ($w -and -not $w.Current.IsOffscreen) { 'visible' } else { 'hidden' }
    }
    'tray' {
        $btn = Find-TrayButton
        $r = $btn.Current.BoundingRectangle
        [Native]::Click([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2), $A -eq 'right')
        Start-Sleep -Milliseconds 600
        if ($script:OpenedOverflow) {
            # The tray menu closes when the hidden-icons flyout does, so `menu` closes it after picking an item.
            if ($A -eq 'right') { [void](New-Item -ItemType File -Force $OverflowMarker) }
            else { Close-OverflowUnderFlyout }
        }
        "clicked tray icon ($A) at $([int]($r.X + $r.Width / 2)),$([int]($r.Y + $r.Height / 2))"
    }
    'menu' {
        # The tray context menu must already be open (ui.ps1 tray right).
        $item = $UIA::RootElement.FindAll($TreeScope::Descendants,
            (New-Object System.Windows.Automation.PropertyCondition($UIA::ControlTypeProperty, $CT::MenuItem))) |
            Where-Object { $_.Current.Name -eq $A } | Select-Object -First 1
        if (-not $item) { throw "No open menu item '$A'" }
        $item.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Start-Sleep -Milliseconds 500
        if (Test-Path $OverflowMarker) {
            Remove-Item $OverflowMarker
            Close-OverflowUnderFlyout  # "Open Periphery" shows the flyout
        }
        "invoked menu item $A"
    }
    'tooltip' {
        $name = (Find-TrayButton).Current.Name
        if ($script:OpenedOverflow) { Close-Overflow }
        $name
    }
    'clickat' { [Native]::Click([int]$A, [int]$B, $false); Start-Sleep -Milliseconds 400; "clicked $A,$B" }
    default { throw "Unknown command '$Command'" }
}
