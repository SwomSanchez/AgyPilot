<p align="center">
  <img src="./logo.svg" width="80" height="80" alt="AgyPilot Logo" />
</p>

<h1 align="center">AgyPilot</h1>

<p align="center">
  Autonomous Windows/Linux/macOS computer-use skill for Antigravity &amp; AI coding agents — terminal, files, UI Automation, and a live frosted-glass overlay.
</p>

---

## Features

- **Autonomous operating loop:** Understand → Explore → Plan → Act → Verify → Report.
- **Safety tiers:** Green (read-only), Yellow (reversible), Red (explicit confirmation required), and strict secret/privacy protection.
- **Cross-platform:** Windows (PowerShell), macOS, and Linux workflows.
- **Windows Visual Overlay & Native Engine (`scripts/agypilot.ps1` + `AgyPilotNative.dll`):**
  - Animated screen-edge vignette & frosted-glass status island (`Thinking...` / `Düşünüyor...` auto-localized).
  - Deterministic Windows UI Automation (`uiinvoke`, `uiset`, `guard`, `waitwindow`).
  - Single-process `batch` runner, native Unicode `SendInput`, `gridshot`, and `Ctrl+Shift+S` / Stop button cancellation.

## Installation

Clone directly into your Antigravity skills directory:

### Windows (PowerShell)
```powershell
git clone https://github.com/SwomSanchez/AgyPilot.git "$env:USERPROFILE\.gemini\config\skills\agypilot"
```

### macOS / Linux
```bash
git clone https://github.com/SwomSanchez/AgyPilot.git ~/.gemini/config/skills/agypilot
```

## Updating

```bash
cd ~/.gemini/config/skills/agypilot
git pull
```

## Usage

Invoke `/agypilot` in Antigravity or let the agent activate it automatically when you ask it to perform real work on your machine.

## License

[MIT](./LICENSE)
