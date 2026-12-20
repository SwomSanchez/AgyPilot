<#
.SYNOPSIS
    High-speed Gemini AgyPilot engine & overlay: pre-compiled AgyPilotNative.dll (~12ms load), single-process batch runner, native SendInput Unicode typing, fast window/screenshot helpers, animated .ANI hardware cursor & frosted glassmorphism island.
.DESCRIPTION
    Actions:
      start      - Clears cancel flag and starts the detached overlay (or updates it).
      status     - Updates the overlay message and state (working, waiting, success, error).
      stop       - Smoothly fades out, restores Windows system cursors, and closes the overlay.
      move       - Smoothly glides the cursor to (-X, -Y) at ~166Hz.
      click      - Smoothly glides to (-X, -Y), triggers click ripple, and clicks (-DoubleClick / -RightClick).
      type       - Optionally focuses -WindowTitle and types -Text via native SendInput Unicode (or -UseSendKeys).
      focus      - Restores and brings a window matching -WindowTitle to the foreground.
      windows    - Lists all visible windows with hwnd, center coordinates, rect, and title.
      screenshot - Captures primary screen to -OutPath (optionally scaled to -MaxWidth).
      batch      - Executes a JSON array of steps (-StepsJson) in ONE single process with zero re-spawn overhead.
#>
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('start', 'app', 'wait', 'confirm', 'status', 'say', 'draw', 'overlay', 'stop', 'move', 'click', 'drag', 'scroll', 'type', 'hotkey', 'focus', 'maximize', 'waitwindow', 'windows', 'ui', 'uiclick', 'uiinvoke', 'uiset', 'guard', 'waitchange', 'screenshot', 'gridshot', 'polylines', 'paintplan', 'batch', '_overlay')]
    [string]$Action,

    [string]$Message = '',

    [ValidateSet('working', 'waiting', 'success', 'error', 'stopping')]
    [string]$State = 'working',

    [int]$DelayMs = 650,
    [int]$X = 0,
    [int]$Y = 0,
    [int]$X2 = 0,
    [int]$Y2 = 0,
    [int]$Delta = 0,
    [int]$GlideMs = 150,
    [string]$Text = '',
    [string]$Keys = '',
    [string]$WindowTitle = '',
    [string]$ElementName = '',
    [string]$OutPath = '',
    [string]$ImagePath = '',
    [int]$Colors = 14,
    [int]$MaxWidth = 1280,
    [string]$StepsJson = '',
    [string]$StepsFile = '',
    [string]$ExpectedTitle = '',
    [switch]$AllowModal,
    [switch]$Gone,
    [int]$TimeoutMs = 1500,
    [int]$GridStep = 100,
    [int]$W = 0,
    [int]$H = 0,
    [switch]$DoubleClick,
    [switch]$RightClick,
    [switch]$UseSendKeys,
    [string]$Lang = '',
    [ValidateSet('auto', 'cursor', 'center', 'bottom', 'top-left', 'top-right', 'bottom-left', 'bottom-right')]
    [string]$Position = 'auto',
    [int]$DurationMs = 3600,
    [ValidateSet('arrow', 'line', 'box', 'circle', 'clear')]
    [string]$Shape = 'arrow',
    [string]$Color = '',
    [ValidateSet('on', 'off')]
    [string]$Mode = 'on',
    [string]$Detail = '',
    [switch]$Real,
    [switch]$Sticky
)

$ErrorActionPreference = 'Stop'
try {
    Add-Type -TypeDefinition 'using System.Runtime.InteropServices; public static class AgyDpiFix { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }' -ErrorAction SilentlyContinue
    [void][AgyDpiFix]::SetProcessDPIAware()
} catch {}
$ScriptDir  = Split-Path -Parent $PSCommandPath
$DllPath    = Join-Path $ScriptDir 'AgyPilotNative.dll'
$SrcDir     = Join-Path $ScriptDir 'src'
$PidFile    = Join-Path $env:TEMP 'agypilot.pid'
$StateFile  = Join-Path $env:TEMP 'agypilot.json'
$CancelFile = Join-Path $env:TEMP 'agypilot.cancel'
$LiveFrameFile = Join-Path $env:TEMP 'agypilot_live.png'
$LiveFrameTmp  = Join-Path $env:TEMP 'agypilot_live.tmp.png'

if (-not $Lang) {
    $Lang = if ([System.Globalization.CultureInfo]::CurrentUICulture.TwoLetterISOLanguageName -eq 'tr') { 'tr' } else { 'en' }
}
$DefaultThinkingText = if ($Lang -eq 'tr') { 'Düşünüyor...' } else { 'Thinking...' }
$StopButtonText      = if ($Lang -eq 'tr') { 'Durdur' } else { 'Stop' }

function Ensure-AgyPilotNative {
    if ('AgyPilotNative' -as [type]) { return }
    if (Test-Path $DllPath) {
        [void][System.Reflection.Assembly]::LoadFrom($DllPath)
    } else {
        $srcFiles = (Get-ChildItem $SrcDir -Filter '*.cs').FullName
        Add-Type -Path $srcFiles -ReferencedAssemblies System.Drawing, UIAutomationClient, UIAutomationTypes, WindowsBase -OutputAssembly $DllPath -OutputType Library
        [void][System.Reflection.Assembly]::LoadFrom($DllPath)
    }
}

function Read-HudState {
    if (-not (Test-Path $StateFile)) { return @{} }
    try {
        $raw = [System.IO.File]::ReadAllText($StateFile, [System.Text.Encoding]::UTF8)
        $obj = $raw | ConvertFrom-Json
        $ht = @{}
        foreach ($p in $obj.PSObject.Properties) { $ht[$p.Name] = $p.Value }
        return $ht
    } catch { return @{} }
}

function Write-HudState {
    param(
        [string]$Msg,
        [string]$St,
        [long]$RippleAt = 0,
        [string]$SayText = '',
        [string]$SayPos = 'auto',
        [int]$SayX = 0,
        [int]$SayY = 0,
        [int]$SayDurationMs = 3600,
        [long]$SayAt = 0,
        [bool]$SaySticky = $false,
        [int]$CursorX = -1,
        [int]$CursorY = -1,
        [long]$CursorAt = 0
    )
    $ht = Read-HudState
    if ($Msg) { $ht['message'] = $Msg } elseif (-not $ht.ContainsKey('message')) { $ht['message'] = $DefaultThinkingText }
    if ($St)  { $ht['state']   = $St }  elseif (-not $ht.ContainsKey('state'))   { $ht['state']   = 'working' }
    $ht['updatedAt'] = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    if ($RippleAt -gt 0) { $ht['rippleAt'] = $RippleAt }
    if ($CursorAt -gt 0 -and $CursorX -ge 0 -and $CursorY -ge 0) {
        $ht['cursorX']  = $CursorX
        $ht['cursorY']  = $CursorY
        $ht['cursorAt'] = $CursorAt
    }
    if ($SayAt -gt 0 -and $SayText) {
        $ht['say']           = $SayText
        $ht['sayPos']        = $SayPos
        $ht['sayX']          = $SayX
        $ht['sayY']          = $SayY
        $ht['sayDurationMs'] = $SayDurationMs
        $ht['sayAt']         = $SayAt
        $ht['saySticky']     = $SaySticky
    }
    $payload = $ht | ConvertTo-Json -Compress
    [System.IO.File]::WriteAllText($StateFile, $payload, [System.Text.Encoding]::UTF8)
}

function Assert-NotCancelled {
    if (Test-Path $CancelFile) {
        Write-Output 'CANCELLED_BY_USER'
        exit 2
    }
}

function Test-OverlayRunning {
    if (-not (Test-Path $PidFile)) { return $false }
    $rawPid = (Get-Content $PidFile -ErrorAction SilentlyContinue | Select-Object -First 1)
    if ($rawPid -match '^\d+$') {
        $proc = Get-Process -Id ([int]$rawPid) -ErrorAction SilentlyContinue
        if ($proc -and -not $proc.HasExited) { return $true }
    }
    if (Test-Path $PidFile) { Remove-Item -LiteralPath $PidFile -Force -ErrorAction SilentlyContinue }
    try {
        Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class AgyCursorReset { [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni); }' -ErrorAction SilentlyContinue
        [void][AgyCursorReset]::SystemParametersInfo(0x0057, 0, [IntPtr]::Zero, 0)
    } catch {}
    return $false
}

function Start-DetachedOverlay {
    $argList = @(
        '-NoProfile',
        '-ExecutionPolicy', 'Bypass',
        '-WindowStyle', 'Hidden',
        '-STA',
        '-File', "`"$PSCommandPath`"",
        '-Action', '_overlay',
        '-Lang', $Lang
    )
    $proc = Start-Process -FilePath 'powershell.exe' -ArgumentList $argList -WindowStyle Hidden -PassThru
    [System.IO.File]::WriteAllText($PidFile, $proc.Id.ToString(), [System.Text.Encoding]::UTF8)
}

function Invoke-Step {
    param(
        [string]$Op,
        [string]$Msg = '',
        [string]$St = 'working',
        [int]$SX = 0,
        [int]$SY = 0,
        [int]$SX2 = 0,
        [int]$SY2 = 0,
        [int]$SDelta = 0,
        [int]$SGlide = 150,
        [string]$SText = '',
        [string]$SKeys = '',
        [string]$STitle = '',
        [string]$SElem = '',
        [string]$STarget = '',
        [string]$SOut = '',
        [int]$SMaxW = 1280,
        [int]$SSleep = 0,
        [bool]$SDbl = $false,
        [bool]$SRight = $false,
        [bool]$SSendKeys = $false,
        [string]$SExpected = '',
        [bool]$SAllowModal = $false,
        [bool]$SGone = $false,
        [int]$STimeout = 1500,
        [int]$SGridStep = 100,
        [int[]]$SCoords = @(),
        [int]$SPointDelay = 1,
        [int]$SW = 0,
        [int]$SH = 0,
        [string]$SPos = 'auto',
        [int]$SDur = 3600
    )
    Assert-NotCancelled
    if ($Msg -and $Op -ne 'say') { Write-HudState -Msg $Msg -St $St }

    if ($SExpected -and $Op -notin @('guard', 'status', 'say', 'sleep', 'windows', 'launch', 'waitwindow')) {
        Ensure-AgyPilotNative
        $guardRes = [AgyPilotNative]::VerifyTargetContext($SExpected, $SAllowModal)
        if ($guardRes -ne 'OK') {
            Write-Output "ABORTED_GUARD: $guardRes"
            exit 3
        }
    }

    switch ($Op) {
        'status' { return }
        'say' {
            $sayMsg = if ($Msg) { $Msg } else { $SText }
            if ($sayMsg) {
                $now = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
                Write-HudState -St $St -SayText $sayMsg -SayPos $SPos -SayX $SX -SayY $SY -SayDurationMs $SDur -SayAt $now
                if (-not (Test-OverlayRunning)) { Start-DetachedOverlay }
            }
            return
        }
        'sleep'  { if ($SSleep -gt 0) { Start-Sleep -Milliseconds $SSleep }; return }
        'launch' {
            Start-Process explorer.exe $STarget
            if ($SSleep -gt 0) { Start-Sleep -Milliseconds $SSleep }
            Write-Output "Launched: $STarget"
            return
        }
        'focus' {
            Ensure-AgyPilotNative
            $h = [IntPtr]::Zero
            for ($i = 0; $i -lt 30; $i++) {
                $h = [AgyPilotNative]::FocusByTitle($STitle)
                if ($h -ne [IntPtr]::Zero) { break }
                Assert-NotCancelled
                Start-Sleep -Milliseconds 80
            }
            if ($h -eq [IntPtr]::Zero) { throw "Window not found matching: $STitle" }
            Write-Output "Focused: $h"
            return
        }
        'move' {
            Ensure-AgyPilotNative
            if ($STitle) {
                $ctr = [AgyPilotNative]::GetWindowCenter($STitle)
                if ($ctr) { $SX = $ctr[0]; $SY = $ctr[1] }
            }
            $nowMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
            Write-HudState -Msg $Msg -St $St -CursorX $SX -CursorY $SY -CursorAt $nowMs
            if ($Real) { [AgyPilotNative]::GlideTo($SX, $SY, $SGlide) }
            Write-Output "Moved to ($SX, $SY)"
            return
        }
        'click' {
            Ensure-AgyPilotNative
            if ($STitle) {
                $ctr = $null
                for ($i = 0; $i -lt 30; $i++) {
                    $h = [AgyPilotNative]::FocusByTitle($STitle)
                    if ($h -ne [IntPtr]::Zero) {
                        $ctr = [AgyPilotNative]::GetWindowCenter($STitle)
                        if ($ctr) { break }
                    }
                    Assert-NotCancelled
                    Start-Sleep -Milliseconds 80
                }
                if ($SX -eq 0 -and $SY -eq 0 -and $ctr) { $SX = $ctr[0]; $SY = $ctr[1] }
                Start-Sleep -Milliseconds 100
            }
            $nowMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
            Write-HudState -Msg $Msg -St $St -CursorX $SX -CursorY $SY -CursorAt $nowMs
            [AgyPilotNative]::GlideTo($SX, $SY, $SGlide)
            Assert-NotCancelled
            Write-HudState -Msg $Msg -St $St -RippleAt ([DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()) -CursorX $SX -CursorY $SY -CursorAt ([DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds())
            [AgyPilotNative]::SendMouseClick($SX, $SY, $SRight, $SDbl)
            Write-Output "Clicked ($SX, $SY)"
            return
        }
        'type' {
            Ensure-AgyPilotNative
            if ($STitle) { [void][AgyPilotNative]::FocusByTitle($STitle); Start-Sleep -Milliseconds 120 }
            Assert-NotCancelled
            if ($SSendKeys) {
                Add-Type -AssemblyName System.Windows.Forms
                [System.Windows.Forms.SendKeys]::SendWait($SText)
            } else {
                [AgyPilotNative]::TypeUnicode($SText)
            }
            Write-Output "Typed"
            return
        }
        'hotkey' {
            Ensure-AgyPilotNative
            if ($STitle) { [void][AgyPilotNative]::FocusByTitle($STitle); Start-Sleep -Milliseconds 100 }
            Assert-NotCancelled
            [AgyPilotNative]::SendHotkey($SKeys)
            Write-Output "Hotkey: $SKeys"
            return
        }
        'windows' {
            Ensure-AgyPilotNative
            [AgyPilotNative]::ListVisibleWindows()
            return
        }
        'ui' {
            Ensure-AgyPilotNative
            [AgyPilotNative]::DumpUiElements($STitle, 80)
            return
        }
        'uiclick' {
            Ensure-AgyPilotNative
            $ctr = [AgyPilotNative]::FindUiElementCenter($STitle, $SElem)
            if (-not $ctr) { throw "UI element not found: '$SElem' in '$STitle'" }
            [AgyPilotNative]::GlideTo($ctr[0], $ctr[1], $SGlide)
            Assert-NotCancelled
            Write-HudState -Msg $Msg -St $St -RippleAt ([DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds())
            [AgyPilotNative]::SendMouseClick($ctr[0], $ctr[1], $false, $false)
            Write-Output "UIClicked '$SElem' at ($($ctr[0]), $($ctr[1]))"
            return
        }
        'guard' {
            Ensure-AgyPilotNative
            $tgt = if ($SExpected) { $SExpected } else { $STitle }
            $res = [AgyPilotNative]::VerifyTargetContext($tgt, $SAllowModal)
            Write-Output $res
            if ($res -ne 'OK') { exit 3 }
            return
        }
        'waitchange' {
            Ensure-AgyPilotNative
            $changed = [AgyPilotNative]::WaitForChange($SX, $SY, $SW, $SH, $STimeout, 50)
            if ($changed) { Write-Output 'CHANGED' } else { Write-Output 'TIMEOUT_NO_CHANGE' }
            return
        }
        'screenshot' {
            Ensure-AgyPilotNative
            Add-Type -AssemblyName System.Windows.Forms
            $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
            $dest = if ($SOut) { $SOut } else { Join-Path $env:TEMP 'agy-screen.png' }
            $parent = Split-Path -Parent $dest
            if ($parent -and -not (Test-Path $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
            $saved = [AgyPilotNative]::CapturePrimaryScreen($dest, $b.X, $b.Y, $b.Width, $b.Height, $SMaxW)
            Write-Output "Saved: $saved"
            return
        }
        'gridshot' {
            Ensure-AgyPilotNative
            Add-Type -AssemblyName System.Windows.Forms
            $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
            $dest = if ($SOut) { $SOut } else { Join-Path $env:TEMP 'agy-gridshot.png' }
            $parent = Split-Path -Parent $dest
            if ($parent -and -not (Test-Path $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
            $saved = [AgyPilotNative]::CaptureGridScreenshot($dest, $b.X, $b.Y, $b.Width, $b.Height, $SMaxW, $SGridStep)
            Write-Output "Saved: $saved"
            return
        }
        'uiinvoke' {
            Ensure-AgyPilotNative
            $res = [AgyPilotNative]::UiInvoke($STitle, $SElem)
            if ($res -eq 'NOT_FOUND') { throw "UI element not found: '$SElem' in '$STitle'" }
            Write-Output $res
            return
        }
        'uiset' {
            Ensure-AgyPilotNative
            $res = [AgyPilotNative]::UiSetValue($STitle, $SElem, $SText)
            if ($res -eq 'NOT_FOUND') { throw "UI element not found: '$SElem' in '$STitle'" }
            Write-Output $res
            return
        }
        'scroll' {
            Ensure-AgyPilotNative
            if ($STitle) {
                $ctr = [AgyPilotNative]::GetWindowCenter($STitle)
                if ($ctr) { $SX = $ctr[0]; $SY = $ctr[1] }
            } elseif ($SX -le 0 -and $SY -le 0) {
                $cur = [System.Windows.Forms.Cursor]::Position
                $SX = $cur.X; $SY = $cur.Y
            }
            $nowMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
            Write-HudState -Msg $Msg -St $St -CursorX $SX -CursorY $SY -CursorAt $nowMs
            [AgyPilotNative]::GlideTo($SX, $SY, $SGlide)
            Assert-NotCancelled
            [AgyPilotNative]::SendScroll($SX, $SY, $SDelta)
            Write-Output "Scrolled ($SX, $SY) delta=$SDelta"
            return
        }
        'drag' {
            Ensure-AgyPilotNative
            [AgyPilotNative]::GlideTo($SX, $SY, $SGlide)
            Assert-NotCancelled
            $stepDelay = [Math]::Max(1, [int]([Math]::Round($SGlide / 25.0)))
            [AgyPilotNative]::SendMouseDrag($SX, $SY, $SX2, $SY2, $stepDelay)
            Write-Output "Dragged ($SX, $SY) -> ($SX2, $SY2)"
            return
        }
        'maximize' {
            Ensure-AgyPilotNative
            $ok = [AgyPilotNative]::MaximizeWindow($STitle)
            if (-not $ok) { throw "Window not found matching: $STitle" }
            Write-Output "Maximized: $STitle"
            return
        }
        'waitwindow' {
            Ensure-AgyPilotNative
            $ok = [AgyPilotNative]::WaitWindow($STitle, $SGone, $STimeout)
            if ($ok) { Write-Output "WAITWINDOW_OK: $STitle" } else { Write-Output "WAITWINDOW_TIMEOUT: $STitle"; exit 4 }
            return
        }
        'polylines' {
            Ensure-AgyPilotNative
            if ($SCoords.Length -gt 0) {
                $drawn = [AgyPilotNative]::DrawPolylinesFast($SCoords, $CancelFile, $SPointDelay)
                Write-Output "Drew polylines: $drawn"
            } else {
                Write-Output "Drew polylines: 0"
            }
            return
        }
    }
}

if ($Action -eq 'start') {
    Remove-Item $CancelFile -Force -ErrorAction SilentlyContinue
    $msg = if ($Message) { $Message } else { $DefaultThinkingText }
    Write-HudState -Msg $msg -St $State
    if (-not (Test-OverlayRunning)) {
        Start-DetachedOverlay
        for ($i = 0; $i -lt 20 -and -not (Test-OverlayRunning); $i++) { Start-Sleep -Milliseconds 25 }
    }
    return
}

if ($Action -eq 'wait') {
    # Blocks until the user submits a prompt in the AgyPilot.exe island, prints it, exits.
    # Run as a background task: the agent is woken with the prompt as if the user typed it in chat.
    $promptFile = Join-Path $env:TEMP 'agypilot_prompt.json'
    $last = 0
    if (Test-Path $promptFile) { try { $last = [long]((Get-Content $promptFile -Raw -Encoding UTF8 | ConvertFrom-Json).submittedAt) } catch {} }
    $deadline = [DateTime]::UtcNow.AddMinutes(25)
    while ([DateTime]::UtcNow -lt $deadline) {
        if (-not (Get-Process AgyPilot -ErrorAction SilentlyContinue)) { Write-Output 'AGYPILOT_CLOSED'; return }
        if (Test-Path $promptFile) {
            try { $o = Get-Content $promptFile -Raw -Encoding UTF8 | ConvertFrom-Json } catch { $o = $null }
            if ($o -and $o.submittedAt -and [long]$o.submittedAt -gt $last) {
                Write-Output "AGYPILOT_PROMPT: $($o.prompt)"
                return
            }
        }
        Start-Sleep -Milliseconds 250
    }
    Write-Output 'AGYPILOT_WAIT_TIMEOUT'
    return
}
if ($Action -eq 'app') {
    $exe = Join-Path $ScriptDir 'app\AgyPilot.exe'
    if (-not (Test-Path $exe)) { throw 'AgyPilot.exe not found; build scripts\app\AgyPilot.cs with csc.exe' }
    if (-not (Get-Process AgyPilot -ErrorAction SilentlyContinue)) {
        Start-Process explorer.exe $exe
        for ($i = 0; $i -lt 40 -and -not (Get-Process AgyPilot -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 100 }
    }
    Write-Output 'AgyPilot.exe running. Next: run -Action wait as a background task to receive island prompts.'
    return
}

if ($Action -eq 'status') {
    Write-HudState -Msg $Message -St $State
    if (-not (Test-OverlayRunning)) { Start-DetachedOverlay }
    return
}

if ($Action -eq 'confirm') {
    $ConfirmFile = Join-Path $env:TEMP 'agypilot_confirm.json'
    $msg = if ($Message) { $Message } else { $Text }
    if (-not $msg) { throw 'Use -Message "..." with -Action confirm' }
    $startMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    $payload = @{}
    if (Test-Path $StateFile) {
        try {
            $existing = [System.IO.File]::ReadAllText($StateFile, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
            foreach ($prop in $existing.PSObject.Properties) { $payload[$prop.Name] = $prop.Value }
        } catch {}
    }
    $payload['confirm'] = $msg
    $payload['confirmDetail'] = $Detail
    $payload['confirmAt'] = $startMs
    $payload['updatedAt'] = $startMs
    $json = $payload | ConvertTo-Json -Compress -Depth 4
    $tmp = "$StateFile.tmp"
    [System.IO.File]::WriteAllText($tmp, $json, [System.Text.Encoding]::UTF8)
    Move-Item -LiteralPath $tmp -Destination $StateFile -Force

    $deadline = [DateTime]::UtcNow.AddSeconds(120)
    while ([DateTime]::UtcNow -lt $deadline) {
        if (Test-Path $ConfirmFile) {
            try {
                $resp = [System.IO.File]::ReadAllText($ConfirmFile, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
                if ([long]$resp.respondedAt -ge $startMs) {
                    if ($resp.approved) { Write-Output 'AGYPILOT_CONFIRM: yes' } else { Write-Output 'AGYPILOT_CONFIRM: no' }
                    return
                }
            } catch {}
        }
        Start-Sleep -Milliseconds 120
    }
    Write-Output 'AGYPILOT_CONFIRM: timeout'
    return
}

if ($Action -eq 'overlay') {
    $now = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    $payload = @{}
    if (Test-Path $StateFile) {
        try {
            $existing = [System.IO.File]::ReadAllText($StateFile, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
            foreach ($prop in $existing.PSObject.Properties) { $payload[$prop.Name] = $prop.Value }
        } catch {}
    }
    $payload['overlayGlow'] = ($Mode -eq 'on')
    $payload['overlayGlowAt'] = $now
    $payload['state'] = $State
    $payload['updatedAt'] = $now
    $json = $payload | ConvertTo-Json -Compress -Depth 4
    $tmp = "$StateFile.tmp"
    [System.IO.File]::WriteAllText($tmp, $json, [System.Text.Encoding]::UTF8)
    Move-Item -LiteralPath $tmp -Destination $StateFile -Force
    return
}

if ($Action -eq 'draw') {
    $now = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    $payload = @{}
    if (Test-Path $StateFile) {
        try {
            $existing = [System.IO.File]::ReadAllText($StateFile, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
            foreach ($prop in $existing.PSObject.Properties) { $payload[$prop.Name] = $prop.Value }
        } catch {}
    }
    $payload['drawAt'] = $now
    $payload['draw'] = @{
        shape      = $Shape
        x          = $X
        y          = $Y
        x2         = $X2
        y2         = $Y2
        w          = $W
        h          = $H
        durationMs = $DurationMs
        color      = $Color
    }
    $payload['updatedAt'] = $now
    $json = $payload | ConvertTo-Json -Compress -Depth 4
    $tmp = "$StateFile.tmp"
    [System.IO.File]::WriteAllText($tmp, $json, [System.Text.Encoding]::UTF8)
    Move-Item -LiteralPath $tmp -Destination $StateFile -Force
    return
}

if ($Action -eq 'say') {
    Remove-Item $CancelFile -Force -ErrorAction SilentlyContinue
    $sayMsg = if ($Message) { $Message } else { $Text }
    if (-not $sayMsg) { throw 'Use -Message "..." with -Action say' }
    $now = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    Write-HudState -St $State -SayText $sayMsg -SayPos $Position -SayX $X -SayY $Y -SayDurationMs $DurationMs -SayAt $now -SaySticky ([bool]$Sticky)
    if (-not (Test-OverlayRunning)) {
        Start-DetachedOverlay
        for ($i = 0; $i -lt 20 -and -not (Test-OverlayRunning); $i++) { Start-Sleep -Milliseconds 25 }
    }
    return
}

if ($Action -eq 'stop') {
    if (Test-OverlayRunning) {
        if ($Message) {
            Write-HudState -Msg $Message -St 'success'
            Start-Sleep -Milliseconds $DelayMs
        }
        Write-HudState -Msg $Message -St 'stopping'
        Start-Sleep -Milliseconds 350
    }
    if (Test-Path $PidFile) { Remove-Item -LiteralPath $PidFile -Force -ErrorAction SilentlyContinue }
    try {
        Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class AgyCursorReset { [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni); }' -ErrorAction SilentlyContinue
        [void][AgyCursorReset]::SystemParametersInfo(0x0057, 0, [IntPtr]::Zero, 0)
    } catch {}
    return
}

if ($Action -eq 'batch') {
    Ensure-AgyPilotNative
    $rawJson = if ($StepsFile -and (Test-Path $StepsFile)) { [System.IO.File]::ReadAllText($StepsFile, [System.Text.Encoding]::UTF8) } else { $StepsJson }
    $steps = $rawJson | ConvertFrom-Json
    foreach ($s in $steps) {
        Invoke-Step `
            -Op $s.action `
            -Msg $(if ($s.message) { [string]$s.message } else { '' }) `
            -St $(if ($s.state) { [string]$s.state } else { 'working' }) `
            -SX $(if ($null -ne $s.x) { [int]$s.x } else { 0 }) `
            -SY $(if ($null -ne $s.y) { [int]$s.y } else { 0 }) `
            -SX2 $(if ($null -ne $s.x2) { [int]$s.x2 } else { 0 }) `
            -SY2 $(if ($null -ne $s.y2) { [int]$s.y2 } else { 0 }) `
            -SDelta $(if ($null -ne $s.delta) { [int]$s.delta } else { 0 }) `
            -SGlide $(if ($null -ne $s.glideMs) { [int]$s.glideMs } else { 150 }) `
            -SText $(if ($s.text) { [string]$s.text } else { '' }) `
            -SKeys $(if ($s.keys) { [string]$s.keys } else { '' }) `
            -STitle $(if ($s.title) { [string]$s.title } else { '' }) `
            -SElem $(if ($s.element) { [string]$s.element } else { '' }) `
            -STarget $(if ($s.target) { [string]$s.target } else { '' }) `
            -SOut $(if ($s.outPath) { [string]$s.outPath } else { '' }) `
            -SMaxW $(if ($null -ne $s.maxWidth) { [int]$s.maxWidth } else { 1280 }) `
            -SSleep $(if ($null -ne $s.sleepMs) { [int]$s.sleepMs } else { 0 }) `
            -SDbl ([bool]$s.doubleClick) `
            -SRight ([bool]$s.rightClick) `
            -SSendKeys ([bool]$s.sendKeys) `
            -SExpected $(if ($s.expectedTitle) { [string]$s.expectedTitle } else { '' }) `
            -SAllowModal ([bool]$s.allowModal) `
            -SGone ([bool]$s.gone) `
            -STimeout $(if ($null -ne $s.timeoutMs) { [int]$s.timeoutMs } else { 1500 }) `
            -SGridStep $(if ($null -ne $s.gridStep) { [int]$s.gridStep } else { 100 }) `
            -SCoords $(if ($s.coords) { [int[]]$s.coords } else { @() }) `
            -SPointDelay $(if ($null -ne $s.delayMs) { [int]$s.delayMs } else { 1 }) `
            -SW $(if ($null -ne $s.w) { [int]$s.w } else { 0 }) `
            -SH $(if ($null -ne $s.h) { [int]$s.h } else { 0 }) `
            -SPos $(if ($s.position) { [string]$s.position } else { 'auto' }) `
            -SDur $(if ($null -ne $s.durationMs) { [int]$s.durationMs } else { 3600 })
    }
    return
}

if ($Action -eq 'paintplan') {
    Ensure-AgyPilotNative
    $dest = if ($OutPath) { $OutPath } else { Join-Path $env:TEMP 'agypilot-paintplan.json' }
    $pw = if ($W -gt 0) { $W } else { 480 }
    $ph = if ($H -gt 0) { $H } else { 580 }
    Write-Output ([AgyPilotNative]::BuildPaintPlanJson($ImagePath, $X, $Y, $pw, $ph, $Colors, $dest))
    return
}

if ($Action -eq 'polylines') {
    Ensure-AgyPilotNative
    $rawJson = if ($StepsFile -and (Test-Path $StepsFile)) { [System.IO.File]::ReadAllText($StepsFile, [System.Text.Encoding]::UTF8) } else { $StepsJson }
    $obj = $rawJson | ConvertFrom-Json
    $coords = if ($obj.coords) { [int[]]$obj.coords } else { [int[]]$obj }
    $delay = if ($null -ne $obj.delayMs) { [int]$obj.delayMs } else { 1 }
    $drawn = [AgyPilotNative]::DrawPolylinesFast($coords, $CancelFile, $delay)
    Write-Output "Drew polylines: $drawn"
    return
}

if ($Action -in @('focus', 'maximize', 'waitwindow', 'move', 'click', 'drag', 'scroll', 'type', 'hotkey', 'windows', 'ui', 'uiclick', 'uiinvoke', 'uiset', 'guard', 'waitchange', 'screenshot', 'gridshot')) {
    Invoke-Step -Op $Action -Msg $Message -St $State -SX $X -SY $Y -SX2 $X2 -SY2 $Y2 -SDelta $Delta -SGlide $GlideMs -SText $Text -SKeys $Keys -STitle $WindowTitle -SElem $ElementName -SOut $OutPath -SMaxW $MaxWidth -SDbl ([bool]$DoubleClick) -SRight ([bool]$RightClick) -SSendKeys ([bool]$UseSendKeys) -SExpected $ExpectedTitle -SAllowModal ([bool]$AllowModal) -SGone ([bool]$Gone) -STimeout $TimeoutMs -SGridStep $GridStep -SW $W -SH $H
    return
}

# --- _overlay: Pre-Compiled AgyPilotNative.dll + Animated Hardware .ANI Cursor + Flowing Gemini Vignette + Frosted Glass Island ---
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Windows.Forms, System.Drawing
Ensure-AgyPilotNative

function New-MonitorVignetteWindow {
    param([System.Windows.Forms.Screen]$Screen, [bool]$IncludeTab)

    $tabMarkup = if ($IncludeTab) {
        @"
        <Border x:Name="Island"
                HorizontalAlignment="Center"
                VerticalAlignment="Top"
                Margin="0,14,0,0"
                MinWidth="240"
                CornerRadius="16"
                Background="#C40D111A"
                BorderBrush="#2EFFFFFF"
                BorderThickness="1"
                RenderTransformOrigin="0.5,0.5">
            <Border.RenderTransform>
                <TransformGroup>
                    <ScaleTransform x:Name="IslandScale" ScaleX="1" ScaleY="1"/>
                    <TranslateTransform x:Name="IslandMove" Y="-60"/>
                </TransformGroup>
            </Border.RenderTransform>
            <Border.Effect>
                <DropShadowEffect Color="#000000" BlurRadius="28" ShadowDepth="8" Opacity="0.48"/>
            </Border.Effect>

            <Border CornerRadius="15" Padding="16,7,8,7" BorderThickness="0,1,0,0">
                <Border.BorderBrush>
                    <LinearGradientBrush StartPoint="0,0" EndPoint="1,0">
                        <GradientStop Color="#00FFFFFF" Offset="0.0"/>
                        <GradientStop Color="#38FFFFFF" Offset="0.5"/>
                        <GradientStop Color="#00FFFFFF" Offset="1.0"/>
                    </LinearGradientBrush>
                </Border.BorderBrush>
                <Border.Background>
                    <LinearGradientBrush StartPoint="0,0" EndPoint="0,1">
                        <GradientStop Color="#16FFFFFF" Offset="0.0"/>
                        <GradientStop Color="#04FFFFFF" Offset="0.45"/>
                        <GradientStop Color="#00000000" Offset="1.0"/>
                    </LinearGradientBrush>
                </Border.Background>

                <StackPanel Orientation="Horizontal" HorizontalAlignment="Center" VerticalAlignment="Center">
                    <Grid Width="22" Height="22" Margin="0,0,10,0" VerticalAlignment="Center">
                        <Path x:Name="GeminiSparkle" Width="20" Height="20" Stretch="Uniform" RenderTransformOrigin="0.5,0.5"
                              Data="M 10.95,2.1 C 11.35,0.55 12.65,0.55 13.05,2.1 C 14.3,7.5 16.5,9.7 21.9,10.95 C 23.45,11.35 23.45,12.65 21.9,13.05 C 16.5,14.3 14.3,16.5 13.05,21.9 C 12.65,23.45 11.35,23.45 10.95,21.9 C 9.7,16.5 7.5,14.3 2.1,13.05 C 0.55,12.65 0.55,11.35 2.1,10.95 C 7.5,9.7 9.7,7.5 10.95,2.1 Z">
                            <Path.RenderTransform>
                                <ScaleTransform x:Name="SparkleScale" ScaleX="1" ScaleY="1"/>
                            </Path.RenderTransform>
                            <Path.Fill>
                                <LinearGradientBrush StartPoint="0,1" EndPoint="1,0">
                                    <LinearGradientBrush.RelativeTransform>
                                        <RotateTransform x:Name="SparkleGradRot" Angle="0" CenterX="0.5" CenterY="0.5"/>
                                    </LinearGradientBrush.RelativeTransform>
                                    <GradientStop x:Name="SparkStop0" Color="#FF6ECEFF" Offset="0.0"/>
                                    <GradientStop x:Name="SparkStop1" Color="#FF928BFC" Offset="0.52"/>
                                    <GradientStop x:Name="SparkStop2" Color="#FFEF7AEA" Offset="1.0"/>
                                </LinearGradientBrush>
                            </Path.Fill>
                        </Path>
                    </Grid>

                    <TextBlock x:Name="StatusText"
                               Text="$DefaultThinkingText"
                               FontFamily="Segoe UI Variable Text, Segoe UI"
                               FontSize="13.5"
                               FontWeight="Medium"
                               VerticalAlignment="Center">
                        <TextBlock.RenderTransform>
                            <TranslateTransform x:Name="TextMove" Y="0"/>
                        </TextBlock.RenderTransform>
                        <TextBlock.Foreground>
                            <LinearGradientBrush StartPoint="0,0" EndPoint="1,0" SpreadMethod="Repeat">
                                <LinearGradientBrush.RelativeTransform>
                                    <TranslateTransform x:Name="TextShimmer" X="0" Y="0"/>
                                </LinearGradientBrush.RelativeTransform>
                                <GradientStop Color="#B8CBD5E1" Offset="0.0"/>
                                <GradientStop Color="#FFFFFFFF" Offset="0.22"/>
                                <GradientStop Color="#B8CBD5E1" Offset="0.45"/>
                                <GradientStop Color="#B8CBD5E1" Offset="1.0"/>
                            </LinearGradientBrush>
                        </TextBlock.Foreground>
                    </TextBlock>

                    <!-- Clean Bootstrap btn-danger (#DC3545) Stop Button (separated from keycap) -->
                    <Border x:Name="StopButton"
                            Margin="14,0,0,0"
                            Padding="10,5,11,5"
                            CornerRadius="9"
                            Background="#DC3545"
                            BorderBrush="#2EFFFFFF"
                            BorderThickness="1"
                            VerticalAlignment="Center">
                        <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                            <Rectangle Width="8.5" Height="8.5" RadiusX="2" RadiusY="2" Fill="#FFFFFFFF" Margin="0,0,6,0" VerticalAlignment="Center"/>
                            <TextBlock Text="$StopButtonText"
                                       Foreground="#FFFFFFFF"
                                       FontFamily="Segoe UI Variable Text, Segoe UI"
                                       FontSize="12"
                                       FontWeight="SemiBold"
                                       VerticalAlignment="Center"/>
                        </StackPanel>
                    </Border>

                    <!-- Separate Frosted Glass Keycap Hint outside the red button -->
                    <Border Margin="7,0,4,0"
                            Background="#14FFFFFF"
                            BorderBrush="#26FFFFFF"
                            BorderThickness="1"
                            CornerRadius="6"
                            Padding="6,3.5"
                            VerticalAlignment="Center">
                        <TextBlock Text="Ctrl+Shift+S"
                                   Foreground="#FFCBD5E1"
                                   FontFamily="Segoe UI Variable Text, Consolas"
                                   FontSize="10.5"
                                   FontWeight="Medium"
                                   VerticalAlignment="Center"/>
                    </Border>
                </StackPanel>
            </Border>
        </Border>
        <Canvas x:Name="LivingCanvas" IsHitTestVisible="False">
            <Grid x:Name="LivingCard"
                  MaxWidth="390"
                  MinWidth="150"
                  Opacity="0"
                  Visibility="Collapsed"
                  IsHitTestVisible="False"
                  RenderTransformOrigin="0.5,0.5">
                <Grid.RenderTransform>
                    <TransformGroup>
                        <ScaleTransform x:Name="LivingScale" ScaleX="0.94" ScaleY="0.94"/>
                        <TranslateTransform x:Name="LivingMove" X="0" Y="12"/>
                    </TransformGroup>
                </Grid.RenderTransform>
                <!-- Separate shadow layer so rounded glass border stays razor sharp -->
                <Border CornerRadius="20" Background="#01000000">
                    <Border.Effect>
                        <DropShadowEffect Color="#000000" BlurRadius="32" ShadowDepth="10" Opacity="0.48"/>
                    </Border.Effect>
                </Border>
                <!-- Single clean glass body -->
                <Border CornerRadius="20"
                        Background="#E8111621"
                        BorderBrush="#2EFFFFFF"
                        BorderThickness="1">
                    <Grid>
                        <!-- Inset specular highlight (never clips/breaks rounded corners) -->
                        <Rectangle Height="1" Margin="20,0,20,0" VerticalAlignment="Top" Opacity="0.72">
                            <Rectangle.Fill>
                                <LinearGradientBrush StartPoint="0,0" EndPoint="1,0">
                                    <GradientStop Color="#00FFFFFF" Offset="0.0"/>
                                    <GradientStop Color="#70FFFFFF" Offset="0.5"/>
                                    <GradientStop Color="#00FFFFFF" Offset="1.0"/>
                                </LinearGradientBrush>
                            </Rectangle.Fill>
                        </Rectangle>
                        <StackPanel Orientation="Horizontal" Margin="19,14,22,15" VerticalAlignment="Center">
                            <Grid Width="18" Height="18" Margin="0,2,12,0" VerticalAlignment="Top">
                                <Ellipse Width="18" Height="18" Opacity="0.32">
                                    <Ellipse.Fill>
                                        <RadialGradientBrush>
                                            <GradientStop x:Name="LivingAuraStop" Color="#FF6ECEFF" Offset="0.0"/>
                                            <GradientStop Color="#00000000" Offset="1.0"/>
                                        </RadialGradientBrush>
                                    </Ellipse.Fill>
                                </Ellipse>
                                <Path Width="14" Height="14" Stretch="Uniform"
                                      HorizontalAlignment="Center" VerticalAlignment="Center"
                                      RenderTransformOrigin="0.5,0.5"
                                      Data="M 10.95,2.1 C 11.35,0.55 12.65,0.55 13.05,2.1 C 14.3,7.5 16.5,9.7 21.9,10.95 C 23.45,11.35 23.45,12.65 21.9,13.05 C 16.5,14.3 14.3,16.5 13.05,21.9 C 12.65,23.45 11.35,23.45 10.95,21.9 C 9.7,16.5 7.5,14.3 2.1,13.05 C 0.55,12.65 0.55,11.35 2.1,10.95 C 7.5,9.7 9.7,7.5 10.95,2.1 Z">
                                    <Path.RenderTransform>
                                        <TransformGroup>
                                            <ScaleTransform x:Name="LivingDotScale" ScaleX="1" ScaleY="1"/>
                                            <RotateTransform x:Name="LivingDotRot" Angle="0"/>
                                        </TransformGroup>
                                    </Path.RenderTransform>
                                    <Path.Fill>
                                        <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
                                            <GradientStop x:Name="LivingDotC0" Color="#FF6ECEFF" Offset="0.0"/>
                                            <GradientStop x:Name="LivingDotC1" Color="#FF928BFC" Offset="0.52"/>
                                            <GradientStop x:Name="LivingDotC2" Color="#FFEF7AEA" Offset="1.0"/>
                                        </LinearGradientBrush>
                                    </Path.Fill>
                                </Path>
                            </Grid>
                            <TextBlock x:Name="LivingText"
                                       MaxWidth="320"
                                       Text=""
                                       TextWrapping="Wrap"
                                       LineHeight="22"
                                       FontFamily="Segoe UI Variable Text, Segoe UI"
                                       FontSize="14.5"
                                       FontWeight="Normal"
                                       Foreground="#F1F5F9"
                                       VerticalAlignment="Center"/>
                        </StackPanel>
                    </Grid>
                </Border>
            </Grid>
            <!-- Virtual Gemini Sparkle Cursor (no tag box, user's real cursor stays untouched) -->
            <Grid x:Name="VirtualCursor" Width="30" Height="30" Opacity="0" Visibility="Collapsed" RenderTransformOrigin="0.5,0.5" IsHitTestVisible="False">
                <Grid.RenderTransform>
                    <TransformGroup>
                        <ScaleTransform x:Name="VCurScale" ScaleX="1" ScaleY="1"/>
                    </TransformGroup>
                </Grid.RenderTransform>
                <Grid.Effect>
                    <DropShadowEffect x:Name="VCurGlow" Color="#6366F1" BlurRadius="14" ShadowDepth="0" Opacity="0.58"/>
                </Grid.Effect>
                <Path Width="26" Height="26" Stretch="Uniform"
                      Data="M 10.95,2.1 C 11.35,0.55 12.65,0.55 13.05,2.1 C 14.3,7.5 16.5,9.7 21.9,10.95 C 23.45,11.35 23.45,12.65 21.9,13.05 C 16.5,14.3 14.3,16.5 13.05,21.9 C 12.65,23.45 11.35,23.45 10.95,21.9 C 9.7,16.5 7.5,14.3 2.1,13.05 C 0.55,12.65 0.55,11.35 2.1,10.95 C 7.5,9.7 9.7,7.5 10.95,2.1 Z"
                      Stroke="#DDFFFFFF" StrokeThickness="0.6" StrokeLineJoin="Round">
                    <Path.Fill>
                        <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
                            <LinearGradientBrush.RelativeTransform>
                                <RotateTransform x:Name="VCurGradRot" Angle="0" CenterX="0.5" CenterY="0.5"/>
                            </LinearGradientBrush.RelativeTransform>
                            <GradientStop x:Name="VCurC0" Color="#FF6ECEFF" Offset="0.0"/>
                            <GradientStop x:Name="VCurC1" Color="#FF928BFC" Offset="0.52"/>
                            <GradientStop x:Name="VCurC2" Color="#FFEF7AEA" Offset="1.0"/>
                        </LinearGradientBrush>
                    </Path.Fill>
                </Path>
            </Grid>
        </Canvas>
"@
    } else { '' }

    $monXaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        WindowStyle="None"
        AllowsTransparency="True"
        Background="Transparent"
        Topmost="True"
        ShowInTaskbar="False"
        ShowActivated="False"
        Focusable="False"
        IsHitTestVisible="False"
        ResizeMode="NoResize"
        Left="0" Top="0" Width="100" Height="100">
    <Grid x:Name="RootGrid" Opacity="0" IsHitTestVisible="False">
        <Grid x:Name="VignetteHost" Opacity="0.88" IsHitTestVisible="False">
            <Rectangle Height="92" VerticalAlignment="Top">
                <Rectangle.Fill>
                    <LinearGradientBrush StartPoint="0,0" EndPoint="1,0" SpreadMethod="Repeat">
                        <LinearGradientBrush.RelativeTransform>
                            <TranslateTransform x:Name="TopFlowShift" X="0" Y="0"/>
                        </LinearGradientBrush.RelativeTransform>
                        <GradientStop x:Name="TF0" Color="#BB6ECEFF" Offset="0.0"/>
                        <GradientStop x:Name="TF1" Color="#BB4285F4" Offset="0.28"/>
                        <GradientStop x:Name="TF2" Color="#BB928BFC" Offset="0.58"/>
                        <GradientStop x:Name="TF3" Color="#BBEF7AEA" Offset="0.82"/>
                        <GradientStop x:Name="TF4" Color="#BB6ECEFF" Offset="1.0"/>
                    </LinearGradientBrush>
                </Rectangle.Fill>
                <Rectangle.OpacityMask>
                    <LinearGradientBrush StartPoint="0,0" EndPoint="0,1">
                        <GradientStop Color="#FF000000" Offset="0.0"/>
                        <GradientStop Color="#55000000" Offset="0.45"/>
                        <GradientStop Color="#00000000" Offset="1.0"/>
                    </LinearGradientBrush>
                </Rectangle.OpacityMask>
            </Rectangle>
            <Rectangle Height="92" VerticalAlignment="Bottom">
                <Rectangle.Fill>
                    <LinearGradientBrush StartPoint="0,0" EndPoint="1,0" SpreadMethod="Repeat">
                        <LinearGradientBrush.RelativeTransform>
                            <TranslateTransform x:Name="BotFlowShift" X="0" Y="0"/>
                        </LinearGradientBrush.RelativeTransform>
                        <GradientStop x:Name="BF0" Color="#BB6ECEFF" Offset="0.0"/>
                        <GradientStop x:Name="BF1" Color="#BB4285F4" Offset="0.28"/>
                        <GradientStop x:Name="BF2" Color="#BB928BFC" Offset="0.58"/>
                        <GradientStop x:Name="BF3" Color="#BBEF7AEA" Offset="0.82"/>
                        <GradientStop x:Name="BF4" Color="#BB6ECEFF" Offset="1.0"/>
                    </LinearGradientBrush>
                </Rectangle.Fill>
                <Rectangle.OpacityMask>
                    <LinearGradientBrush StartPoint="0,1" EndPoint="0,0">
                        <GradientStop Color="#FF000000" Offset="0.0"/>
                        <GradientStop Color="#55000000" Offset="0.45"/>
                        <GradientStop Color="#00000000" Offset="1.0"/>
                    </LinearGradientBrush>
                </Rectangle.OpacityMask>
            </Rectangle>
            <Rectangle Width="96" HorizontalAlignment="Left">
                <Rectangle.Fill>
                    <LinearGradientBrush StartPoint="0,0" EndPoint="0,1" SpreadMethod="Repeat">
                        <LinearGradientBrush.RelativeTransform>
                            <TranslateTransform x:Name="LeftFlowShift" X="0" Y="0"/>
                        </LinearGradientBrush.RelativeTransform>
                        <GradientStop x:Name="LF0" Color="#BB6ECEFF" Offset="0.0"/>
                        <GradientStop x:Name="LF1" Color="#BB4285F4" Offset="0.28"/>
                        <GradientStop x:Name="LF2" Color="#BB928BFC" Offset="0.58"/>
                        <GradientStop x:Name="LF3" Color="#BBEF7AEA" Offset="0.82"/>
                        <GradientStop x:Name="LF4" Color="#BB6ECEFF" Offset="1.0"/>
                    </LinearGradientBrush>
                </Rectangle.Fill>
                <Rectangle.OpacityMask>
                    <LinearGradientBrush StartPoint="0,0" EndPoint="1,0">
                        <GradientStop Color="#FF000000" Offset="0.0"/>
                        <GradientStop Color="#55000000" Offset="0.45"/>
                        <GradientStop Color="#00000000" Offset="1.0"/>
                    </LinearGradientBrush>
                </Rectangle.OpacityMask>
            </Rectangle>
            <Rectangle Width="96" HorizontalAlignment="Right">
                <Rectangle.Fill>
                    <LinearGradientBrush StartPoint="0,0" EndPoint="0,1" SpreadMethod="Repeat">
                        <LinearGradientBrush.RelativeTransform>
                            <TranslateTransform x:Name="RightFlowShift" X="0" Y="0"/>
                        </LinearGradientBrush.RelativeTransform>
                        <GradientStop x:Name="RF0" Color="#BB6ECEFF" Offset="0.0"/>
                        <GradientStop x:Name="RF1" Color="#BB4285F4" Offset="0.28"/>
                        <GradientStop x:Name="RF2" Color="#BB928BFC" Offset="0.58"/>
                        <GradientStop x:Name="RF3" Color="#BBEF7AEA" Offset="0.82"/>
                        <GradientStop x:Name="RF4" Color="#BB6ECEFF" Offset="1.0"/>
                    </LinearGradientBrush>
                </Rectangle.Fill>
                <Rectangle.OpacityMask>
                    <LinearGradientBrush StartPoint="1,0" EndPoint="0,0">
                        <GradientStop Color="#FF000000" Offset="0.0"/>
                        <GradientStop Color="#55000000" Offset="0.45"/>
                        <GradientStop Color="#00000000" Offset="1.0"/>
                    </LinearGradientBrush>
                </Rectangle.OpacityMask>
            </Rectangle>
        </Grid>

        <Grid x:Name="TextureHost" Opacity="0.45" IsHitTestVisible="False">
            <Grid.Resources>
                <DrawingBrush x:Key="DotPattern" TileMode="Tile" Viewport="0,0,8,8" ViewportUnits="Absolute">
                    <DrawingBrush.Transform>
                        <TranslateTransform x:Name="TexDrift" X="0" Y="0"/>
                    </DrawingBrush.Transform>
                    <DrawingBrush.Drawing>
                        <GeometryDrawing>
                            <GeometryDrawing.Brush>
                                <SolidColorBrush x:Name="DotTex" Color="#8893C5FD"/>
                            </GeometryDrawing.Brush>
                            <GeometryDrawing.Geometry>
                                <EllipseGeometry Center="2,2" RadiusX="0.75" RadiusY="0.75"/>
                            </GeometryDrawing.Geometry>
                        </GeometryDrawing>
                    </DrawingBrush.Drawing>
                </DrawingBrush>
            </Grid.Resources>
            <Rectangle Height="88" VerticalAlignment="Top" Fill="{StaticResource DotPattern}">
                <Rectangle.OpacityMask>
                    <LinearGradientBrush StartPoint="0,0" EndPoint="0,1">
                        <GradientStop Color="#FF000000" Offset="0.0"/>
                        <GradientStop Color="#55000000" Offset="0.45"/>
                        <GradientStop Color="#00000000" Offset="1.0"/>
                    </LinearGradientBrush>
                </Rectangle.OpacityMask>
            </Rectangle>
            <Rectangle Height="88" VerticalAlignment="Bottom" Fill="{StaticResource DotPattern}">
                <Rectangle.OpacityMask>
                    <LinearGradientBrush StartPoint="0,1" EndPoint="0,0">
                        <GradientStop Color="#FF000000" Offset="0.0"/>
                        <GradientStop Color="#55000000" Offset="0.45"/>
                        <GradientStop Color="#00000000" Offset="1.0"/>
                    </LinearGradientBrush>
                </Rectangle.OpacityMask>
            </Rectangle>
            <Rectangle Width="92" HorizontalAlignment="Left" Fill="{StaticResource DotPattern}">
                <Rectangle.OpacityMask>
                    <LinearGradientBrush StartPoint="0,0" EndPoint="1,0">
                        <GradientStop Color="#FF000000" Offset="0.0"/>
                        <GradientStop Color="#55000000" Offset="0.45"/>
                        <GradientStop Color="#00000000" Offset="1.0"/>
                    </LinearGradientBrush>
                </Rectangle.OpacityMask>
            </Rectangle>
            <Rectangle Width="92" HorizontalAlignment="Right" Fill="{StaticResource DotPattern}">
                <Rectangle.OpacityMask>
                    <LinearGradientBrush StartPoint="1,0" EndPoint="0,0">
                        <GradientStop Color="#FF000000" Offset="0.0"/>
                        <GradientStop Color="#55000000" Offset="0.45"/>
                        <GradientStop Color="#00000000" Offset="1.0"/>
                    </LinearGradientBrush>
                </Rectangle.OpacityMask>
            </Rectangle>
        </Grid>
        $tabMarkup
    </Grid>
</Window>
"@

    $win = [System.Windows.Markup.XamlReader]::Load([System.Xml.XmlReader]::Create([System.IO.StringReader]::new($monXaml)))
    $b = $Screen.Bounds
    $win.Add_SourceInitialized({
        $h = (New-Object System.Windows.Interop.WindowInteropHelper($win)).Handle
        [AgyPilotNative]::MakeClickThrough($h)
        try {
            Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class AgyDisplayAffinity { [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity); }' -ErrorAction SilentlyContinue
            [void][AgyDisplayAffinity]::SetWindowDisplayAffinity($h, 0x00000011)
        } catch {}
        [void][AgyPilotNative]::SetWindowPos($h, [AgyPilotNative]::HWND_TOPMOST, $b.X, $b.Y, $b.Width, $b.Height, [AgyPilotNative]::SWP_NOACTIVATE)
    }.GetNewClosure())

    $texHost = $win.FindName('TextureHost')
    $dotBrush = $texHost.Resources['DotPattern']
    return @{
        win        = $win
        root       = $win.FindName('RootGrid')
        vigHost    = $win.FindName('VignetteHost')
        topShift   = $win.FindName('TopFlowShift')
        botShift   = $win.FindName('BotFlowShift')
        leftShift  = $win.FindName('LeftFlowShift')
        rightShift = $win.FindName('RightFlowShift')
        flowStops  = @(
            @($win.FindName('TF0'), $win.FindName('TF1'), $win.FindName('TF2'), $win.FindName('TF3'), $win.FindName('TF4')),
            @($win.FindName('BF0'), $win.FindName('BF1'), $win.FindName('BF2'), $win.FindName('BF3'), $win.FindName('BF4')),
            @($win.FindName('LF0'), $win.FindName('LF1'), $win.FindName('LF2'), $win.FindName('LF3'), $win.FindName('LF4')),
            @($win.FindName('RF0'), $win.FindName('RF1'), $win.FindName('RF2'), $win.FindName('RF3'), $win.FindName('RF4'))
        )
        texHost    = $texHost
        texDrift   = $dotBrush.Transform
        dotTex     = $dotBrush.Drawing.Brush
        isPrimary  = $IncludeTab
    }
}

$ripXaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        WindowStyle="None"
        AllowsTransparency="True"
        Background="Transparent"
        Topmost="True"
        ShowInTaskbar="False"
        ShowActivated="False"
        Focusable="False"
        IsHitTestVisible="False"
        ResizeMode="NoResize"
        Left="-200" Top="-200" Width="80" Height="80">
    <Grid Width="80" Height="80" IsHitTestVisible="False">
        <Ellipse x:Name="ClickRipple" Width="50" Height="50" StrokeThickness="2" Opacity="0" RenderTransformOrigin="0.5,0.5">
            <Ellipse.RenderTransform>
                <ScaleTransform x:Name="RippleScale" ScaleX="0.3" ScaleY="0.3"/>
            </Ellipse.RenderTransform>
            <Ellipse.Stroke>
                <SolidColorBrush x:Name="RippleBrush" Color="#FF93C5FD"/>
            </Ellipse.Stroke>
        </Ellipse>
    </Grid>
</Window>
"@

$ripWin      = [System.Windows.Markup.XamlReader]::Load([System.Xml.XmlReader]::Create([System.IO.StringReader]::new($ripXaml)))
$ClickRipple = $ripWin.FindName('ClickRipple')
$RippleScale = $ripWin.FindName('RippleScale')
$RippleBrush = $ripWin.FindName('RippleBrush')

$script:ripHwnd = [IntPtr]::Zero
$ripWin.Add_SourceInitialized({
    $script:ripHwnd = (New-Object System.Windows.Interop.WindowInteropHelper($ripWin)).Handle
    [AgyPilotNative]::MakeClickThrough($script:ripHwnd)
    try { [void][AgyDisplayAffinity]::SetWindowDisplayAffinity($script:ripHwnd, 0x00000011) } catch {}
})

$script:monWindows = @()
$script:primaryEntry = $null
foreach ($scr in [System.Windows.Forms.Screen]::AllScreens) {
    $entry = New-MonitorVignetteWindow -Screen $scr -IncludeTab $scr.Primary
    $script:monWindows += $entry
    if ($scr.Primary) { $script:primaryEntry = $entry }
}
if (-not $script:primaryEntry) { $script:primaryEntry = $script:monWindows[0] }

$primaryWin     = $script:primaryEntry.win
$IslandScale    = $primaryWin.FindName('IslandScale')
$IslandMove     = $primaryWin.FindName('IslandMove')
$SparkleScale   = $primaryWin.FindName('SparkleScale')
$SparkleGradRot = $primaryWin.FindName('SparkleGradRot')
$SparkStop0     = $primaryWin.FindName('SparkStop0')
$SparkStop1     = $primaryWin.FindName('SparkStop1')
$SparkStop2     = $primaryWin.FindName('SparkStop2')
$StatusText     = $primaryWin.FindName('StatusText')
$TextMove       = $primaryWin.FindName('TextMove')
$TextShimmer    = $primaryWin.FindName('TextShimmer')
$StopButton     = $primaryWin.FindName('StopButton')
$LivingCard     = $primaryWin.FindName('LivingCard')
$LivingScale    = $primaryWin.FindName('LivingScale')
$LivingMove     = $primaryWin.FindName('LivingMove')
$LivingText     = $primaryWin.FindName('LivingText')
$LivingAuraStop = $primaryWin.FindName('LivingAuraStop')
$LivingDotScale = $primaryWin.FindName('LivingDotScale')
$LivingDotRot   = $primaryWin.FindName('LivingDotRot')
$LivingDotC0    = $primaryWin.FindName('LivingDotC0')
$LivingDotC1    = $primaryWin.FindName('LivingDotC1')
$LivingDotC2    = $primaryWin.FindName('LivingDotC2')
$VirtualCursor  = $primaryWin.FindName('VirtualCursor')
$VCurScale      = $primaryWin.FindName('VCurScale')
$VCurGradRot    = $primaryWin.FindName('VCurGradRot')
$VCurGlow       = $primaryWin.FindName('VCurGlow')
$VCurC0         = $primaryWin.FindName('VCurC0')
$VCurC1         = $primaryWin.FindName('VCurC1')
$VCurC2         = $primaryWin.FindName('VCurC2')

$themes = @{
    'working' = @{
        c0       = [System.Windows.Media.Color]::FromArgb(255, 110, 206, 255)
        c1       = [System.Windows.Media.Color]::FromArgb(255, 146, 139, 252)
        c2       = [System.Windows.Media.Color]::FromArgb(255, 239, 122, 234)
        vigEdge  = [System.Windows.Media.Color]::FromArgb(165, 29, 78, 216)
        dotTex   = [System.Windows.Media.Color]::FromArgb(135, 147, 197, 253)
    }
    'waiting' = @{
        c0       = [System.Windows.Media.Color]::FromArgb(255, 253, 224, 71)
        c1       = [System.Windows.Media.Color]::FromArgb(255, 251, 191, 36)
        c2       = [System.Windows.Media.Color]::FromArgb(255, 249, 115, 22)
        vigEdge  = [System.Windows.Media.Color]::FromArgb(160, 180, 83, 9)
        dotTex   = [System.Windows.Media.Color]::FromArgb(130, 253, 230, 138)
    }
    'success' = @{
        c0       = [System.Windows.Media.Color]::FromArgb(255, 110, 231, 183)
        c1       = [System.Windows.Media.Color]::FromArgb(255, 52, 211, 153)
        c2       = [System.Windows.Media.Color]::FromArgb(255, 45, 212, 191)
        vigEdge  = [System.Windows.Media.Color]::FromArgb(155, 5, 150, 105)
        dotTex   = [System.Windows.Media.Color]::FromArgb(130, 110, 231, 183)
    }
    'error' = @{
        c0       = [System.Windows.Media.Color]::FromArgb(255, 253, 164, 175)
        c1       = [System.Windows.Media.Color]::FromArgb(255, 251, 113, 133)
        c2       = [System.Windows.Media.Color]::FromArgb(255, 244, 63, 94)
        vigEdge  = [System.Windows.Media.Color]::FromArgb(165, 190, 18, 60)
        dotTex   = [System.Windows.Media.Color]::FromArgb(135, 253, 164, 175)
    }
}

$script:appliedState = ''
function Apply-Theme {
    param([string]$st)
    if ($st -eq $script:appliedState -or -not $themes.ContainsKey($st)) { return }
    $script:appliedState = $st
    $th = $themes[$st]
    $f0 = [System.Windows.Media.Color]::FromArgb(182, $th.c0.R, $th.c0.G, $th.c0.B)
    $f1 = [System.Windows.Media.Color]::FromArgb(182, $th.vigEdge.R, $th.vigEdge.G, $th.vigEdge.B)
    $f2 = [System.Windows.Media.Color]::FromArgb(182, $th.c1.R, $th.c1.G, $th.c1.B)
    $f3 = [System.Windows.Media.Color]::FromArgb(182, $th.c2.R, $th.c2.G, $th.c2.B)
    foreach ($m in $script:monWindows) {
        foreach ($row in $m.flowStops) {
            $row[0].Color = $f0; $row[1].Color = $f1; $row[2].Color = $f2; $row[3].Color = $f3; $row[4].Color = $f0
        }
        $m.dotTex.Color = $th.dotTex
    }
    $SparkStop0.Color = $th.c0; $SparkStop1.Color = $th.c1; $SparkStop2.Color = $th.c2
    $LivingDotC0.Color = $th.c0; $LivingDotC1.Color = $th.c1; $LivingDotC2.Color = $th.c2
    $LivingAuraStop.Color = $th.c0
    $VCurC0.Color = $th.c0; $VCurC1.Color = $th.c1; $VCurC2.Color = $th.c2
    $VCurGlow.Color = $th.c1
    $RippleBrush.Color = $th.c0
    # Virtual Gemini sparkle cursor replaces system cursor hijacking (user's real cursor stays untouched)
}

function Set-LivingStatusText {
    param([string]$NewText)
    if (-not $NewText -or $NewText -eq $StatusText.Text) { return }
    $StatusText.Text = $NewText
    $ease = New-Object System.Windows.Media.Animation.CubicEase
    $ease.EasingMode = [System.Windows.Media.Animation.EasingMode]::EaseOut
    $dur = [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(200))

    $tSlide = New-Object System.Windows.Media.Animation.DoubleAnimation(6.0, 0.0, $dur)
    $tSlide.EasingFunction = $ease
    $tFade = New-Object System.Windows.Media.Animation.DoubleAnimation(0.0, 1.0, $dur)
    $TextMove.BeginAnimation([System.Windows.Media.TranslateTransform]::YProperty, $tSlide)
    $StatusText.BeginAnimation([System.Windows.UIElement]::OpacityProperty, $tFade)

    $pop = New-Object System.Windows.Media.Animation.DoubleAnimation(0.97, 1.0, $dur)
    $pop.EasingFunction = $ease
    $IslandScale.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleXProperty, $pop)
    $IslandScale.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleYProperty, $pop)
}

$script:ripHalfPxX = 40
$script:ripHalfPxY = 40
$script:dpiScaleX = 1.0
$script:dpiScaleY = 1.0
$script:lastSayAt = 0
$script:lastCursorAt = 0
$script:vCurState = @{ active = $false; x = 0.0; y = 0.0; tx = 0.0; ty = 0.0; idleTicks = 0 }

function Move-VirtualCursorTarget {
    param([int]$PxX, [int]$PxY)
    if (-not $VirtualCursor) { return }
    $nx = ($PxX * $script:dpiScaleX) - $primaryWin.Left
    $ny = ($PxY * $script:dpiScaleY) - $primaryWin.Top
    if (-not $script:vCurState.active) {
        $script:vCurState.x = $nx; $script:vCurState.y = $ny
        [System.Windows.Controls.Canvas]::SetLeft($VirtualCursor, $nx - 15)
        [System.Windows.Controls.Canvas]::SetTop($VirtualCursor, $ny - 15)
        $VirtualCursor.Visibility = [System.Windows.Visibility]::Visible
        $ease = New-Object System.Windows.Media.Animation.CubicEase; $ease.EasingMode = 'EaseOut'
        $f = [System.Windows.Media.Animation.DoubleAnimation]::new(0.0, 1.0, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(220))); $f.EasingFunction = $ease
        $VirtualCursor.BeginAnimation([System.Windows.UIElement]::OpacityProperty, $f)
        $script:vCurState.active = $true
    }
    $script:vCurState.tx = $nx
    $script:vCurState.ty = $ny
    $script:vCurState.idleTicks = 0
    if (-not $livingTimer.IsEnabled) { $livingTimer.Start() }
}
$script:livingState = @{
    active  = $false
    phase   = 'idle'
    words   = @()
    wIdx    = 0
    wait    = 0
    holdMs  = 3600
    floatT  = 0.0
}

function Show-LivingCard {
    param([string]$Text, [string]$Pos = 'auto', [int]$PxX = 0, [int]$PxY = 0, [int]$DurMs = 3600)
    if (-not $Text -or -not $LivingCard) { return }

    $winW = if ($primaryWin.ActualWidth -gt 0) { $primaryWin.ActualWidth } else { 1280.0 }
    $winH = if ($primaryWin.ActualHeight -gt 0) { $primaryWin.ActualHeight } else { 720.0 }
    $pLeft = $primaryWin.Left
    $pTop  = $primaryWin.Top

    # Pre-measure with full text so placement is accurate and never jumps
    $LivingText.Text = $Text
    $LivingCard.Visibility = [System.Windows.Visibility]::Visible
    $LivingCard.Measure([System.Windows.Size]::new(440, 600))
    $cw = [Math]::Max(160.0, [Math]::Min(440.0, $LivingCard.DesiredSize.Width))
    $ch = [Math]::Max(58.0, $LivingCard.DesiredSize.Height)

    $margin = 36.0
    $topSafe = 86.0
    $tx = 0.0
    $ty = 0.0

    if ($PxX -gt 0 -or $PxY -gt 0) {
        $tx = ($PxX * $script:dpiScaleX) - $pLeft
        $ty = ($PxY * $script:dpiScaleY) - $pTop
    } else {
        switch ($Pos) {
            'center'       { $tx = ($winW - $cw) / 2.0; $ty = ($winH - $ch) / 2.0 }
            'bottom'       { $tx = ($winW - $cw) / 2.0; $ty = $winH - $ch - 76.0 }
            'top-left'     { $tx = $margin; $ty = $topSafe }
            'top-right'    { $tx = $winW - $cw - $margin; $ty = $topSafe }
            'bottom-left'  { $tx = $margin; $ty = $winH - $ch - 76.0 }
            'bottom-right' { $tx = $winW - $cw - $margin; $ty = $winH - $ch - 76.0 }
            default {
                # 'auto' or 'bottom': calm lower-center spot, cleanly away from cursor and top island
                $tx = ($winW - $cw) / 2.0
                $ty = $winH - $ch - 92.0
            }
            'cursor' {
                $pt = New-Object AgyPilotNative+POINT
                if ([AgyPilotNative]::GetCursorPos([ref]$pt)) {
                    $cx = ($pt.X * $script:dpiScaleX) - $pLeft
                    $cy = ($pt.Y * $script:dpiScaleY) - $pTop
                    $tx = if ($cx + $cw + 56.0 -le $winW) { $cx + 28.0 } else { $cx - $cw - 28.0 }
                    $ty = if ($cy + $ch + 68.0 -le $winH) { $cy + 22.0 } else { $cy - $ch - 22.0 }
                } else {
                    $tx = ($winW - $cw) / 2.0
                    $ty = $winH - $ch - 92.0
                }
            }
        }
    }

    $tx = [Math]::Max($margin, [Math]::Min($winW - $cw - $margin, $tx))
    $ty = [Math]::Max($topSafe, [Math]::Min($winH - $ch - 56.0, $ty))

    [System.Windows.Controls.Canvas]::SetLeft($LivingCard, $tx)
    [System.Windows.Controls.Canvas]::SetTop($LivingCard, $ty)

    $LivingText.Text = ''
    $script:livingState.active = $true
    $script:livingState.phase  = 'words'
    $script:livingState.words  = $Text.Split(' ')
    $script:livingState.wIdx   = 0
    $script:livingState.wait   = 6
    $script:livingState.holdMs = [Math]::Max(1200, $DurMs)
    $script:livingState.floatT = 0.0

    $LivingCard.BeginAnimation([System.Windows.UIElement]::OpacityProperty, $null)
    $LivingMove.BeginAnimation([System.Windows.Media.TranslateTransform]::YProperty, $null)
    $LivingScale.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleXProperty, $null)
    $LivingScale.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleYProperty, $null)

    $easeExp = New-Object System.Windows.Media.Animation.ExponentialEase
    $easeExp.EasingMode = [System.Windows.Media.Animation.EasingMode]::EaseOut
    $easeExp.Exponent = 6.0
    $easeBack = New-Object System.Windows.Media.Animation.BackEase
    $easeBack.EasingMode = [System.Windows.Media.Animation.EasingMode]::EaseOut
    $easeBack.Amplitude = 0.16

    $dFade = [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(220))
    $dSpring = [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(380))

    $LivingMove.Y = 0.0
    $fIn = [System.Windows.Media.Animation.DoubleAnimation]::new(0.0, 1.0, $dFade); $fIn.EasingFunction = $easeExp
    $mAnim = [System.Windows.Media.Animation.DoubleAnimation]::new(22.0, 0.0, $dSpring); $mAnim.EasingFunction = $easeBack
    $sxAnim = [System.Windows.Media.Animation.DoubleAnimation]::new(0.86, 1.0, $dSpring); $sxAnim.EasingFunction = $easeBack
    $syAnim = [System.Windows.Media.Animation.DoubleAnimation]::new(0.82, 1.0, $dSpring); $syAnim.EasingFunction = $easeBack

    $LivingCard.BeginAnimation([System.Windows.UIElement]::OpacityProperty, $fIn)
    $LivingMove.BeginAnimation([System.Windows.Media.TranslateTransform]::YProperty, $mAnim)
    $LivingScale.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleXProperty, $sxAnim)
    $LivingScale.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleYProperty, $syAnim)

    if (-not $livingTimer.IsEnabled) { $livingTimer.Start() }
}

$livingTimer = New-Object System.Windows.Threading.DispatcherTimer
$livingTimer.Interval = [TimeSpan]::FromMilliseconds(20)
$livingTimer.Add_Tick({
    $anyActive = $false
    if ($script:vCurState.active) {
        $anyActive = $true
        $VCurGradRot.Angle = ($VCurGradRot.Angle + 2.4) % 360
        $dx = $script:vCurState.tx - $script:vCurState.x
        $dy = $script:vCurState.ty - $script:vCurState.y
        if ([Math]::Abs($dx) -gt 0.4 -or [Math]::Abs($dy) -gt 0.4) {
            $script:vCurState.x += $dx * 0.22
            $script:vCurState.y += $dy * 0.22
            [System.Windows.Controls.Canvas]::SetLeft($VirtualCursor, $script:vCurState.x - 15)
            [System.Windows.Controls.Canvas]::SetTop($VirtualCursor, $script:vCurState.y - 15)
            $script:vCurState.idleTicks = 0
        } else {
            $script:vCurState.idleTicks++
            if ($script:vCurState.idleTicks -gt 160) {
                $script:vCurState.active = $false
                $ease = New-Object System.Windows.Media.Animation.SineEase; $ease.EasingMode = 'EaseInOut'
                $fOut = [System.Windows.Media.Animation.DoubleAnimation]::new(1.0, 0.0, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(320))); $fOut.EasingFunction = $ease
                $fOut.Add_Completed({ if (-not $script:vCurState.active) { $VirtualCursor.Visibility = [System.Windows.Visibility]::Collapsed } })
                $VirtualCursor.BeginAnimation([System.Windows.UIElement]::OpacityProperty, $fOut)
            }
        }
    }
    if (-not $script:livingState.active) {
        if (-not $anyActive) { $livingTimer.Stop() }
        return
    }
    $script:livingState.floatT += 0.048
    $breathe = 1.0 + 0.10 * [Math]::Sin($script:livingState.floatT * 1.2)
    $LivingDotScale.ScaleX = $breathe
    $LivingDotScale.ScaleY = $breathe
    $LivingDotRot.Angle = ($LivingDotRot.Angle + 1.0) % 360

    if ($script:livingState.phase -eq 'words') {
        $script:livingState.wait--
        if ($script:livingState.wait -le 0) {
            if ($script:livingState.wIdx -lt $script:livingState.words.Count) {
                $w = $script:livingState.words[$script:livingState.wIdx]
                $LivingText.Text = if ($script:livingState.wIdx -eq 0) { $w } else { $LivingText.Text + ' ' + $w }
                $script:livingState.wIdx++
                $script:livingState.wait = 4
            } else {
                $script:livingState.phase = 'hold'
                $script:livingState.wait = [int]($script:livingState.holdMs / 20)
            }
        }
        return
    }

    if ($script:livingState.phase -eq 'hold') {
        $script:livingState.wait--
        if ($script:livingState.wait -le 0) {
            $script:livingState.phase = 'out'
            $ease = New-Object System.Windows.Media.Animation.ExponentialEase
            $ease.EasingMode = [System.Windows.Media.Animation.EasingMode]::EaseIn
            $ease.Exponent = 3.5
            $dOut = [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(240))
            $fOut = [System.Windows.Media.Animation.DoubleAnimation]::new(1.0, 0.0, $dOut); $fOut.EasingFunction = $ease
            $yOut = [System.Windows.Media.Animation.DoubleAnimation]::new(0.0, 10.0, $dOut); $yOut.EasingFunction = $ease
            $sOut = [System.Windows.Media.Animation.DoubleAnimation]::new(1.0, 0.94, $dOut); $sOut.EasingFunction = $ease
            $fOut.Add_Completed({
                if ($script:livingState.phase -eq 'out') {
                    $LivingCard.Visibility = [System.Windows.Visibility]::Collapsed
                    $script:livingState.active = $false
                    $script:livingState.phase = 'idle'
                    if (-not $script:vCurState.active) { $livingTimer.Stop() }
                }
            })
            $LivingCard.BeginAnimation([System.Windows.UIElement]::OpacityProperty, $fOut)
            $LivingMove.BeginAnimation([System.Windows.Media.TranslateTransform]::YProperty, $yOut)
            $LivingScale.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleXProperty, $sOut)
            $LivingScale.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleYProperty, $sOut)
        }
    }
})

function Trigger-ClickRipple {
    if ($script:ripHwnd -eq [IntPtr]::Zero) { return }
    $pt = New-Object AgyPilotNative+POINT
    if ([AgyPilotNative]::GetCursorPos([ref]$pt)) {
        [void][AgyPilotNative]::SetWindowPos($script:ripHwnd, [AgyPilotNative]::HWND_TOPMOST, ($pt.X - $script:ripHalfPxX), ($pt.Y - $script:ripHalfPxY), 0, 0, ([AgyPilotNative]::SWP_NOSIZE -bor [AgyPilotNative]::SWP_NOACTIVATE))
        $dur = [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(260))
        $ease = New-Object System.Windows.Media.Animation.CubicEase
        $ease.EasingMode = [System.Windows.Media.Animation.EasingMode]::EaseOut

        $scaleAnim = New-Object System.Windows.Media.Animation.DoubleAnimation(0.35, 1.55, $dur)
        $scaleAnim.EasingFunction = $ease
        $opAnim = New-Object System.Windows.Media.Animation.DoubleAnimation(0.85, 0.0, $dur)

        $RippleScale.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleXProperty, $scaleAnim)
        $RippleScale.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleYProperty, $scaleAnim)
        $ClickRipple.BeginAnimation([System.Windows.UIElement]::OpacityProperty, $opAnim)
        if ($script:vCurState.active -and $VCurScale) {
            $sq = New-Object System.Windows.Media.Animation.DoubleAnimation(0.78, 1.0, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(180)))
            $sq.EasingFunction = $ease
            $VCurScale.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleXProperty, $sq)
            $VCurScale.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleYProperty, $sq)
        }
    }
}

function Close-AllWindows {
    $pollTimer.Stop()
    if ($livingTimer) { $livingTimer.Stop() }
    [AgyPilotNative]::RestoreSystemCursors()
    if (Test-Path $PidFile) { Remove-Item -LiteralPath $PidFile -Force -ErrorAction SilentlyContinue }
    $ripWin.Close()
    foreach ($m in $script:monWindows) { if (-not $m.isPrimary) { $m.win.Close() } }
    $primaryWin.Close()
}

function Start-FadeOutAndClose {
    $dur = [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(200))
    $slideOut = New-Object System.Windows.Media.Animation.DoubleAnimation(-60.0, $dur)
    $IslandMove.BeginAnimation([System.Windows.Media.TranslateTransform]::YProperty, $slideOut)
    foreach ($m in $script:monWindows) {
        $fade = New-Object System.Windows.Media.Animation.DoubleAnimation(0.0, $dur)
        if ($m.isPrimary) { $fade.Add_Completed({ Close-AllWindows }) }
        $m.root.BeginAnimation([System.Windows.UIElement]::OpacityProperty, $fade)
    }
}

$script:stopping = $false
$script:cancelled = $false
$script:lastUpdateMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
$script:lastFileTicks = 0
$script:lastRippleAt = 0
$script:hotkeyWasDown = $false
$script:lmbWasDown = $false

function Invoke-UserCancel {
    if ($script:cancelled -or $script:stopping) { return }
    $script:cancelled = $true
    Set-LivingStatusText 'Durduruldu'
    Apply-Theme 'error'
    [System.IO.File]::WriteAllText($CancelFile, ([DateTimeOffset]::UtcNow.ToString('o')), [System.Text.Encoding]::UTF8)
    Write-HudState -Msg 'Durduruldu' -St 'error'
    $script:stopAt = [DateTime]::UtcNow.AddMilliseconds(500)
}

# Fast 45ms poll timer with zero-disk-read mtime guard!
$script:lastFrameAt = [DateTime]::MinValue
$pollTimer = New-Object System.Windows.Threading.DispatcherTimer
$pollTimer.Interval = [TimeSpan]::FromMilliseconds(45)
$pollTimer.Add_Tick({
    $lmbDown = ([AgyPilotNative]::GetAsyncKeyState(0x01) -band 0x8000) -ne 0
    if ($lmbDown -and -not $script:lmbWasDown) {
        Trigger-ClickRipple
        if (-not $script:cancelled -and -not $script:stopping -and $StopButton -and $StopButton.IsVisible) {
            try {
                $pt = New-Object AgyPilotNative+POINT
                if ([AgyPilotNative]::GetCursorPos([ref]$pt)) {
                    $tl = $StopButton.PointToScreen([System.Windows.Point]::new(0, 0))
                    $br = $StopButton.PointToScreen([System.Windows.Point]::new($StopButton.ActualWidth, $StopButton.ActualHeight))
                    if ($pt.X -ge $tl.X -and $pt.X -le $br.X -and $pt.Y -ge $tl.Y -and $pt.Y -le $br.Y) {
                        Invoke-UserCancel
                    }
                }
            } catch {}
        }
    }
    $script:lmbWasDown = $lmbDown

    if (-not $script:cancelled -and -not $script:stopping) {
        $ctrlDown  = ([AgyPilotNative]::GetAsyncKeyState(0x11) -band 0x8000) -ne 0
        $shiftDown = ([AgyPilotNative]::GetAsyncKeyState(0x10) -band 0x8000) -ne 0
        $sDown     = ([AgyPilotNative]::GetAsyncKeyState(0x53) -band 0x8000) -ne 0
        $comboDown = $ctrlDown -and $shiftDown -and $sDown
        if ($comboDown -and -not $script:hotkeyWasDown) { Invoke-UserCancel }
        $script:hotkeyWasDown = $comboDown
    }

    if ($script:cancelled -and -not $script:stopping -and $script:stopAt -and [DateTime]::UtcNow -ge $script:stopAt) {
        $script:stopping = $true
        Start-FadeOutAndClose
        return
    }

    if (-not $script:cancelled -and -not $script:stopping -and ([DateTime]::UtcNow - $script:lastFrameAt).TotalMilliseconds -ge 500) {
        $script:lastFrameAt = [DateTime]::UtcNow
        try {
            [void][AgyPilotNative]::CapturePrimaryScreen($LiveFrameTmp, 0, 0, 0, 0, 1280)
            if (Test-Path $LiveFrameTmp) { Move-Item -LiteralPath $LiveFrameTmp -Destination $LiveFrameFile -Force }
        } catch {}
    }

    if (-not $script:cancelled -and -not $script:stopping -and (Test-Path $StateFile)) {
        $ticks = [System.IO.File]::GetLastWriteTimeUtc($StateFile).Ticks
        if ($ticks -ne $script:lastFileTicks) {
            $script:lastFileTicks = $ticks
            try {
                $raw = [System.IO.File]::ReadAllText($StateFile, [System.Text.Encoding]::UTF8)
                $data = $raw | ConvertFrom-Json
                if ($data.message -and $data.message -ne $StatusText.Text) { Set-LivingStatusText $data.message }
                if ($data.rippleAt -and [long]$data.rippleAt -gt $script:lastRippleAt) {
                    $script:lastRippleAt = [long]$data.rippleAt
                    Trigger-ClickRipple
                }
                if ($data.cursorAt -and [long]$data.cursorAt -gt $script:lastCursorAt -and $null -ne $data.cursorX -and $null -ne $data.cursorY) {
                    $script:lastCursorAt = [long]$data.cursorAt
                    Move-VirtualCursorTarget -PxX ([int]$data.cursorX) -PxY ([int]$data.cursorY)
                }
                if ($data.sayAt -and [long]$data.sayAt -gt $script:lastSayAt -and $data.say) {
                    $script:lastSayAt = [long]$data.sayAt
                    $sPos = if ($data.sayPos) { [string]$data.sayPos } else { 'auto' }
                    $sX   = if ($null -ne $data.sayX) { [int]$data.sayX } else { 0 }
                    $sY   = if ($null -ne $data.sayY) { [int]$data.sayY } else { 0 }
                    $sDur = if ($null -ne $data.sayDurationMs) { [int]$data.sayDurationMs } else { 3600 }
                    Show-LivingCard -Text ([string]$data.say) -Pos $sPos -PxX $sX -PxY $sY -DurMs $sDur
                }
                if ($data.state -eq 'stopping') {
                    $script:stopping = $true
                    Start-FadeOutAndClose
                    return
                } elseif ($data.state) {
                    Apply-Theme $data.state
                }
                if ($data.updatedAt -and [long]$data.updatedAt -gt $script:lastUpdateMs) { $script:lastUpdateMs = [long]$data.updatedAt }
            } catch {}
        }
    }

    if (-not $script:stopping) {
        $ageMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() - $script:lastUpdateMs
        if ($ageMs -gt 600000) {
            $script:stopping = $true
            Close-AllWindows
        }
    }
})

$primaryWin.Add_Loaded({
    $src = [System.Windows.PresentationSource]::FromVisual($primaryWin)
    if ($src -and $src.CompositionTarget) {
        $dx = $src.CompositionTarget.TransformFromDevice.M11
        $dy = $src.CompositionTarget.TransformFromDevice.M22
        $script:dpiScaleX = $dx
        $script:dpiScaleY = $dy
        $script:ripHalfPxX = [int][Math]::Round(40.0 / $dx)
        $script:ripHalfPxY = [int][Math]::Round(40.0 / $dy)
    }

    foreach ($m in $script:monWindows) { if (-not $m.isPrimary) { $m.win.Show() } }
    $ripWin.Show()
    Apply-Theme 'working'

    $easeOut = New-Object System.Windows.Media.Animation.CubicEase
    $easeOut.EasingMode = [System.Windows.Media.Animation.EasingMode]::EaseOut
    $fadeIn = New-Object System.Windows.Media.Animation.DoubleAnimation(0.0, 1.0, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(240)))
    $fadeIn.EasingFunction = $easeOut

    $sineEase = New-Object System.Windows.Media.Animation.SineEase
    $sineEase.EasingMode = [System.Windows.Media.Animation.EasingMode]::EaseInOut
    $vigBreath = New-Object System.Windows.Media.Animation.DoubleAnimation(0.58, 1.0, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(2400)))
    $vigBreath.EasingFunction = $sineEase
    $vigBreath.AutoReverse = $true
    $vigBreath.RepeatBehavior = [System.Windows.Media.Animation.RepeatBehavior]::Forever

    $flowDur = [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(5200))
    $flowFwd = New-Object System.Windows.Media.Animation.DoubleAnimation(0.0, 1.0, $flowDur)
    $flowFwd.RepeatBehavior = [System.Windows.Media.Animation.RepeatBehavior]::Forever
    $flowRev = New-Object System.Windows.Media.Animation.DoubleAnimation(1.0, 0.0, $flowDur)
    $flowRev.RepeatBehavior = [System.Windows.Media.Animation.RepeatBehavior]::Forever

    $driftAnim = New-Object System.Windows.Media.Animation.DoubleAnimation(0.0, 16.0, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(4200)))
    $driftAnim.RepeatBehavior = [System.Windows.Media.Animation.RepeatBehavior]::Forever
    $texPulse = New-Object System.Windows.Media.Animation.DoubleAnimation(0.30, 0.60, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(2400)))
    $texPulse.EasingFunction = $sineEase
    $texPulse.AutoReverse = $true
    $texPulse.RepeatBehavior = [System.Windows.Media.Animation.RepeatBehavior]::Forever

    foreach ($m in $script:monWindows) {
        $m.root.BeginAnimation([System.Windows.UIElement]::OpacityProperty, $fadeIn)
        $m.vigHost.BeginAnimation([System.Windows.UIElement]::OpacityProperty, $vigBreath)
        $m.topShift.BeginAnimation([System.Windows.Media.TranslateTransform]::XProperty, $flowFwd)
        $m.rightShift.BeginAnimation([System.Windows.Media.TranslateTransform]::YProperty, $flowFwd)
        $m.botShift.BeginAnimation([System.Windows.Media.TranslateTransform]::XProperty, $flowRev)
        $m.leftShift.BeginAnimation([System.Windows.Media.TranslateTransform]::YProperty, $flowRev)
        $m.texDrift.BeginAnimation([System.Windows.Media.TranslateTransform]::XProperty, $driftAnim)
        $m.texDrift.BeginAnimation([System.Windows.Media.TranslateTransform]::YProperty, $driftAnim)
        $m.texHost.BeginAnimation([System.Windows.UIElement]::OpacityProperty, $texPulse)
    }

    $slideIn = New-Object System.Windows.Media.Animation.DoubleAnimation(-60.0, 0.0, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(260)))
    $slideIn.EasingFunction = $easeOut
    $IslandMove.BeginAnimation([System.Windows.Media.TranslateTransform]::YProperty, $slideIn)

    $rotAnim = New-Object System.Windows.Media.Animation.DoubleAnimation(0.0, 360.0, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(3200)))
    $rotAnim.RepeatBehavior = [System.Windows.Media.Animation.RepeatBehavior]::Forever
    $SparkleGradRot.BeginAnimation([System.Windows.Media.RotateTransform]::AngleProperty, $rotAnim)

    $pulse = New-Object System.Windows.Media.Animation.DoubleAnimation(0.90, 1.10, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(1500)))
    $pulse.EasingFunction = $sineEase
    $pulse.AutoReverse = $true
    $pulse.RepeatBehavior = [System.Windows.Media.Animation.RepeatBehavior]::Forever
    $SparkleScale.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleXProperty, $pulse)
    $SparkleScale.BeginAnimation([System.Windows.Media.ScaleTransform]::ScaleYProperty, $pulse)

    $shimmer = New-Object System.Windows.Media.Animation.DoubleAnimation(-0.5, 1.5, [System.Windows.Duration]::new([TimeSpan]::FromMilliseconds(2200)))
    $shimmer.RepeatBehavior = [System.Windows.Media.Animation.RepeatBehavior]::Forever
    $TextShimmer.BeginAnimation([System.Windows.Media.TranslateTransform]::XProperty, $shimmer)

    $pollTimer.Start()
})

try {
    [void]$primaryWin.ShowDialog()
} finally {
    [AgyPilotNative]::RestoreSystemCursors()
}
