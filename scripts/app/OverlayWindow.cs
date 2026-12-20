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
        static void BuildOverlayWindow() {
            var sc = Forms.Screen.PrimaryScreen.Bounds;
            _overlayWin = new Window {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Topmost = true,
                ShowInTaskbar = false,
                ShowActivated = false,
                Focusable = false,
                IsHitTestVisible = false,
                ResizeMode = ResizeMode.NoResize,
                Left = sc.Left,
                Top = sc.Top,
                Width = sc.Width,
                Height = sc.Height
            };
            _overlayWin.SourceInitialized += (s, e) => {
                var h = new WindowInteropHelper(_overlayWin).Handle;
                Win32.MakeClickThrough(h);
                Win32.SetWindowPos(h, Win32.HWND_TOPMOST, sc.Left, sc.Top, sc.Width, sc.Height, Win32.SWP_NOACTIVATE);
            };

            _stage = new Canvas { Background = Brushes.Transparent, IsHitTestVisible = false };

            // Original AgyPilot 4-edge flowing 92px/96px Gemini aurora vignette (shown while working)
            _vigHost = new Grid { Width = sc.Width, Height = sc.Height, Opacity = 0, IsHitTestVisible = false };
            _topFlowShift = new TranslateTransform(0, 0);
            _botFlowShift = new TranslateTransform(0, 0);
            _leftFlowShift = new TranslateTransform(0, 0);
            _rightFlowShift = new TranslateTransform(0, 0);

            Func<Point, Point, TranslateTransform, LinearGradientBrush> makeFlowBrush = (sp, ep, tr) => {
                var s0 = new GradientStop(Color.FromArgb(0xBB, 0x6E, 0xCE, 0xFF), 0.0);
                var s1 = new GradientStop(Color.FromArgb(0xBB, 0x42, 0x85, 0xF4), 0.28);
                var s2 = new GradientStop(Color.FromArgb(0xBB, 0x92, 0x8B, 0xFC), 0.58);
                var s3 = new GradientStop(Color.FromArgb(0xBB, 0xEF, 0x7A, 0xEA), 0.82);
                var s4 = new GradientStop(Color.FromArgb(0xBB, 0x6E, 0xCE, 0xFF), 1.0);
                _vigFlowStops.Add(new[] { s0, s1, s2, s3, s4 });
                return new LinearGradientBrush(new GradientStopCollection { s0, s1, s2, s3, s4 }, sp, ep) {
                    SpreadMethod = GradientSpreadMethod.Repeat, RelativeTransform = tr
                };
            };

            Func<Point, Point, LinearGradientBrush> makeFadeMask = (sp, ep) => new LinearGradientBrush(
                new GradientStopCollection {
                    new GradientStop(Color.FromArgb(0xFF, 0, 0, 0), 0.0),
                    new GradientStop(Color.FromArgb(0x55, 0, 0, 0), 0.45),
                    new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 1.0)
                }, sp, ep);

            _vigHost.Children.Add(new Rectangle {
                Height = 92, VerticalAlignment = VerticalAlignment.Top,
                Fill = makeFlowBrush(new Point(0, 0), new Point(1, 0), _topFlowShift),
                OpacityMask = makeFadeMask(new Point(0, 0), new Point(0, 1))
            });
            _vigHost.Children.Add(new Rectangle {
                Height = 92, VerticalAlignment = VerticalAlignment.Bottom,
                Fill = makeFlowBrush(new Point(0, 0), new Point(1, 0), _botFlowShift),
                OpacityMask = makeFadeMask(new Point(0, 1), new Point(0, 0))
            });
            _vigHost.Children.Add(new Rectangle {
                Width = 96, HorizontalAlignment = HorizontalAlignment.Left,
                Fill = makeFlowBrush(new Point(0, 0), new Point(0, 1), _leftFlowShift),
                OpacityMask = makeFadeMask(new Point(0, 0), new Point(1, 0))
            });
            _vigHost.Children.Add(new Rectangle {
                Width = 96, HorizontalAlignment = HorizontalAlignment.Right,
                Fill = makeFlowBrush(new Point(0, 0), new Point(0, 1), _rightFlowShift),
                OpacityMask = makeFadeMask(new Point(1, 0), new Point(0, 0))
            });
            _stage.Children.Add(_vigHost);

            // Original AgyPilot drifting dot texture overlay (TextureHost / DotPattern)
            _texHost = new Grid { Width = sc.Width, Height = sc.Height, Opacity = 0, IsHitTestVisible = false };
            _texDrift = new TranslateTransform(0, 0);
            _texDotBrush = new SolidColorBrush(Color.FromArgb(0x88, 0x93, 0xC5, 0xFD));
            var texDotBrush = new DrawingBrush {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, 8, 8),
                ViewportUnits = BrushMappingMode.Absolute,
                Transform = _texDrift,
                Drawing = new GeometryDrawing(
                    _texDotBrush,
                    null,
                    new EllipseGeometry(new Point(2, 2), 0.75, 0.75))
            };
            _texHost.Children.Add(new Rectangle {
                Height = 88, VerticalAlignment = VerticalAlignment.Top, Fill = texDotBrush,
                OpacityMask = makeFadeMask(new Point(0, 0), new Point(0, 1))
            });
            _texHost.Children.Add(new Rectangle {
                Height = 88, VerticalAlignment = VerticalAlignment.Bottom, Fill = texDotBrush,
                OpacityMask = makeFadeMask(new Point(0, 1), new Point(0, 0))
            });
            _texHost.Children.Add(new Rectangle {
                Width = 88, HorizontalAlignment = HorizontalAlignment.Left, Fill = texDotBrush,
                OpacityMask = makeFadeMask(new Point(0, 0), new Point(1, 0))
            });
            _texHost.Children.Add(new Rectangle {
                Width = 88, HorizontalAlignment = HorizontalAlignment.Right, Fill = texDotBrush,
                OpacityMask = makeFadeMask(new Point(1, 0), new Point(0, 0))
            });
            _stage.Children.Add(_texHost);

            // Click-through visual annotation layer (arrows, lines, highlight boxes, circles)
            _annotLayer = new Canvas { Width = sc.Width, Height = sc.Height, IsHitTestVisible = false };
            _stage.Children.Add(_annotLayer);

            // Click ripple
            _rippleScale = new ScaleTransform(0.35, 0.35);
            _ripple = new Ellipse {
                Width = 44, Height = 44, StrokeThickness = 2,
                Stroke = new SolidColorBrush(Color.FromArgb(190, 125, 211, 252)),
                Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _rippleScale
            };
            _stage.Children.Add(_ripple);

            // Razor-sharp glass Living Card (no header, no badge, no timer bar, no bobbing!)
            _cardScale = new ScaleTransform(0.88, 0.88);
            _cardMove = new TranslateTransform(0, 18);
            var cardTg = new TransformGroup();
            cardTg.Children.Add(_cardScale);
            cardTg.Children.Add(_cardMove);

            _livingCard = new Grid {
                MaxWidth = 420,
                MinWidth = 150,
                MinHeight = 52,
                Opacity = 0,
                Visibility = Visibility.Collapsed,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = cardTg
            };

            // Shell (shadow + glass + text) collapses to exact pixel center of the Gemini logo (30, ch/2) — zero shift!
            _shellScale = new ScaleTransform(1, 1, 30, 27);
            _livingShell = new Grid {
                RenderTransformOrigin = new Point(0, 0),
                RenderTransform = _shellScale
            };
            var shadowBorder = new Border {
                CornerRadius = new CornerRadius(20),
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 32, ShadowDepth = 10, Opacity = 0.48 }
            };
            _livingShell.Children.Add(shadowBorder);

            var glassBody = new Border {
                CornerRadius = new CornerRadius(20),
                Background = new SolidColorBrush(Color.FromArgb(236, 17, 22, 33)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
                BorderThickness = new Thickness(1)
            };
            var innerGrid = new Grid();
            // Inset specular highlight — never clips rounded corners
            var topLine = new Rectangle {
                Height = 1, Margin = new Thickness(20, 0, 20, 0),
                VerticalAlignment = VerticalAlignment.Top, Opacity = 0.72,
                Fill = new LinearGradientBrush(
                    new GradientStopCollection {
                        new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.0),
                        new GradientStop(Color.FromArgb(120, 255, 255, 255), 0.5),
                        new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0)
                    }, new Point(0, 0), new Point(1, 0))
            };
            innerGrid.Children.Add(topLine);

            // Text lives inside _livingShell with generous left clearance (18 + 24 + 12 = 54px) and symmetric padding so single-line text centers dead-on with the logo
            _livingText = new TextBlock {
                MaxWidth = 310, Text = "", TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(54, 14, 24, 14),
                FontFamily = new FontFamily("Arial"),
                FontWeight = FontWeights.Bold,
                FontSize = 14.5,
                Foreground = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
                VerticalAlignment = VerticalAlignment.Center
            };
            innerGrid.Children.Add(_livingText);
            glassBody.Child = innerGrid;
            _livingShell.Children.Add(glassBody);
            _livingCard.Children.Add(_livingShell);

            // Logo sits as a sibling above the shell so it stays crisp while the card collapses into it, then pops out
            _logoPopScale = new ScaleTransform(1, 1);
            _livingLogoHost = new Grid {
                Width = 24, Height = 24,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(18, 0, 0, 0),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _logoPopScale
            };
            _livingAuraStop = new GradientStop(Color.FromRgb(110, 206, 255), 0.0);
            _livingAura = new Ellipse {
                Width = 24, Height = 24, Opacity = 0.34,
                Fill = new RadialGradientBrush(new GradientStopCollection { _livingAuraStop, new GradientStop(Colors.Transparent, 1.0) })
            };
            _livingLogoHost.Children.Add(_livingAura);
            _livingDotScale = new ScaleTransform(1, 1);
            _livingDotSpin = new RotateTransform(0);
            var dotTg = new TransformGroup();
            dotTg.Children.Add(_livingDotScale);
            dotTg.Children.Add(_livingDotSpin);
            var dotBrush = MakeGeminiBrush(out _livingDotC0, out _livingDotC1, out _livingDotC2, out _livingDotRot);
            _livingLogoHost.Children.Add(new System.Windows.Shapes.Path {
                Width = 20, Height = 20, Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = dotTg,
                Data = Geometry.Parse(SparkleData),
                Fill = dotBrush
            });
            _livingCard.Children.Add(_livingLogoHost);
            _stage.Children.Add(_livingCard);

            // Virtual Gemini sparkle cursor (zero tag box, real cursor untouched)
            _vCurScale = new ScaleTransform(1, 1);
            _vCurGlow = new DropShadowEffect { Color = Color.FromRgb(99, 102, 241), BlurRadius = 14, ShadowDepth = 0, Opacity = 0.58 };
            var vCurBrush = MakeGeminiBrush(out _vCurC0, out _vCurC1, out _vCurC2, out _vCurGradRot);
            _vCursor = new Grid {
                Width = 30, Height = 30, Opacity = 0, Visibility = Visibility.Collapsed,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _vCurScale,
                Effect = _vCurGlow
            };
            _vCursor.Children.Add(new System.Windows.Shapes.Path {
                Width = 26, Height = 26, Stretch = Stretch.Uniform,
                Data = Geometry.Parse(SparkleData),
                Fill = vCurBrush,
                Stroke = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)),
                StrokeThickness = 0.6,
                StrokeLineJoin = PenLineJoin.Round
            });
            _stage.Children.Add(_vCursor);

            _overlayWin.Content = _stage;
        }


        // Smart placement: chooses a calm, unobstructed spot relative to the active foreground window (never bobbing, never covering the island!)
        static void ShowSmartCard(string text, int durationMs, int targetPxX, int targetPxY) {
            if (!_cfg.LivingCard || string.IsNullOrWhiteSpace(text)) return;

            double winW = _overlayWin.Width;
            double winH = _overlayWin.Height;

            _livingText.Text = text;
            _livingCard.Visibility = Visibility.Visible;
            _livingCard.Measure(new Size(420, 400));
            double cw = Math.Max(150, Math.Min(420, _livingCard.DesiredSize.Width));
            double ch = Math.Max(54, _livingCard.DesiredSize.Height);

            double margin = 34;
            double topSafe = 88;
            double tx = (winW - cw) / 2.0;
            double ty = winH - ch - 78;

            if (targetPxX > 0 || targetPxY > 0) {
                double sx = (targetPxX * _dpiX) - _overlayWin.Left;
                double sy = (targetPxY * _dpiY) - _overlayWin.Top;
                tx = (sx + cw + 60 <= winW) ? sx + 30 : sx - cw - 30;
                ty = sy - (ch / 2.0);
            } else {
                // Curated natural perimeter zones so consecutive cards feel alive instead of pinned to one corner
                double maxR = Math.Max(margin, winW - cw - margin);
                double maxB = Math.Max(topSafe, winH - ch - 68);
                double midY = Math.Max(topSafe, (winH - ch) * 0.44);
                var zones = new Point[] {
                    new Point(maxR, topSafe + 6),          // upper-right
                    new Point(maxR, midY),                 // mid-right
                    new Point(maxR, maxB - 14),            // lower-right
                    new Point(margin + 8, maxB - 14),      // lower-left
                    new Point(margin + 8, midY),           // mid-left
                    new Point(margin + 8, topSafe + 6)     // upper-left
                };

                // If foreground window is non-maximized with clear space on one side, favor those side zones
                var candidates = new List<int>();
                IntPtr fg = Win32.GetForegroundWindow();
                Win32.RECT r;
                if (fg != IntPtr.Zero && Win32.GetWindowRect(fg, out r)) {
                    double fl = r.Left * _dpiX - _overlayWin.Left;
                    double fr = r.Right * _dpiX - _overlayWin.Left;
                    if (winW - fr >= cw + 48) { candidates.Add(0); candidates.Add(1); candidates.Add(2); }
                    else if (fl >= cw + 48) { candidates.Add(3); candidates.Add(4); candidates.Add(5); }
                }
                if (candidates.Count == 0) {
                    for (int zi = 0; zi < zones.Length; zi++) candidates.Add(zi);
                }

                // Never repeat the exact same zone back-to-back
                if (candidates.Count > 1) candidates.Remove(_lastCardZone);
                int pick = candidates[_rng.Next(candidates.Count)];
                _lastCardZone = pick;

                // Subtle organic pixel offset so placements feel alive, never robotic
                tx = zones[pick].X + _rng.Next(-26, 27);
                ty = zones[pick].Y + _rng.Next(-22, 23);
            }

            tx = Math.Max(margin, Math.Min(winW - cw - margin, tx));
            ty = Math.Max(topSafe, Math.Min(winH - ch - 52, ty));
            Canvas.SetLeft(_livingCard, tx);
            Canvas.SetTop(_livingCard, ty);

            _livingText.Text = "";
            _cardWords = text.Split(' ');
            _cardWIdx = 0;
            _cardWait = 4;
            _cardHoldMs = Math.Max(1400, durationMs);
            _cardPhase = "words";
            _cardActive = true;

            // 2-beat cinematic entrance: Beat 1 logo pops in -> Beat 2 glass unfurls cleanly from exact logo center (30, ch/2) + soft shimmer
            _livingShell.BeginAnimation(UIElement.OpacityProperty, null);
            _shellScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _shellScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _livingText.BeginAnimation(UIElement.OpacityProperty, null);
            _livingLogoHost.BeginAnimation(UIElement.OpacityProperty, null);
            _logoPopScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _logoPopScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _cardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _cardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _cardMove.BeginAnimation(TranslateTransform.XProperty, null);
            _cardMove.BeginAnimation(TranslateTransform.YProperty, null);

            _cardScale.ScaleX = 1.0;
            _cardScale.ScaleY = 1.0;
            _cardMove.X = 0.0;
            _cardMove.Y = 0.0;
            _livingCard.Opacity = 1.0;

            _shellScale.CenterX = 30.0;
            _shellScale.CenterY = ch / 2.0;
            _shellScale.ScaleX = 0.05;
            _shellScale.ScaleY = 0.80;
            _livingShell.Opacity = 0.0;
            _livingText.Opacity = 1.0;
            _livingLogoHost.Opacity = 0.0;
            _logoPopScale.ScaleX = 0.0;
            _logoPopScale.ScaleY = 0.0;

            _cardWait = 12; // hold words briefly while logo pops & card unfurls

            var backOut = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.55 };
            var easeExp = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5.2 };
            var dPop = new Duration(TimeSpan.FromMilliseconds(210));
            var dUnfurl = new Duration(TimeSpan.FromMilliseconds(320));
            var tUnfurl = TimeSpan.FromMilliseconds(110);

            _logoPopScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.0, 1.0, dPop) { EasingFunction = backOut });
            _logoPopScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.0, 1.0, dPop) { EasingFunction = backOut });
            _livingLogoHost.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(160))) { EasingFunction = easeExp });

            _livingShell.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(220))) { BeginTime = tUnfurl, EasingFunction = easeExp });
            _shellScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.05, 1.0, dUnfurl) { BeginTime = tUnfurl, EasingFunction = easeExp });
            _shellScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.80, 1.0, dUnfurl) { BeginTime = tUnfurl, EasingFunction = easeExp });
            SpawnCardGather(tx, ty, cw, ch);
        }

        static Brush MakeAnnotBrush(string hexColor, Point sp, Point ep) {
            if (!string.IsNullOrWhiteSpace(hexColor)) {
                try {
                    return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hexColor));
                } catch { }
            }
            return new LinearGradientBrush(
                new GradientStopCollection {
                    new GradientStop(Color.FromRgb(0x6E, 0xCE, 0xFF), 0.0),
                    new GradientStop(Color.FromRgb(0x92, 0x8B, 0xFC), 0.52),
                    new GradientStop(Color.FromRgb(0xEF, 0x7A, 0xEA), 1.0)
                }, sp, ep);
        }

        static void ScheduleAnnotFade(UIElement el, int durationMs) {
            int hold = Math.Max(600, durationMs);
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(hold) };
            t.Tick += (s, e) => {
                t.Stop();
                var fo = new DoubleAnimation(1.0, 0.0, new Duration(TimeSpan.FromMilliseconds(280))) {
                    EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseIn, Exponent = 3.5 }
                };
                fo.Completed += (o, ev) => { if (_annotLayer != null) _annotLayer.Children.Remove(el); };
                el.BeginAnimation(UIElement.OpacityProperty, fo);
            };
            t.Start();
        }

        static void DrawAnnotation(string shape, int pxX, int pxY, int pxX2, int pxY2, int pxW, int pxH, int durationMs, string hexColor) {
            if (_annotLayer == null) return;
            shape = (shape ?? "arrow").ToLowerInvariant();
            if (shape == "clear") {
                var items = new List<UIElement>();
                foreach (UIElement child in _annotLayer.Children) items.Add(child);
                foreach (var child in items) {
                    var el = child;
                    var fo = new DoubleAnimation(el.Opacity, 0.0, new Duration(TimeSpan.FromMilliseconds(220))) {
                        EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseIn, Exponent = 3.5 }
                    };
                    fo.Completed += (o, ev) => { if (_annotLayer != null) _annotLayer.Children.Remove(el); };
                    el.BeginAnimation(UIElement.OpacityProperty, fo);
                }
                return;
            }

            double x1 = (pxX * _dpiX) - _overlayWin.Left;
            double y1 = (pxY * _dpiY) - _overlayWin.Top;
            double x2 = (pxX2 * _dpiX) - _overlayWin.Left;
            double y2 = (pxY2 * _dpiY) - _overlayWin.Top;
            double w = pxW > 0 ? pxW * _dpiX : (pxX2 > pxX ? x2 - x1 : 120);
            double h = pxH > 0 ? pxH * _dpiY : (pxY2 > pxY ? y2 - y1 : 64);

            var glow = new DropShadowEffect { Color = Color.FromRgb(0x7D, 0xB8, 0xFF), BlurRadius = 16, ShadowDepth = 0, Opacity = 0.72 };
            var ease = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5.0 };

            if (shape == "line" || shape == "arrow") {
                double dx = x2 - x1, dy = y2 - y1;
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 2) return;
                double strokeT = 3.5;
                var host = new Grid { Effect = glow };
                var brush = MakeAnnotBrush(hexColor, new Point(0, 0), new Point(1, 1));
                double dashUnits = (len / strokeT) + 2.0;

                var path = new System.Windows.Shapes.Path {
                    Stroke = brush,
                    StrokeThickness = strokeT,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeDashArray = new DoubleCollection { dashUnits, dashUnits },
                    StrokeDashOffset = dashUnits,
                    Data = new LineGeometry(new Point(x1, y1), new Point(x2, y2))
                };
                host.Children.Add(path);

                System.Windows.Shapes.Path arrowHead = null;
                if (shape == "arrow") {
                    double ang = Math.Atan2(dy, dx);
                    double aLen = 16.0;
                    double a1x = x2 - aLen * Math.Cos(ang - 0.48), a1y = y2 - aLen * Math.Sin(ang - 0.48);
                    double a2x = x2 - aLen * Math.Cos(ang + 0.48), a2y = y2 - aLen * Math.Sin(ang + 0.48);
                    arrowHead = new System.Windows.Shapes.Path {
                        Stroke = brush,
                        StrokeThickness = strokeT,
                        StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round,
                        StrokeLineJoin = PenLineJoin.Round,
                        Opacity = 0,
                        Data = Geometry.Parse(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "M {0},{1} L {2},{3} L {4},{5}", a1x, a1y, x2, y2, a2x, a2y))
                    };
                    host.Children.Add(arrowHead);
                }

                _annotLayer.Children.Add(host);
                var drawAnim = new DoubleAnimation(dashUnits, 0.0, new Duration(TimeSpan.FromMilliseconds(360))) { EasingFunction = ease };
                path.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty, drawAnim);
                if (arrowHead != null) {
                    var headIn = new DoubleAnimation(0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(160))) {
                        BeginTime = TimeSpan.FromMilliseconds(220), EasingFunction = ease
                    };
                    arrowHead.BeginAnimation(UIElement.OpacityProperty, headIn);
                }
                ScheduleAnnotFade(host, durationMs);
            } else if (shape == "box") {
                double bx = Math.Min(x1, pxX2 > 0 ? x2 : x1);
                double by = Math.Min(y1, pxY2 > 0 ? y2 : y1);
                var sc = new ScaleTransform(0.92, 0.92);
                var box = new Border {
                    Width = Math.Max(20, Math.Abs(w)),
                    Height = Math.Max(20, Math.Abs(h)),
                    CornerRadius = new CornerRadius(12),
                    BorderThickness = new Thickness(2.8),
                    BorderBrush = MakeAnnotBrush(hexColor, new Point(0, 0), new Point(1, 1)),
                    Background = new SolidColorBrush(Color.FromArgb(28, 110, 206, 255)),
                    Effect = glow,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = sc,
                    Opacity = 0
                };
                Canvas.SetLeft(box, bx);
                Canvas.SetTop(box, by);
                _annotLayer.Children.Add(box);
                var d = new Duration(TimeSpan.FromMilliseconds(280));
                box.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, d) { EasingFunction = ease });
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.92, 1.0, d) { EasingFunction = ease });
                sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.92, 1.0, d) { EasingFunction = ease });
                ScheduleAnnotFade(box, durationMs);
            } else if (shape == "circle") {
                double rx = pxW > 0 ? (pxW * _dpiX) : 44.0;
                double ry = pxH > 0 ? (pxH * _dpiY) : rx;
                var sc = new ScaleTransform(0.75, 0.75);
                var ring = new Ellipse {
                    Width = rx * 2,
                    Height = ry * 2,
                    StrokeThickness = 3.0,
                    Stroke = MakeAnnotBrush(hexColor, new Point(0, 0), new Point(1, 1)),
                    Fill = new SolidColorBrush(Color.FromArgb(22, 146, 139, 252)),
                    Effect = glow,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = sc,
                    Opacity = 0
                };
                Canvas.SetLeft(ring, x1 - rx);
                Canvas.SetTop(ring, y1 - ry);
                _annotLayer.Children.Add(ring);
                var d = new Duration(TimeSpan.FromMilliseconds(300));
                ring.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, d) { EasingFunction = ease });
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.75, 1.0, d) { EasingFunction = ease });
                sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.75, 1.0, d) { EasingFunction = ease });
                ScheduleAnnotFade(ring, durationMs);
            }
        }

        static void SpawnCardGather(double left, double top, double cw, double ch) {
            if (_stage == null) return;
            var gatherLayer = new Canvas { Width = _overlayWin.Width, Height = _overlayWin.Height, IsHitTestVisible = false };
            _stage.Children.Add(gatherLayer);

            Color c0 = _livingDotC0 != null ? _livingDotC0.Color : Color.FromRgb(110, 206, 255);
            Color c1 = _livingDotC1 != null ? _livingDotC1.Color : Color.FromRgb(146, 139, 252);
            Color c2 = _livingDotC2 != null ? _livingDotC2.Color : Color.FromRgb(239, 122, 234);
            var palette = new[] { Color.FromRgb(226, 236, 248), c0, c1, c2 };

            var easeOut = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 4.0 };
            int count = 22;
            double maxEndMs = 0;

            for (int i = 0; i < count; i++) {
                double rx = _rng.NextDouble();
                double ry = _rng.NextDouble();
                double tx = left + 26 + rx * Math.Max(40, cw - 34);
                double ty = top + 6 + ry * Math.Max(20, ch - 12);
                double startDx = -(14.0 + _rng.NextDouble() * 24.0);
                double startDy = (_rng.NextDouble() - 0.5) * 20.0;

                double sz = 1.2 + _rng.NextDouble() * 1.5;
                var col = palette[_rng.Next(palette.Length)];
                var mote = new Ellipse {
                    Width = sz, Height = sz,
                    Fill = new SolidColorBrush(Color.FromArgb(190, col.R, col.G, col.B)),
                    Opacity = 0,
                    RenderTransform = new TranslateTransform(startDx, startDy)
                };
                Canvas.SetLeft(mote, tx);
                Canvas.SetTop(mote, ty);
                gatherLayer.Children.Add(mote);

                double delayMs = 95.0 + rx * 140.0;
                double durMs = 260.0 + _rng.NextDouble() * 120.0;
                if (delayMs + durMs > maxEndMs) maxEndMs = delayMs + durMs;

                var delay = TimeSpan.FromMilliseconds(delayMs);
                var dur = new Duration(TimeSpan.FromMilliseconds(durMs));
                var op = new DoubleAnimationUsingKeyFrames { BeginTime = delay };
                op.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                op.KeyFrames.Add(new EasingDoubleKeyFrame(0.85, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(60))));
                op.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(durMs))));

                mote.BeginAnimation(UIElement.OpacityProperty, op);
                var tr = (TranslateTransform)mote.RenderTransform;
                tr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(startDx, 0.0, dur) { BeginTime = delay, EasingFunction = easeOut });
                tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(startDy, 0.0, dur) { BeginTime = delay, EasingFunction = easeOut });
            }

            var cleanup = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(maxEndMs + 60) };
            cleanup.Tick += (s, e) => {
                cleanup.Stop();
                if (_stage != null) _stage.Children.Remove(gatherLayer);
            };
            cleanup.Start();
        }

        static void SpawnCardDust() {
            if (_stage == null || _livingCard == null) return;
            double left = Canvas.GetLeft(_livingCard);
            double top = Canvas.GetTop(_livingCard);
            double cw = _livingCard.ActualWidth > 0 ? _livingCard.ActualWidth : 240;
            double ch = _livingCard.ActualHeight > 0 ? _livingCard.ActualHeight : 54;
            if (double.IsNaN(left) || double.IsNaN(top)) return;

            var dustLayer = new Canvas { Width = _overlayWin.Width, Height = _overlayWin.Height, IsHitTestVisible = false };
            _stage.Children.Add(dustLayer);

            Color c0 = _livingDotC0 != null ? _livingDotC0.Color : Color.FromRgb(110, 206, 255);
            Color c1 = _livingDotC1 != null ? _livingDotC1.Color : Color.FromRgb(146, 139, 252);
            Color c2 = _livingDotC2 != null ? _livingDotC2.Color : Color.FromRgb(239, 122, 234);
            Color glass = Color.FromRgb(226, 236, 248);
            var palette = new[] { glass, c0, c1, c2, glass };

            var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
            var easeIn = new QuadraticEase { EasingMode = EasingMode.EaseIn };
            int count = 42;
            double maxEndMs = 0;

            for (int i = 0; i < count; i++) {
                double rx = _rng.NextDouble(); // 0=left (logo), 1=right edge
                double ry = _rng.NextDouble();
                double px = left + 22 + rx * Math.Max(40, cw - 30);
                double py = top + 6 + ry * Math.Max(20, ch - 12);

                double sz = 1.2 + _rng.NextDouble() * 1.8; // fine micro-dust (1.2px - 3.0px)
                var col = palette[_rng.Next(palette.Length)];
                byte alpha = (byte)(145 + _rng.Next(90));
                var mote = new Ellipse {
                    Width = sz, Height = sz,
                    Fill = new SolidColorBrush(Color.FromArgb(alpha, col.R, col.G, col.B)),
                    Opacity = 0,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = new ScaleTransform(1, 1)
                };
                var tr = new TranslateTransform(0, 0);
                var tg = new TransformGroup();
                tg.Children.Add(mote.RenderTransform);
                tg.Children.Add(tr);
                mote.RenderTransform = tg;

                Canvas.SetLeft(mote, px);
                Canvas.SetTop(mote, py);
                dustLayer.Children.Add(mote);

                // Dissolve wave moves right-to-left toward the Gemini logo
                double delayMs = (1.0 - rx) * 125.0 + _rng.NextDouble() * 45.0;
                double durMs = 300.0 + _rng.NextDouble() * 210.0;
                if (delayMs + durMs > maxEndMs) maxEndMs = delayMs + durMs;

                double driftX = -(18.0 + _rng.NextDouble() * 34.0) * (0.4 + 0.6 * rx);
                double driftY = -12.0 + (_rng.NextDouble() - 0.62) * 32.0;

                var delay = TimeSpan.FromMilliseconds(delayMs);
                var dur = new Duration(TimeSpan.FromMilliseconds(durMs));

                var op = new DoubleAnimationUsingKeyFrames { BeginTime = delay };
                op.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                op.KeyFrames.Add(new EasingDoubleKeyFrame(0.95, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(48))));
                op.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(durMs)), easeIn));

                mote.BeginAnimation(UIElement.OpacityProperty, op);
                tr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, driftX, dur) { BeginTime = delay, EasingFunction = easeOut });
                tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, driftY, dur) { BeginTime = delay, EasingFunction = easeOut });
                var scT = (ScaleTransform)tg.Children[0];
                scT.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, 0.15, dur) { BeginTime = delay, EasingFunction = easeIn });
                scT.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, 0.15, dur) { BeginTime = delay, EasingFunction = easeIn });
            }

            var cleanup = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(maxEndMs + 60) };
            cleanup.Tick += (s, e) => {
                cleanup.Stop();
                if (_stage != null) _stage.Children.Remove(dustLayer);
            };
            cleanup.Start();
        }

        static void BuildCardCloseWindow() {
            _cardCloseWin = new Window {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Topmost = true,
                ShowInTaskbar = false,
                ShowActivated = false,
                ResizeMode = ResizeMode.NoResize,
                Width = 54,
                Height = 26,
                WindowStartupLocation = WindowStartupLocation.Manual
            };
            _cardCloseWin.SourceInitialized += (s, e) => {
                var h = new WindowInteropHelper(_cardCloseWin).Handle;
                int ex = Win32.GetWindowLong(h, Win32.GWL_EXSTYLE);
                Win32.SetWindowLong(h, Win32.GWL_EXSTYLE, ex | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE);
                Win32.SetWindowDisplayAffinity(h, Win32.WDA_EXCLUDEFROMCAPTURE);
            };
            var pill = new Border {
                Height = 24, CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(242, 22, 28, 42)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(62, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            // Drag handle (move card anywhere on screen!)
            var dragBtn = new Border {
                Width = 24, Height = 22, CornerRadius = new CornerRadius(11, 0, 0, 11),
                Background = Brushes.Transparent, Cursor = Cursors.SizeAll
            };
            dragBtn.Child = new TextBlock {
                Text = "\uE7C2",
                FontFamily = new FontFamily("Segoe MDL2 Assets, Segoe Fluent Icons"),
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.FromRgb(186, 200, 222)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            dragBtn.MouseEnter += (s, e) => dragBtn.Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
            dragBtn.MouseLeave += (s, e) => dragBtn.Background = Brushes.Transparent;
            dragBtn.PreviewMouseLeftButtonDown += (s, e) => {
                _cardDragging = true;
                Win32.GetCursorPos(out _cardDragStartCur);
                _cardDragStartL = Canvas.GetLeft(_livingCard);
                _cardDragStartT = Canvas.GetTop(_livingCard);
                dragBtn.CaptureMouse();
                e.Handled = true;
            };
            dragBtn.PreviewMouseMove += (s, e) => {
                if (!_cardDragging) return;
                if (e.LeftButton != MouseButtonState.Pressed) { _cardDragging = false; dragBtn.ReleaseMouseCapture(); return; }
                Win32.POINT cur;
                Win32.GetCursorPos(out cur);
                double nx = _cardDragStartL + (cur.X - _cardDragStartCur.X) * _dpiX;
                double ny = _cardDragStartT + (cur.Y - _cardDragStartCur.Y) * _dpiY;
                double cw = _livingCard.ActualWidth > 0 ? _livingCard.ActualWidth : 220;
                double ch = _livingCard.ActualHeight > 0 ? _livingCard.ActualHeight : 54;
                nx = Math.Max(8, Math.Min(_overlayWin.Width - cw - 8, nx));
                ny = Math.Max(8, Math.Min(_overlayWin.Height - ch - 8, ny));
                Canvas.SetLeft(_livingCard, nx);
                Canvas.SetTop(_livingCard, ny);
                _cardCloseWin.Left = _overlayWin.Left + nx + cw - 42;
                _cardCloseWin.Top = _overlayWin.Top + ny - 13;
            };
            dragBtn.PreviewMouseLeftButtonUp += (s, e) => {
                if (!_cardDragging) return;
                _cardDragging = false;
                dragBtn.ReleaseMouseCapture();
                e.Handled = true;
            };
            row.Children.Add(dragBtn);

            row.Children.Add(new Border { Width = 1, Height = 12, Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)) });

            // Close button (triggers dust disintegration!)
            var closeBtn = new Border {
                Width = 24, Height = 22, CornerRadius = new CornerRadius(0, 11, 11, 0),
                Background = Brushes.Transparent, Cursor = Cursors.Hand
            };
            closeBtn.Child = new TextBlock {
                Text = "\uE711",
                FontFamily = new FontFamily("Segoe MDL2 Assets, Segoe Fluent Icons"),
                FontSize = 9.5,
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            closeBtn.MouseEnter += (s, e) => closeBtn.Background = new SolidColorBrush(Color.FromArgb(240, 220, 53, 69));
            closeBtn.MouseLeave += (s, e) => closeBtn.Background = Brushes.Transparent;
            closeBtn.MouseLeftButtonUp += (s, e) => BeginCardClose();
            row.Children.Add(closeBtn);

            pill.Child = row;
            _cardCloseWin.Content = pill;
        }

        static void BeginCardClose() {
            if (!_cardActive || _cardPhase == "out") return;
            _cardPhase = "out";
            _cardHovered = false;
            if (_cardCloseWin != null && _cardCloseWin.IsVisible) _cardCloseWin.Hide();
            var easeIn = new ExponentialEase { EasingMode = EasingMode.EaseIn, Exponent = 4.2 };
            var dCollapse = new Duration(TimeSpan.FromMilliseconds(240));
            var dTextFade = new Duration(TimeSpan.FromMilliseconds(120));

            SpawnCardDust();
            _shellScale.CenterX = 30.0;
            _shellScale.CenterY = _livingCard.ActualHeight > 0 ? (_livingCard.ActualHeight / 2.0) : 27.0;
            _livingText.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, 0.0, dTextFade) { EasingFunction = easeIn });
            _shellScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, 0.05, dCollapse) { EasingFunction = easeIn });
            _shellScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, 0.80, dCollapse) { EasingFunction = easeIn });
            var foShell = new DoubleAnimation(1.0, 0.0, dCollapse) { EasingFunction = easeIn };
            foShell.Completed += (o, ev) => {
                if (_cardPhase != "out") return;
                var backIn = new BackEase { EasingMode = EasingMode.EaseIn, Amplitude = 0.75 };
                var dPop = new Duration(TimeSpan.FromMilliseconds(210));
                var popScale = new DoubleAnimation(1.0, 0.0, dPop) { EasingFunction = backIn };
                var popFade = new DoubleAnimation(1.0, 0.0, new Duration(TimeSpan.FromMilliseconds(190))) { EasingFunction = easeIn };
                popScale.Completed += (o2, ev2) => {
                    if (_cardPhase == "out") {
                        _cardActive = false;
                        _cardSticky = false;
                        _cardPhase = "idle";
                        _livingCard.Visibility = Visibility.Collapsed;
                    }
                };
                _logoPopScale.BeginAnimation(ScaleTransform.ScaleXProperty, popScale);
                _logoPopScale.BeginAnimation(ScaleTransform.ScaleYProperty, popScale);
                _livingLogoHost.BeginAnimation(UIElement.OpacityProperty, popFade);
            };
            _livingShell.BeginAnimation(UIElement.OpacityProperty, foShell);
        }

        static void HideCardNow() {
            _cardActive = false;
            _cardPhase = "idle";
            _livingCard.Visibility = Visibility.Collapsed;
        }

        static void MoveVirtualCursor(int pxX, int pxY) {
            if (!_cfg.VirtualCursor) return;
            double nx = (pxX * _dpiX) - _overlayWin.Left;
            double ny = (pxY * _dpiY) - _overlayWin.Top;
            if (!_vCurActive) {
                _vCurX = nx; _vCurY = ny;
                Canvas.SetLeft(_vCursor, nx - 15);
                Canvas.SetTop(_vCursor, ny - 15);
                _vCursor.Visibility = Visibility.Visible;
                _vCursor.BeginAnimation(UIElement.OpacityProperty,
                    new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(220))) {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    });
                _vCurActive = true;
            }
            _vCurTX = nx; _vCurTY = ny; _vCurIdle = 0;
        }

        static void HideVirtualCursor() {
            _vCurActive = false;
            _vCursor.Visibility = Visibility.Collapsed;
        }

        static void TriggerRipple() {
            Win32.POINT pt;
            if (!Win32.GetCursorPos(out pt)) return;
            double x = (pt.X * _dpiX) - _overlayWin.Left;
            double y = (pt.Y * _dpiY) - _overlayWin.Top;
            Canvas.SetLeft(_ripple, x - 22);
            Canvas.SetTop(_ripple, y - 22);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var d = new Duration(TimeSpan.FromMilliseconds(320));
            _ripple.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.95, 0.0, d) { EasingFunction = ease });
            _rippleScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.35, 1.5, d) { EasingFunction = ease });
            _rippleScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.35, 1.5, d) { EasingFunction = ease });
            if (_vCurActive) {
                var sq = new DoubleAnimation(0.78, 1.0, new Duration(TimeSpan.FromMilliseconds(180))) { EasingFunction = ease };
                _vCurScale.BeginAnimation(ScaleTransform.ScaleXProperty, sq);
                _vCurScale.BeginAnimation(ScaleTransform.ScaleYProperty, sq);
            }
        }

    }
}
