<#
Drives the Periphery flyout through UI Automation, plus real mouse input for the tray icon.

  ui.ps1 show                         show the flyout (the app's own ShowFlyout signal) and wait until visible
  ui.ps1 dump                         list every element in the flyout (index, type, name, state)
  ui.ps1 tab <n|name>                 select device tab n (0-based) or the tab whose tooltip/name matches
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
param([Parameter(Mandatory)][string]$Command, [string]$A, [string]$B, [string]$C)
$ErrorActionPreference = 'Stop'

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
    $c = $e.Current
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

function Commit-Text($e, [string]$text) {
    $e.SetFocus()
    $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($text)
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
    Start-Sleep -Milliseconds 300
    Describe $e
}

function Find-TrayButton {
    # Searches the taskbar and, if it's open, the hidden-icons overflow window.
    $buttonCond = New-Object System.Windows.Automation.PropertyCondition($UIA::ControlTypeProperty, $CT::Button)
    foreach ($class in 'Shell_TrayWnd', 'TopLevelWindowForOverflowXamlIsland') {
        $host_ = $UIA::RootElement.FindFirst($TreeScope::Children,
            (New-Object System.Windows.Automation.PropertyCondition($UIA::ClassNameProperty, $class)))
        if (-not $host_) { continue }
        $hit = $host_.FindAll($TreeScope::Descendants, $buttonCond) | Where-Object { $_.Current.Name -like 'Periphery*' } | Select-Object -First 1
        if ($hit -and -not $hit.Current.IsOffscreen) { return $hit }
    }
    $tray = $UIA::RootElement.FindFirst($TreeScope::Children,
        (New-Object System.Windows.Automation.PropertyCondition($UIA::ClassNameProperty, 'Shell_TrayWnd')))
    $buttons = $tray.FindAll($TreeScope::Descendants, $buttonCond)
    # Not pinned and overflow closed: open the overflow ("Show hidden icons") and look there.
    $chevron = $buttons | Where-Object { $_.Current.Name -like '*hidden icons*' } | Select-Object -First 1
    if (-not $chevron) { throw 'Periphery tray icon not found' }
    $r = $chevron.Current.BoundingRectangle
    [Native]::Click([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2), $false)
    Start-Sleep -Milliseconds 700
    $hit = $UIA::RootElement.FindAll($TreeScope::Descendants,
        (New-Object System.Windows.Automation.PropertyCondition($UIA::ControlTypeProperty, $CT::Button))) |
        Where-Object { $_.Current.Name -like 'Periphery*' } | Select-Object -First 1
    if (-not $hit) { throw 'Periphery tray icon not found in overflow either' }
    $hit
}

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
        $list = (Get-All (Get-Flyout)) | Where-Object { $_.Current.ControlType -eq $CT::List } | Select-Object -First 1
        $items = @($list.FindAll($TreeScope::Children, [System.Windows.Automation.Condition]::TrueCondition))
        $item = if ($A -match '^\d+$') { $items[[int]$A] } else { $items | Where-Object { $_.Current.Name -like "*$A*" -or $_.Current.HelpText -like "*$A*" } | Select-Object -First 1 }
        if (-not $item) { throw "No tab '$A' (have $($items.Count))" }
        $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Start-Sleep -Milliseconds 800
        "selected tab $A of $($items.Count)"
    }
    'select' {
        $combo = Find-AfterLabel (Get-Flyout) $A @('ComboBox')
        $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        Start-Sleep -Milliseconds 300
        $items = @($combo.FindAll($TreeScope::Descendants, (New-Object System.Windows.Automation.PropertyCondition($UIA::ControlTypeProperty, $CT::ListItem))))
        $item = $items | Where-Object { $_.Current.Name -eq $B } | Select-Object -First 1
        if (-not $item) { $item = $items | Where-Object { $_.Current.Name -like "$B*" } | Select-Object -First 1 }
        if (-not $item) { throw "No item '$B' in '$A' (have: $(($items | ForEach-Object { $_.Current.Name }) -join ' | '))" }
        $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
        Start-Sleep -Milliseconds 300
        Describe $combo
    }
    'toggle' {
        $box = Find-AfterLabel (Get-Flyout) $A @('CheckBox', 'Button')
        $t = $box.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
        $want = switch ($B) { 'on' { 'On' } 'off' { 'Off' } default { $null } }
        if (-not $want -or $t.Current.ToggleState -ne $want) { $t.Toggle() }
        Start-Sleep -Milliseconds 300
        Describe $box
    }
    'slide' {
        $s = Find-AfterLabel (Get-Flyout) $A @('Slider')
        $s.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue([double]$B)
        Start-Sleep -Milliseconds 300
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
        Describe $s
        Describe $box
    }
    'slideat' {
        $s = (Get-All (Get-Flyout))[[int]$A]
        $s.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue([double]$B)
        Start-Sleep -Milliseconds 300
        Describe $s
    }
    'type' { Commit-Text (Find-AfterLabel (Get-Flyout) $A @('Edit')) $B }
    'typeat' { Commit-Text (Get-All (Get-Flyout))[[int]$A] $B }
    'press' {
        $e = (Get-All (Get-Flyout))[[int]$A]
        $p = $null
        if ($e.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$p)) { $p.Select() }
        elseif ($e.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern, [ref]$p)) { $p.Toggle() }
        elseif ($e.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$p)) { $p.Invoke() }
        else { throw "Element $A has no press pattern" }
        Start-Sleep -Milliseconds 300
        Describe $e
    }
    'invoke' {
        $btn = (Get-All (Get-Flyout)) | Where-Object {
            $_.Current.ControlType -eq $CT::Button -and ($_.Current.Name -eq $A -or $_.Current.HelpText -eq $A)
        } | Select-Object -First 1
        if (-not $btn) { throw "No button '$A'" }
        # ToggleButtons (e.g. "Mute microphone") expose Toggle, not Invoke.
        $p = $null
        if ($btn.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$p)) { $p.Invoke(); "invoked $A" }
        elseif ($btn.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern, [ref]$p)) {
            $p.Toggle(); Start-Sleep -Milliseconds 300; "toggled $A -> $($p.Current.ToggleState)"
        }
        else { throw "Button '$A' has no Invoke or Toggle pattern" }
        Start-Sleep -Milliseconds 300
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
        "invoked menu item $A"
    }
    'tooltip' { (Find-TrayButton).Current.Name }
    'clickat' { [Native]::Click([int]$A, [int]$B, $false); Start-Sleep -Milliseconds 400; "clicked $A,$B" }
    default { throw "Unknown command '$Command'" }
}
