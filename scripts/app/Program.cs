using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace AgyPilotApp {
    partial class Program {
        private static Mutex _mutex;
        private static readonly string TempDir = System.IO.Path.GetTempPath();
        private static readonly string StateFile = System.IO.Path.Combine(TempDir, "agypilot.json");
        private static readonly string PromptFile = System.IO.Path.Combine(TempDir, "agypilot_prompt.json");
        private static readonly string ConfirmFile = System.IO.Path.Combine(TempDir, "agypilot_confirm.json");
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        private static AgyConfig _cfg = new AgyConfig();
        private static Window _overlayWin;
        private static Window _islandWin;
        private static Window _cardCloseWin;
        private static bool _cardSticky = false;
        private static bool _cardDragging = false;
        private static Win32.POINT _cardDragStartCur;
        private static double _cardDragStartL = 0, _cardDragStartT = 0;
        private static Forms.NotifyIcon _trayIcon;
        private static Window _trayMenuWin;
        private static TextBlock _trayToggleLabel;
        private static ScaleTransform _trayMenuScale;
        private static TranslateTransform _trayMenuMove;

        // Overlay visuals
        private static Canvas _stage;
        private static Canvas _annotLayer;
        private static Grid _vigHost;
        private static Grid _texHost;
        private static TranslateTransform _texDrift;
        private static SolidColorBrush _texDotBrush;
        private static List<GradientStop[]> _vigFlowStops = new List<GradientStop[]>();
        private static TranslateTransform _topFlowShift, _botFlowShift, _leftFlowShift, _rightFlowShift;
        private static DispatcherTimer _themeResetTimer;
        private static Grid _livingCard;
        private static Grid _livingShell;
        private static ScaleTransform _shellScale;
        private static Grid _livingLogoHost;
        private static ScaleTransform _logoPopScale;
        private static ScaleTransform _cardScale;
        private static TranslateTransform _cardMove;
        private static TextBlock _livingText;
        private static ScaleTransform _livingDotScale;
        private static RotateTransform _livingDotRot;
        private static RotateTransform _livingDotSpin;
        private static GradientStop _livingDotC0, _livingDotC1, _livingDotC2, _livingAuraStop;
        private static Ellipse _livingAura;
        private static Grid _vCursor;
        private static ScaleTransform _vCurScale;
        private static RotateTransform _vCurGradRot;
        private static DropShadowEffect _vCurGlow;
        private static GradientStop _vCurC0, _vCurC1, _vCurC2;
        private static Ellipse _ripple;
        private static ScaleTransform _rippleScale;

        // Island visuals
        private static Border _islandPill;
        private static Grid _islandLeftSlot;
        private static Grid _islandSparkHost;
        private static Grid _islandSpinnerHost;
        private static Border _sendBtn;
        private static System.Windows.Shapes.Path _sendArrow;
        private static TextBlock _promptPlaceholder;
        private static Grid _restRow;
        private static TextBlock _hintText;
        private static Grid _composerRow;
        private static TextBox _promptBox;
        private static Grid _workingRow;
        private static Grid _confirmRow;
        private static TextBlock _confirmText;
        private static Border _confirmDetailBox;
        private static TextBlock _confirmDetailText;
        private static TranslateTransform _confirmMove;
        private static long _lastConfirmAt = 0;
        private static RotateTransform _spinnerRot;
        private static TextBlock _workingText;
        private static TranslateTransform _shimmerMove;
        private static double _shimmerT = 0;
        private static RotateTransform _islandSparkRot;
        private static ScaleTransform _islandSparkScale;
        private static GradientStop _iSpark0, _iSpark1, _iSpark2;
        private static TranslateTransform _restMove, _composerMove, _workingMove;

        // State
        private static bool _composerOpen = false;
        private static bool _isWorking = false;
        private static bool _islandCustomPos = false;
        private static bool _isDraggingIsland = false;
        private static bool _islandMovedDuringDrag = false;
        private static Win32.POINT _dragStartCursor;
        private static double _dragStartLeft = 0, _dragStartTop = 0;
        private static double _targetPillHeight = 42;
        private static StackPanel _composerActions;
        private static readonly string CancelFile = System.IO.Path.Combine(TempDir, "agypilot.cancel");
        private static bool _hotkeyWasDown = false;
        private static long _lastStateTicks = 0;
        private static long _lastSayAt = 0;
        private static long _lastCursorAt = 0;
        private static long _lastRippleAt = 0;
        private static long _lastDrawAt = 0;
        private static long _lastGlowAt = 0;
        private static bool _glowOn = false;
        private static double _dpiX = 1.0, _dpiY = 1.0;

        // Living card animation state
        private static bool _cardActive = false;
        private static string _cardPhase = "idle";
        private static string[] _cardWords = new string[0];
        private static int _cardWIdx = 0;
        private static int _cardWait = 0;
        private static int _cardHoldMs = 3800;
        private static double _dotPhase = 0;
        private static int _lastCardZone = -1;
        private static readonly Random _rng = new Random();

        // Virtual cursor state
        private static bool _vCurActive = false;
        private static bool _vCurHovered = false;
        private static bool _cardHovered = false;
        private static double _vCurX = 0, _vCurY = 0, _vCurTX = 0, _vCurTY = 0;
        private static int _vCurIdle = 0;

        private static DispatcherTimer _animTimer;
        private static DispatcherTimer _pollTimer;

        const string SparkleData = "M 10.95,2.1 C 11.35,0.55 12.65,0.55 13.05,2.1 C 14.3,7.5 16.5,9.7 21.9,10.95 C 23.45,11.35 23.45,12.65 21.9,13.05 C 16.5,14.3 14.3,16.5 13.05,21.9 C 12.65,23.45 11.35,23.45 10.95,21.9 C 9.7,16.5 7.5,14.3 2.1,13.05 C 0.55,12.65 0.55,11.35 2.1,10.95 C 7.5,9.7 9.7,7.5 10.95,2.1 Z";

        [STAThread]
        static void Main(string[] args) {
            Win32.SetProcessDPIAware();
            bool created;
            _mutex = new Mutex(true, "Local\\AgyPilotAppSingleton", out created);
            if (!created) return;

            AppDomain.CurrentDomain.UnhandledException += (s, e) => { try { File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "agypilot_crash.txt"), e.ExceptionObject.ToString()); } catch { } };
            _cfg.Lang = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr" ? "tr" : "en";
            for (int i = 0; i < args.Length - 1; i++) {
                if (args[i] == "--lang" && (args[i + 1] == "en" || args[i + 1] == "tr")) _cfg.Lang = args[i + 1];
            }

            var app = new Application();
            app.DispatcherUnhandledException += (s, e) => { try { File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "agypilot_crash.txt"), e.Exception.ToString()); } catch { } e.Handled = true; };
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            BuildOverlayWindow();
            BuildIslandWindow();
            BuildCardCloseWindow();

            _overlayWin.Show();
            _islandWin.Show();

            // Read DPI transform once loaded
            var src = PresentationSource.FromVisual(_overlayWin);
            if (src != null && src.CompositionTarget != null) {
                _dpiX = src.CompositionTarget.TransformFromDevice.M11;
                _dpiY = src.CompositionTarget.TransformFromDevice.M22;
            }

            try {
                if (File.Exists(StateFile)) {
                    _lastStateTicks = File.GetLastWriteTimeUtc(StateFile).Ticks;
                    var initData = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(StateFile, Encoding.UTF8));
                    if (initData != null) {
                        if (initData.ContainsKey("cursorAt")) _lastCursorAt = Convert.ToInt64(initData["cursorAt"]);
                        if (initData.ContainsKey("rippleAt")) _lastRippleAt = Convert.ToInt64(initData["rippleAt"]);
                        if (initData.ContainsKey("sayAt")) _lastSayAt = Convert.ToInt64(initData["sayAt"]);
                        if (initData.ContainsKey("drawAt")) _lastDrawAt = Convert.ToInt64(initData["drawAt"]);
                        if (initData.ContainsKey("overlayGlowAt")) _lastGlowAt = Convert.ToInt64(initData["overlayGlowAt"]);
                        if (initData.ContainsKey("confirmAt")) _lastConfirmAt = Convert.ToInt64(initData["confirmAt"]);
                    }
                }
            } catch { }
            SetupTrayIcon();
            app.Exit += (s, e) => {
                if (_trayIcon != null) {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                    _trayIcon = null;
                }
            };
            StartTimers();
            ScheduleStartupUpdateCheck();
            ApplyLang();

            // Friendly opening greeting to prove exe launched cleanly
            var sc = Forms.Screen.PrimaryScreen.Bounds;
            ShowSmartCard(_cfg.Lang == "tr"
                ? "AgyPilot hazır. Üstteki adadan veya Ctrl+Shift+Space ile yazabilirsin."
                : "AgyPilot is ready. Click the island or press Ctrl+Shift+Space to type.", 3600, sc.Width / 2, sc.Height / 2);

            app.Run();
            _mutex.ReleaseMutex();
        }


        static void ApplyLang() {
            bool tr = _cfg.Lang == "tr";
            string ph = tr ? "Bir şey yaz veya sor..." : "Ask or type a task...";
            _hintText.Text = ph;
            if (_promptPlaceholder != null) _promptPlaceholder.Text = ph;
            if (_workingText != null) _workingText.Text = tr ? "Düşünüyor..." : "Thinking...";
        }

        static LinearGradientBrush MakeGeminiBrush(out GradientStop c0, out GradientStop c1, out GradientStop c2, out RotateTransform rot) {
            c0 = new GradientStop(Color.FromRgb(110, 206, 255), 0.0);
            c1 = new GradientStop(Color.FromRgb(146, 139, 252), 0.52);
            c2 = new GradientStop(Color.FromRgb(239, 122, 234), 1.0);
            rot = new RotateTransform(0, 0.5, 0.5);
            var b = new LinearGradientBrush(new GradientStopCollection { c0, c1, c2 }, new Point(0, 0), new Point(1, 1));
            b.RelativeTransform = rot;
            return b;
        }


        static void ApplyOverlayTheme(string state) {
            state = (state ?? "working").ToLowerInvariant();
            Color c0, c1, c2, dot;
            switch (state) {
                case "waiting":
                    c0 = Color.FromRgb(253, 224, 71);
                    c1 = Color.FromRgb(251, 191, 36);
                    c2 = Color.FromRgb(249, 115, 22);
                    dot = Color.FromArgb(130, 253, 230, 138);
                    break;
                case "success":
                    c0 = Color.FromRgb(110, 231, 183);
                    c1 = Color.FromRgb(52, 211, 153);
                    c2 = Color.FromRgb(45, 212, 191);
                    dot = Color.FromArgb(130, 110, 231, 183);
                    break;
                case "error":
                    c0 = Color.FromRgb(253, 164, 175);
                    c1 = Color.FromRgb(251, 113, 133);
                    c2 = Color.FromRgb(244, 63, 94);
                    dot = Color.FromArgb(135, 253, 164, 175);
                    break;
                default: // working (Gemini aurora)
                    c0 = Color.FromRgb(110, 206, 255);
                    c1 = Color.FromRgb(146, 139, 252);
                    c2 = Color.FromRgb(239, 122, 234);
                    dot = Color.FromArgb(135, 147, 197, 253);
                    break;
            }

            var d = new Duration(TimeSpan.FromMilliseconds(260));
            var v0 = Color.FromArgb(0xBB, c0.R, c0.G, c0.B);
            var v1 = Color.FromArgb(0xBB, c1.R, c1.G, c1.B);
            var v2 = Color.FromArgb(0xBB, c2.R, c2.G, c2.B);
            foreach (var arr in _vigFlowStops) {
                arr[0].BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(v0, d));
                arr[1].BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(v1, d));
                arr[2].BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(v1, d));
                arr[3].BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(v2, d));
                arr[4].BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(v0, d));
            }
            if (_texDotBrush != null) _texDotBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(dot, d));
            if (_iSpark0 != null) {
                _iSpark0.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(c0, d));
                _iSpark1.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(c1, d));
                _iSpark2.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(c2, d));
            }
            if (_livingDotC0 != null) {
                _livingDotC0.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(c0, d));
                _livingDotC1.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(c1, d));
                _livingDotC2.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(c2, d));
            }
            if (_livingAuraStop != null) _livingAuraStop.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(c0, d));
            if (_ripple != null && _ripple.Stroke is SolidColorBrush) {
                ((SolidColorBrush)_ripple.Stroke).BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromArgb(190, c0.R, c0.G, c0.B), d));
            }
        }

        static void FlashStateTheme(string state, int holdMs) {
            ApplyOverlayTheme(state);
            SetOverlayGlow(true);
            if (_themeResetTimer != null) _themeResetTimer.Stop();
            _themeResetTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(260, holdMs)) };
            _themeResetTimer.Tick += (s, e) => {
                _themeResetTimer.Stop();
                SetOverlayGlow(false);
                ApplyOverlayTheme("working");
            };
            _themeResetTimer.Start();
        }

        static void SetOverlayGlow(bool on) {
            if (_glowOn == on) return;
            _glowOn = on;
            if (_vigHost == null) return;
            var ease = new ExponentialEase { EasingMode = on ? EasingMode.EaseOut : EasingMode.EaseIn, Exponent = 3.5 };
            _vigHost.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(on ? 0.88 : 0.0, new Duration(TimeSpan.FromMilliseconds(on ? 320 : 380))) { EasingFunction = ease });
            if (on) {
                var flowDur = new Duration(TimeSpan.FromMilliseconds(5200));
                var flowFwd = new DoubleAnimation(0.0, 1.0, flowDur) { RepeatBehavior = RepeatBehavior.Forever };
                var flowRev = new DoubleAnimation(1.0, 0.0, flowDur) { RepeatBehavior = RepeatBehavior.Forever };
                _topFlowShift.BeginAnimation(TranslateTransform.XProperty, flowFwd);
                _rightFlowShift.BeginAnimation(TranslateTransform.YProperty, flowFwd);
                _botFlowShift.BeginAnimation(TranslateTransform.XProperty, flowRev);
                _leftFlowShift.BeginAnimation(TranslateTransform.YProperty, flowRev);

                var sine = new SineEase { EasingMode = EasingMode.EaseInOut };
                var driftAnim = new DoubleAnimation(0.0, 16.0, new Duration(TimeSpan.FromMilliseconds(4200))) { RepeatBehavior = RepeatBehavior.Forever };
                var texPulse = new DoubleAnimation(0.30, 0.60, new Duration(TimeSpan.FromMilliseconds(2400))) {
                    EasingFunction = sine, AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever
                };
                if (_texDrift != null) {
                    _texDrift.BeginAnimation(TranslateTransform.XProperty, driftAnim);
                    _texDrift.BeginAnimation(TranslateTransform.YProperty, driftAnim);
                }
                if (_texHost != null) _texHost.BeginAnimation(UIElement.OpacityProperty, texPulse);
            } else {
                _topFlowShift.BeginAnimation(TranslateTransform.XProperty, null);
                _rightFlowShift.BeginAnimation(TranslateTransform.YProperty, null);
                _botFlowShift.BeginAnimation(TranslateTransform.XProperty, null);
                _leftFlowShift.BeginAnimation(TranslateTransform.YProperty, null);
                if (_texDrift != null) {
                    _texDrift.BeginAnimation(TranslateTransform.XProperty, null);
                    _texDrift.BeginAnimation(TranslateTransform.YProperty, null);
                }
                if (_texHost != null) {
                    _texHost.BeginAnimation(UIElement.OpacityProperty,
                        new DoubleAnimation(0.0, new Duration(TimeSpan.FromMilliseconds(320))) { EasingFunction = ease });
                }
            }
        }


        static void StartTimers() {
            _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _animTimer.Tick += (s, e) => {
                _dotPhase += 0.04;
                _islandSparkRot.Angle = (_islandSparkRot.Angle + (_isWorking ? 2.2 : 0.9)) % 360;
                if (_isWorking) {
                    if (_shimmerMove != null) {
                        _shimmerT = (_shimmerT + 0.018) % 1.0;
                        _shimmerMove.X = -0.95 + (_shimmerT * 1.90);
                    }
                }
                double sb = 1.0 + 0.07 * Math.Sin(_dotPhase * 1.1);
                _islandSparkScale.ScaleX = sb; _islandSparkScale.ScaleY = sb;

                if (_vCurActive) {
                    _vCurGradRot.Angle = (_vCurGradRot.Angle + 2.4) % 360;
                    double dx = _vCurTX - _vCurX, dy = _vCurTY - _vCurY;
                    if (Math.Abs(dx) > 0.4 || Math.Abs(dy) > 0.4) {
                        _vCurX += dx * 0.22; _vCurY += dy * 0.22;
                        Canvas.SetLeft(_vCursor, _vCurX - 15);
                        Canvas.SetTop(_vCursor, _vCurY - 15);
                        _vCurIdle = 0;
                    } else if (++_vCurIdle > 75) {
                        _vCurActive = false;
                        _vCurHovered = false;
                        var fo = new DoubleAnimation(0, new Duration(TimeSpan.FromMilliseconds(220)));
                        fo.Completed += (o, ev) => { if (!_vCurActive) _vCursor.Visibility = Visibility.Collapsed; };
                        _vCursor.BeginAnimation(UIElement.OpacityProperty, fo);
                    }
                    // Auto-fade virtual Gemini cursor if user moves their real mouse over it (never blocks text/icons underneath!)
                    if (_vCurActive) {
                        Win32.POINT mp;
                        if (Win32.GetCursorPos(out mp)) {
                            double mx = (mp.X * _dpiX) - _overlayWin.Left;
                            double my = (mp.Y * _dpiY) - _overlayWin.Top;
                            bool over = Math.Abs(mx - _vCurX) < 30 && Math.Abs(my - _vCurY) < 30;
                            if (over != _vCurHovered) {
                                _vCurHovered = over;
                                _vCursor.BeginAnimation(UIElement.OpacityProperty,
                                    new DoubleAnimation(over ? 0.0 : 1.0, new Duration(TimeSpan.FromMilliseconds(140))) {
                                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                                    });
                            }
                        }
                    }
                }

                if (!_cardActive) {
                    _cardHovered = false;
                    if (_cardCloseWin != null && _cardCloseWin.IsVisible) _cardCloseWin.Hide();
                    return;
                }
                // Keep card crisp (no auto-fade!); show clickable circular × button on hover so user can dismiss (especially sticky cards!)
                if (_cardPhase == "words" || _cardPhase == "hold") {
                    Win32.POINT cmp;
                    if (Win32.GetCursorPos(out cmp)) {
                        double mx = (cmp.X * _dpiX) - _overlayWin.Left;
                        double my = (cmp.Y * _dpiY) - _overlayWin.Top;
                        double cl = Canvas.GetLeft(_livingCard);
                        double ct = Canvas.GetTop(_livingCard);
                        double cw = _livingCard.ActualWidth > 0 ? _livingCard.ActualWidth : 220;
                        double ch = _livingCard.ActualHeight > 0 ? _livingCard.ActualHeight : 54;
                        // Keep floating action pill visible while hovered OR dragging
                        bool overCard = _cardDragging || (mx >= cl - 10 && mx <= cl + cw + 18 && my >= ct - 18 && my <= ct + ch + 10);
                        if (overCard != _cardHovered) {
                            _cardHovered = overCard;
                            if (_cardCloseWin != null) {
                                if (overCard) {
                                    _cardCloseWin.Left = _overlayWin.Left + cl + cw - 42;
                                    _cardCloseWin.Top = _overlayWin.Top + ct - 13;
                                    _cardCloseWin.Show();
                                    _cardCloseWin.BeginAnimation(UIElement.OpacityProperty,
                                        new DoubleAnimation(0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(140))) {
                                            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                                        });
                                } else {
                                    _cardCloseWin.Hide();
                                }
                            }
                        }
                    }
                } else if (_cardCloseWin != null && _cardCloseWin.IsVisible) {
                    _cardCloseWin.Hide();
                }
                // Keep star upright (no awkward spinning!); animate only the flowing gradient + subtle breathing glow
                _livingDotRot.Angle = (_livingDotRot.Angle + 3.2) % 360;
                double lb = 1.0 + 0.09 * Math.Sin(_dotPhase * 1.6);
                _livingDotScale.ScaleX = lb; _livingDotScale.ScaleY = lb;
                if (_livingAura != null) _livingAura.Opacity = 0.24 + 0.16 * (0.5 + 0.5 * Math.Sin(_dotPhase * 1.6));
                if (_cardPhase == "words") {
                    if (--_cardWait <= 0) {
                        if (_cardWIdx < _cardWords.Length) {
                            _livingText.Text = _cardWIdx == 0 ? _cardWords[0] : (_livingText.Text + " " + _cardWords[_cardWIdx]);
                            _cardWIdx++;
                            _cardWait = 3;
                        } else {
                            _cardPhase = "hold";
                            _cardWait = _cardHoldMs / 16;
                        }
                    }
                } else if (_cardPhase == "hold") {
                    // Persistent (-Sticky) cards stay until user clicks ×; temporary cards pause countdown while hovered
                    if (!_cardSticky && !_cardHovered && --_cardWait <= 0) {
                        BeginCardClose();
                    }
                }
            };
            _animTimer.Start();

            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
            _pollTimer.Tick += (s, e) => {
                // Global hotkey: Ctrl + Shift + Space toggles Composer
                bool hk = ((Win32.GetAsyncKeyState(0x11) & 0x8000) != 0)
                       && ((Win32.GetAsyncKeyState(0x10) & 0x8000) != 0)
                       && ((Win32.GetAsyncKeyState(0x20) & 0x8000) != 0);
                if (hk && !_hotkeyWasDown) {
                    if (!_islandWin.IsVisible) {
                        _islandWin.Show();
                        CenterIsland();
                        OpenComposer();
                    } else if (_composerOpen) {
                        CloseComposer();
                    } else {
                        OpenComposer();
                    }
                }
                _hotkeyWasDown = hk;

                if (!File.Exists(StateFile)) return;
                long ticks = File.GetLastWriteTimeUtc(StateFile).Ticks;
                if (ticks == _lastStateTicks) return;
                _lastStateTicks = ticks;
                try {
                    var data = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(StateFile, Encoding.UTF8));
                    if (data == null) return;
                    if (data.ContainsKey("cursorAt") && data.ContainsKey("cursorX") && data.ContainsKey("cursorY")) {
                        long ca = Convert.ToInt64(data["cursorAt"]);
                        if (ca > _lastCursorAt) {
                            _lastCursorAt = ca;
                            MoveVirtualCursor(Convert.ToInt32(data["cursorX"]), Convert.ToInt32(data["cursorY"]));
                        }
                    }
                    if (data.ContainsKey("rippleAt")) {
                        long ra = Convert.ToInt64(data["rippleAt"]);
                        if (ra > _lastRippleAt) { _lastRippleAt = ra; TriggerRipple(); }
                    }
                    if (data.ContainsKey("sayAt") && data.ContainsKey("say")) {
                        long sa = Convert.ToInt64(data["sayAt"]);
                        if (sa > _lastSayAt) {
                            _lastSayAt = sa;
                            int dur = data.ContainsKey("sayDurationMs") ? Convert.ToInt32(data["sayDurationMs"]) : 3800;
                            int sx = data.ContainsKey("sayX") ? Convert.ToInt32(data["sayX"]) : -1;
                            int sy = data.ContainsKey("sayY") ? Convert.ToInt32(data["sayY"]) : -1;
                            if (_isWorking) SetWorking(false);
                            string sst = data.ContainsKey("state") ? Convert.ToString(data["state"]) : "working";
                            if (sst == "success" || sst == "error" || sst == "waiting") {
                                ApplyOverlayTheme(sst);
                                if (sst == "success" || sst == "error") FlashStateTheme(sst, 680);
                            }
                            _cardSticky = data.ContainsKey("saySticky") && Convert.ToBoolean(data["saySticky"]);
                            ShowSmartCard(Convert.ToString(data["say"]), dur, sx, sy);
                        }
                    }
                    if (data.ContainsKey("confirmAt") && data.ContainsKey("confirm")) {
                        long cfa = Convert.ToInt64(data["confirmAt"]);
                        if (cfa > _lastConfirmAt) {
                            _lastConfirmAt = cfa;
                            string cdet = data.ContainsKey("confirmDetail") ? Convert.ToString(data["confirmDetail"]) : "";
                            ShowConfirm(Convert.ToString(data["confirm"]), cdet);
                        }
                    }
                    if (data.ContainsKey("overlayGlowAt") && data.ContainsKey("overlayGlow")) {
                        long ga = Convert.ToInt64(data["overlayGlowAt"]);
                        if (ga > _lastGlowAt) {
                            _lastGlowAt = ga;
                            string gst = data.ContainsKey("state") ? Convert.ToString(data["state"]) : "working";
                            bool gon = Convert.ToBoolean(data["overlayGlow"]);
                            if (gon) {
                                ApplyOverlayTheme(gst);
                                if (gst == "success" || gst == "error") {
                                    FlashStateTheme(gst, 720);
                                } else {
                                    SetOverlayGlow(true);
                                }
                            } else {
                                SetOverlayGlow(false);
                                ApplyOverlayTheme("working");
                            }
                        }
                    }
                    if (data.ContainsKey("drawAt") && data.ContainsKey("draw")) {
                        long da = Convert.ToInt64(data["drawAt"]);
                        if (da > _lastDrawAt) {
                            _lastDrawAt = da;
                            var dObj = data["draw"] as Dictionary<string, object>;
                            if (dObj != null) {
                                string sh = dObj.ContainsKey("shape") ? Convert.ToString(dObj["shape"]) : "arrow";
                                int dx1 = dObj.ContainsKey("x") ? Convert.ToInt32(dObj["x"]) : 0;
                                int dy1 = dObj.ContainsKey("y") ? Convert.ToInt32(dObj["y"]) : 0;
                                int dx2 = dObj.ContainsKey("x2") ? Convert.ToInt32(dObj["x2"]) : 0;
                                int dy2 = dObj.ContainsKey("y2") ? Convert.ToInt32(dObj["y2"]) : 0;
                                int dw = dObj.ContainsKey("w") ? Convert.ToInt32(dObj["w"]) : 0;
                                int dh = dObj.ContainsKey("h") ? Convert.ToInt32(dObj["h"]) : 0;
                                int dd = dObj.ContainsKey("durationMs") ? Convert.ToInt32(dObj["durationMs"]) : 3600;
                                string dc = dObj.ContainsKey("color") ? Convert.ToString(dObj["color"]) : "";
                                DrawAnnotation(sh, dx1, dy1, dx2, dy2, dw, dh, dd, dc);
                            }
                        }
                    }
                    if (data.ContainsKey("state") && Convert.ToString(data["state"]) == "stopping") {
                        Application.Current.Shutdown();
                    }
                } catch { }
            };
            _pollTimer.Start();
        }
    }
}
