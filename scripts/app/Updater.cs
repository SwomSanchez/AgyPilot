using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace AgyPilotApp {
    partial class Program {
        private static bool _updateConfirmActive = false;
        private static bool _updateChecking = false;

        static string GetRepoRoot() {
            try {
                string exeDir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
                var scriptsDir = Directory.GetParent(exeDir);
                if (scriptsDir != null && scriptsDir.Parent != null) {
                    string root = scriptsDir.Parent.FullName;
                    if (Directory.Exists(Path.Combine(root, ".git"))) return root;
                }
            } catch { }
            return null;
        }

        static string RunGit(string repoRoot, string args, int timeoutMs, out int exitCode) {
            exitCode = -1;
            try {
                var psi = new ProcessStartInfo {
                    FileName = "git",
                    Arguments = "-C \"" + repoRoot + "\" " + args,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var proc = Process.Start(psi)) {
                    string output = proc.StandardOutput.ReadToEnd();
                    if (!proc.WaitForExit(timeoutMs)) {
                        try { proc.Kill(); } catch { }
                        return "";
                    }
                    exitCode = proc.ExitCode;
                    return (output ?? "").Trim();
                }
            } catch {
                return "";
            }
        }

        static void ScheduleStartupUpdateCheck() {
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };
            t.Tick += (s, e) => {
                t.Stop();
                CheckForUpdatesAsync(false);
            };
            t.Start();
        }

        static void CheckForUpdatesAsync(bool manual) {
            if (_updateChecking) return;
            string repo = GetRepoRoot();
            bool tr = _cfg.Lang == "tr";
            if (repo == null) {
                if (manual) ShowSmartCard(tr ? "Git deposu bulunamadı." : "Git repository not found.", 3200, -1, -1);
                return;
            }
            _updateChecking = true;
            ThreadPool.QueueUserWorkItem(_ => {
                try {
                    int code;
                    RunGit(repo, "fetch origin main --quiet", 12000, out code);
                    if (code != 0) {
                        if (manual) {
                            Application.Current.Dispatcher.BeginInvoke(new Action(() => {
                                ApplyOverlayTheme("error");
                                ShowSmartCard(tr ? "Güncelleme kontrolü başarısız (bağlantı yok?)." : "Update check failed (offline?).", 3600, -1, -1);
                            }));
                        }
                        return;
                    }

                    string behindStr = RunGit(repo, "rev-list --count HEAD..origin/main", 5000, out code);
                    int behind = 0;
                    int.TryParse(behindStr, out behind);

                    if (behind <= 0) {
                        if (manual) {
                            Application.Current.Dispatcher.BeginInvoke(new Action(() => {
                                ApplyOverlayTheme("success");
                                FlashStateTheme("success", 520);
                                ShowSmartCard(tr ? "AgyPilot güncel." : "AgyPilot is up to date.", 2800, -1, -1);
                            }));
                        }
                        return;
                    }

                    string dirty = RunGit(repo, "status --porcelain", 5000, out code);
                    string latestMsg = RunGit(repo, "log -n 1 --format=%s origin/main", 5000, out code);
                    if (!string.IsNullOrEmpty(dirty)) {
                        Application.Current.Dispatcher.BeginInvoke(new Action(() => {
                            ShowSmartCard(
                                tr
                                    ? string.Format("{0} yeni commit var ama yerelde kaydedilmemiş değişiklik olduğu için otomatik güncellenmedi.", behind)
                                    : string.Format("{0} new commit(s) available, skipped because local changes exist.", behind),
                                4600, -1, -1);
                        }));
                        return;
                    }

                    Application.Current.Dispatcher.BeginInvoke(new Action(() => {
                        _updateConfirmActive = true;
                        string title = tr
                            ? string.Format("Güncelleme var ({0} yeni commit). Kurulsun mu?", behind)
                            : string.Format("Update available ({0} new commit(s)). Install now?", behind);
                        ShowConfirm(title, latestMsg);
                    }));
                } finally {
                    _updateChecking = false;
                }
            });
        }

        static void ApplyUpdateAndRestart() {
            string repo = GetRepoRoot();
            if (repo == null) return;
            string buildScript = Path.Combine(repo, "scripts", "app", "build.ps1");
            string exePath = Path.Combine(repo, "scripts", "app", "AgyPilot.exe");
            // Detached updater waits briefly for this process to exit, pulls, rebuilds, and relaunches!
            string psCmd =
                "Start-Sleep -Milliseconds 600; " +
                "git -C '" + repo.Replace("'", "''") + "' pull origin main; " +
                "if ($LASTEXITCODE -eq 0) { " +
                "  & '" + buildScript.Replace("'", "''") + "'; " +
                "  if (Test-Path '" + exePath.Replace("'", "''") + "') { Start-Process -FilePath '" + exePath.Replace("'", "''") + "' } " +
                "}";
            try {
                Process.Start(new ProcessStartInfo {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command \"" + psCmd + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                Application.Current.Shutdown();
            } catch {
                ApplyOverlayTheme("error");
                FlashStateTheme("error", 520);
                ShowSmartCard(_cfg.Lang == "tr" ? "Güncelleyici başlatılamadı." : "Could not launch updater.", 3600, -1, -1);
            }
        }
    }
}
