<#
.SYNOPSIS
    End-to-end checks for QTTabBar that run without Explorer: load the DLL (built or installed), drive the real
    tab control / native-tab mirror, and assert on what actually gets drawn or thrown.

.EXAMPLE
    .\tests\e2e\E2E.ps1 -Dll QTTabBar\bin\Release\QTTabBar.dll
#>
param([Parameter(Mandatory = $true)][string]$Dll)

Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -Name M -Namespace E2ENative -MemberDefinition '[DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);'

$all = [Reflection.BindingFlags]'Public,NonPublic,Static,Instance'
$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path $Dll).Path)
Write-Host "Loaded $($asm.FullName)"

$exceptions = New-Object System.Collections.ArrayList
[System.Windows.Forms.Application]::SetUnhandledExceptionMode([System.Windows.Forms.UnhandledExceptionMode]::CatchException)
[System.Windows.Forms.Application]::add_ThreadException({ param($s, $e) $exceptions.Add("$($e.Exception.GetType().Name): $($e.Exception.Message)") | Out-Null })

$failures = New-Object System.Collections.ArrayList
function Check([string]$name, [bool]$ok, [string]$detail = '') {
    if ($ok) { Write-Host "PASS  $name" } else { Write-Host "FAIL  $name  $detail"; $failures.Add($name) | Out-Null }
}
function Pump([int]$ms = 300) {
    $end = (Get-Date).AddMilliseconds($ms)
    while ((Get-Date) -lt $end) { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20 }
}
function New-Host([int]$w = 400, [int]$h = 40) {
    $f = New-Object System.Windows.Forms.Form
    $f.FormBorderStyle = 'None'; $f.StartPosition = 'Manual'; $f.Location = New-Object System.Drawing.Point -3000, -3000
    $f.Size = New-Object System.Drawing.Size $w, $h; $f.ShowInTaskbar = $false
    $f.BackColor = [System.Drawing.Color]::FromArgb(40, 90, 160)
    $f
}
function New-Tab($ctl, [string]$name) {
    $ctl.TabPages.Add([Activator]::CreateInstance($asm.GetType('QTTabBarLib.QTabItem'), @($name, 'C:\', $ctl))) | Out-Null
}
# A tab skin like the one in #469: opaque body, fully transparent corners. Three states: inactive, hot, active.
function New-Skin {
    $bmps = New-Object 'System.Drawing.Bitmap[]' 3
    for ($i = 0; $i -lt 3; $i++) {
        $b = New-Object System.Drawing.Bitmap 40, 23, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($b); $g.Clear([System.Drawing.Color]::Transparent)
        $g.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 200, 60, 60))), 4, 4, 32, 19)
        $g.Dispose(); $bmps[$i] = $b
    }
    , $bmps
}

# ---- 1. #469: a tab skin's transparent pixels must show the bar, not a solid fill ----------------------------
foreach ($night in $false, $true) {
    $asm.GetType('QTTabBarLib.QTUtility').GetField('InNightMode', $all).SetValue($null, $night)
    $form = New-Host
    $ctl = [Activator]::CreateInstance($asm.GetType('QTTabBarLib.QTabControl'))
    $ctl.Dock = 'Fill'; $form.Controls.Add($ctl)
    New-Tab $ctl 'Skin'
    $ctlType = $asm.GetType('QTTabBarLib.QTabControl')
    $ctlType.GetField('fForceClassic', $all).SetValue($ctl, $true)
    $ctlType.GetField('tabImages', $all).SetValue($ctl, (New-Skin))
    $form.Show(); Pump
    $bmp = New-Object System.Drawing.Bitmap $form.Width, $form.Height
    $ctl.DrawToBitmap($bmp, (New-Object System.Drawing.Rectangle 0, 0, $form.Width, $form.Height))
    $tab = $ctl.TabPages[0].TabBounds
    $corner = $bmp.GetPixel($tab.X + 1, $tab.Y + 1)
    $bar = $bmp.GetPixel($form.Width - 5, $tab.Y + 1)   # empty bar area to the right of the only tab
    $body = $bmp.GetPixel($tab.X + $tab.Width / 2, $tab.Y + $tab.Height / 2)
    Check "skin corner shows the bar (night=$night)" ($corner.ToArgb() -eq $bar.ToArgb()) "corner=$corner bar=$bar"
    Check "skin body is drawn (night=$night)" ($body.R -gt 150 -and $body.G -lt 120) "body=$body"
    $bmp.Dispose(); $form.Close()
}

# ---- 2. Right-click must not throw. The control forwards WM_CONTEXTMENU to a managed parent, so inside Explorer it
#         is hosted in a Panel (the mirror's BarContainer); with no parent at all it throws, which is why. --------
$exceptions.Clear()
$asm.GetType('QTTabBarLib.QTUtility').GetField('InNightMode', $all).SetValue($null, $true)
$form = New-Host
$ctl = [Activator]::CreateInstance($asm.GetType('QTTabBarLib.QTabControl'))
New-Tab $ctl 'Docs'
$panel = New-Object System.Windows.Forms.Panel; $panel.Dock = 'Fill'; $ctl.Dock = 'Fill'
$panel.Controls.Add($ctl); $form.Controls.Add($panel); $form.Show(); Pump
[E2ENative.M]::SendMessage($ctl.Handle, 0x7B, $ctl.Handle, [IntPtr]0) | Out-Null
Pump
Check 'right-click on a hosted tab control does not throw' ($exceptions.Count -eq 0) ($exceptions -join '; ')
$form.Close()

# ---- 3. The native-tab mirror starts, hosts a bar and shows tabs without throwing ----------------------------
$form = New-Host 700 40
$mirrorType = $asm.GetType('QTTabBarLib.NativeTabMirror')
$mirror = [Activator]::CreateInstance($mirrorType, $all, $null, @($form.Handle), $null)
$bar = $mirrorType.GetProperty('Bar', $all).GetValue($mirror)
$bar.Dock = 'Fill'; $form.Controls.Add($bar); $form.Show(); Pump
$tabs = $mirrorType.GetField('tabs', $all).GetValue($mirror)
foreach ($n in 'Documents', 'Downloads', 'Pictures') { New-Tab $tabs $n }
$bar.Refresh(); Pump
Check 'mirror hosts a tab bar with three tabs' ($tabs.TabPages.Count -eq 3) "count=$($tabs.TabPages.Count)"
$b = $tabs.TabPages[1].TabBounds
$pt = $tabs.PointToScreen((New-Object System.Drawing.Point ($b.X + 20), ($b.Y + 8)))
$menuTimer = New-Object System.Windows.Forms.Timer; $menuTimer.Interval = 800
$menuTimer.Add_Tick({ $menuTimer.Stop(); [System.Windows.Forms.SendKeys]::SendWait('{ESC}') })
$menuTimer.Start()
[E2ENative.M]::SendMessage($tabs.Handle, 0x7B, $tabs.Handle, [IntPtr](($pt.Y -shl 16) -bor ($pt.X -band 0xFFFF))) | Out-Null
Pump 500
Check 'mirror tab context menu opens and closes without throwing' ($exceptions.Count -eq 0) ($exceptions -join '; ')
$form.Close()

if ($failures.Count -gt 0) { Write-Host "`n$($failures.Count) check(s) failed: $($failures -join ', ')"; exit 1 }
Write-Host "`nAll checks passed."
