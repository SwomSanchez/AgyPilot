# Browser, Desktop GUI & Visual Vignette Overlay

Use the terminal/API first when faster and deterministic. Use the browser or Windows GUI/Overlay when the task is visual, interactive, or needs live visual feedback.

## Visual Vignette Overlay (Windows)

Activate the animated screen-edge vignette & top-bezel status tab for noticeable actions on Windows. It is **click-through**, never steals focus, and auto-exits after 10 minutes if forgotten.

Script path: `$env:USERPROFILE\.gemini\config\skills\agypilot\scripts\agypilot.ps1` (backed by pre-compiled `AgyPilotNative.dll` for ~12ms startup, native Unicode `SendInput`, and zero `csc.exe` recompile overhead).

```powershell
$ap = "$env:USERPROFILE\.gemini\config\skills\agypilot\scripts\agypilot.ps1"

# 1. Start overlay daemon (IsDaemon: true) for multi-monitor vignette, animated hardware cursor & Stop button
# 2. Inspect windows, deterministic UIA actions, window control, & grid-annotated targeting
powershell -NoProfile -ExecutionPolicy Bypass -File $ap -Action windows
powershell -NoProfile -ExecutionPolicy Bypass -File $ap -Action maximize -WindowTitle "Paint"
powershell -NoProfile -ExecutionPolicy Bypass -File $ap -Action waitwindow -WindowTitle "Paint" -TimeoutMs 3000
powershell -NoProfile -ExecutionPolicy Bypass -File $ap -Action guard -ExpectedTitle "Paint"
powershell -NoProfile -ExecutionPolicy Bypass -File $ap -Action ui -WindowTitle "Paint"
powershell -NoProfile -ExecutionPolicy Bypass -File $ap -Action uiinvoke -WindowTitle "Paint" -ElementName "Edit colors"
powershell -NoProfile -ExecutionPolicy Bypass -File $ap -Action uiset -WindowTitle "Edit colors" -ElementName "Red" -Text "210"
powershell -NoProfile -ExecutionPolicy Bypass -File $ap -Action drag -X 400 -Y 400 -X2 700 -Y2 400 -GlideMs 150
powershell -NoProfile -ExecutionPolicy Bypass -File $ap -Action scroll -X 600 -Y 500 -Delta -240
powershell -NoProfile -ExecutionPolicy Bypass -File $ap -Action waitchange -TimeoutMs 1500
powershell -NoProfile -ExecutionPolicy Bypass -File $ap -Action gridshot -OutPath "$env:TEMP\grid.png" -MaxWidth 1280 -GridStep 100
powershell -NoProfile -ExecutionPolicy Bypass -File $ap -Action polylines -StepsFile "$env:TEMP\strokes.json"

# 3. High-detail artwork/portrait planning (100% native C# inside AgyPilotNative.dll, zero Python!)
powershell -NoProfile -ExecutionPolicy Bypass -File $ap -Action paintplan -ImagePath "$env:TEMP\ref.png" -X 720 -Y 310 -W 480 -H 580 -Colors 14 -OutPath "$env:TEMP\plan.json"

# 4. Living floating message card (no header, no timer bar; anywhere on screen)
powershell -NoProfile -ExecutionPolicy Bypass -File $ap -Action say -Message "Buradayım — bir şey sorman yeterli." -Position auto -DurationMs 3600
# Supported -Position values: auto (near cursor), cursor, center, bottom, top-left, top-right, bottom-left, bottom-right, or explicit -X / -Y

# 5. Prefer single-process -Action batch -StepsFile for multi-step GUI workflows (10x faster, zero re-spawn overhead!)
# Supported batch ops: launch, focus, maximize, waitwindow, guard, ui, uiclick, uiinvoke, uiset, move, click, drag, scroll, type, hotkey, waitchange, polylines, status, say, sleep, screenshot, gridshot
# Guard fields on any step: expectedTitle (aborts with ABORTED_GUARD: MODAL_OPEN:... or FOREGROUND_MISMATCH:... if blocked), allowModal=$true
$steps = @(
  @{ action='launch'; target='C:\Windows\System32\notepad.exe'; message='Opening Notepad...' },
  @{ action='waitwindow'; title='Notepad'; timeoutMs=3000 },
  @{ action='maximize'; title='Notepad'; expectedTitle='Notepad' },
  @{ action='type';   text='Fast Unicode text: ğüşiöç!'; expectedTitle='Notepad'; message='Typing...' },
  @{ action='hotkey'; keys='ctrl+a'; message='Selecting...' },
  @{ action='waitchange'; timeoutMs=1000 },
  @{ action='status'; state='success'; message='Done!' }
) | ConvertTo-Json -Compress
[System.IO.File]::WriteAllText("$env:TEMP\agy-batch.json", $steps, [System.Text.Encoding]::UTF8)
powershell -NoProfile -ExecutionPolicy Bypass -File $ap -Action batch -StepsFile "$env:TEMP\agy-batch.json"
```

## Overlay & GUI Rules

- **Deterministic UIA first**: Prefer `uiinvoke` (Invoke/Toggle/SelectionItem patterns with click fallback) and `uiset` (Value/RangeValue patterns with Ctrl+A + Unicode fallback) over blind coordinate clicks when interacting with buttons, checkboxes, sliders, and text fields.
- **Wait, don't guess**: Use `waitwindow` (or `gone=$true` to wait for a modal/dialog to close) instead of arbitrary `sleepMs`. Use `waitchange` to confirm pixel-level UI updates before proceeding.
- **Pixel-accurate visual targeting**: When coordinates are needed (custom canvases, unlabeled controls), take one `gridshot` (`-GridStep 100`) to read exact screen-space pixel coordinates on the first try.
- **High-detail curved drawing**: For Paint/canvas artwork, generate layers natively via `-Action paintplan` (zero Python dependency; `14px` base + `7px` midtone + `3px` detail layers) and execute via `polylines` (`{coords:[packed], delayMs:1}`).
- **Zero blind actions**: Always pass `expectedTitle` in `batch` steps (or run `-Action guard -ExpectedTitle "..."`) before clicking, typing, dragging, or drawing. On `ABORTED_GUARD: MODAL_OPEN:...`, immediately inspect the modal with `-Action ui` (which auto-targets the active popup without hanging WinUI3) and resolve it before continuing.
- **Minimal turns & fast verification**: Batch related steps into a single `-StepsFile`; only take `screenshot`/`gridshot` when visual pixel inspection is actually required.
- Always invoke with `-ExecutionPolicy Bypass`.
- On Windows, `run_command` kills child processes when the command exits unless launched as `IsDaemon: true` or via `Start-Process explorer.exe "<target>"`. To keep the overlay alive across turns/commands, start `-Action _overlay` with `IsDaemon: true` (and write `$env:TEMP\agypilot.json` for status updates), and launch persistent GUI apps like Chrome via `Start-Process explorer.exe "<url_or_app>"`.
- Always call `-Action stop` (or write `state="stopping"` to `$env:TEMP\agypilot.json`) when the task finishes or fails.
- In multi-step loops, check `Test-Path "$env:TEMP\agypilot.cancel"` — if present, the user pressed `Ctrl+Shift+S` (or clicked the Stop button) to abort, so stop cleanly and report the cancellation.

## Browser Automation

- Navigate deliberately; after each action re-observe the page (screenshot/DOM) before the next.
- Prefer stable selectors (ids, roles, labels, text) over pixel coordinates.
- For forms: fill, then verify values before submitting. Submitting/purchasing/sending/deleting = 🔴.
- Do not enter or store passwords/2FA codes yourself; ask the user to log in, then continue. Do not bypass CAPTCHAs.
- Capture evidence of the final state and close what you opened when done.
