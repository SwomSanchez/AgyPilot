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
        static void SetupTrayIcon() {
            try {
                bool tr = _cfg.Lang == "tr";
                System.Drawing.Icon ico = null;
                try {
                    string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                    if (File.Exists(exePath)) ico = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                } catch { }

                BuildTrayMenuWindow();

                _trayIcon = new Forms.NotifyIcon {
                    Icon = ico ?? System.Drawing.SystemIcons.Application,
                    Text = "AgyPilot",
                    Visible = true
                };
                _trayIcon.MouseUp += (s, e) => {
                    if (e.Button == Forms.MouseButtons.Right) {
                        var pt = Forms.Cursor.Position;
                        Application.Current.Dispatcher.BeginInvoke(new Action(() => ShowTrayMenu(pt.X, pt.Y)));
                    } else if (e.Button == Forms.MouseButtons.Left) {
                        Application.Current.Dispatcher.BeginInvoke(new Action(() => {
                            if (_trayMenuWin != null && _trayMenuWin.IsVisible) _trayMenuWin.Hide();
                            if (!_islandWin.IsVisible) ShowIslandFromTray();
                            else if (_composerOpen) CloseComposer();
                            else OpenComposer();
                        }));
                    }
                };
            } catch { }
        }

        static Border MakeTrayMenuItem(string glyph, string label, string hint, bool danger, out TextBlock labelOut, Action onClick) {
            var row = new Border {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 8, 10, 8),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var fg = danger ? new SolidColorBrush(Color.FromRgb(252, 165, 165)) : new SolidColorBrush(Color.FromRgb(236, 240, 246));
            var iconFg = danger ? new SolidColorBrush(Color.FromRgb(248, 113, 113)) : new SolidColorBrush(Color.FromRgb(180, 194, 214));

            var icon = new TextBlock {
                Text = glyph,
                FontFamily = new FontFamily("Segoe MDL2 Assets, Segoe Fluent Icons"),
                FontSize = 12, Foreground = iconFg,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            Grid.SetColumn(icon, 0);
            g.Children.Add(icon);

            labelOut = new TextBlock {
                Text = label,
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 13, Foreground = fg,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 14, 0)
            };
            Grid.SetColumn(labelOut, 1);
            g.Children.Add(labelOut);

            if (!string.IsNullOrEmpty(hint)) {
                var hk = new TextBlock {
                    Text = hint,
                    FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Color.FromRgb(120, 134, 156)),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(hk, 2);
                g.Children.Add(hk);
            }

            row.Child = g;
            row.MouseEnter += (s, e) => row.Background = danger
                ? new SolidColorBrush(Color.FromArgb(40, 239, 68, 68))
                : new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));
            row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (s, e) => {
                if (_trayMenuWin != null) _trayMenuWin.Hide();
                onClick();
            };
            return row;
        }

        private static long _lastTrayCloseMs = 0;

        static void BuildTrayMenuWindow() {
            bool tr = _cfg.Lang == "tr";
            _trayMenuWin = new Window {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Topmost = true,
                ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.Manual
            };
            _trayMenuWin.SourceInitialized += (s, e) => Win32.MakeToolWindow(new WindowInteropHelper(_trayMenuWin).Handle);
            _trayMenuWin.Deactivated += (s, e) => {
                _lastTrayCloseMs = Environment.TickCount;
                _trayMenuWin.Hide();
            };
            _trayMenuWin.KeyDown += (s, e) => { if (e.Key == Key.Escape) _trayMenuWin.Hide(); };

            _trayMenuScale = new ScaleTransform(0.94, 0.94);
            _trayMenuMove = new TranslateTransform(0, 6);
            var tg = new TransformGroup();
            tg.Children.Add(_trayMenuScale);
            tg.Children.Add(_trayMenuMove);

            var wrap = new Grid {
                Margin = new Thickness(12, 12, 12, 12),
                RenderTransformOrigin = new Point(0.5, 1.0),
                RenderTransform = tg
            };
            wrap.Children.Add(new Border {
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 22, ShadowDepth = 8, Opacity = 0.55 }
            });

            var body = new Border {
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromArgb(240, 16, 20, 30)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                MinWidth = 220
            };
            var inner = new Grid();
            inner.Children.Add(new Rectangle {
                Height = 1, Margin = new Thickness(14, 0, 14, 0),
                VerticalAlignment = VerticalAlignment.Top, Opacity = 0.65,
                Fill = new LinearGradientBrush(
                    new GradientStopCollection {
                        new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.0),
                        new GradientStop(Color.FromArgb(115, 255, 255, 255), 0.5),
                        new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0)
                    }, new Point(0, 0), new Point(1, 0))
            });

            var stack = new StackPanel { Margin = new Thickness(6) };
            TextBlock dummy1, dummy2;

            stack.Children.Add(MakeTrayMenuItem("\uE70F", tr ? "Adayı aç" : "Open composer", "Ctrl+Shift+Space", false, out dummy1, () => {
                if (!_islandWin.IsVisible) ShowIslandFromTray();
                else OpenComposer();
            }));

            stack.Children.Add(MakeTrayMenuItem("\uE890", tr ? "Adayı gizle" : "Hide island", null, false, out _trayToggleLabel, () => {
                if (_islandWin.IsVisible) HideIslandToTray(); else ShowIslandFromTray();
            }));

            stack.Children.Add(MakeTrayMenuItem("\uE72C", tr ? "Adayı ortala" : "Reset island position", null, false, out dummy2, () => {
                _islandCustomPos = false;
                if (!_islandWin.IsVisible) _islandWin.Show();
                CenterIsland();
            }));

            TextBlock dummy3;
            stack.Children.Add(MakeTrayMenuItem("\uE895", tr ? "Güncelleme kontrol et" : "Check for updates", null, false, out dummy3, () => {
                CheckForUpdatesAsync(true);
            }));

            stack.Children.Add(new Border {
                Height = 1, Margin = new Thickness(8, 5, 8, 5),
                Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255))
            });

            stack.Children.Add(MakeTrayMenuItem("\uE7E8", tr ? "Çıkış" : "Exit", null, true, out dummy2, () => {
                Application.Current.Shutdown();
            }));

            inner.Children.Add(stack);
            body.Child = inner;
            wrap.Children.Add(body);
            _trayMenuWin.Content = wrap;
        }

        static void ShowTrayMenu(int pxX, int pxY) {
            if (_trayMenuWin == null) return;
            if (_trayMenuWin.IsVisible) { _trayMenuWin.Hide(); return; }
            if (unchecked(Environment.TickCount - (int)_lastTrayCloseMs) < 180) return;
            bool tr = _cfg.Lang == "tr";
            if (_trayToggleLabel != null) {
                _trayToggleLabel.Text = _islandWin.IsVisible
                    ? (tr ? "Adayı gizle" : "Hide island")
                    : (tr ? "Adayı göster" : "Show island");
            }
            _trayMenuWin.Measure(new Size(400, 400));
            double mw = _trayMenuWin.DesiredSize.Width > 0 ? _trayMenuWin.DesiredSize.Width : 244;
            double mh = _trayMenuWin.DesiredSize.Height > 0 ? _trayMenuWin.DesiredSize.Height : 148;

            var wa = Forms.Screen.FromPoint(new System.Drawing.Point(pxX, pxY)).WorkingArea;
            double wx = (pxX * _dpiX) - (mw / 2.0);
            double wy = (pxY * _dpiY) - mh + 6;
            double minX = wa.Left * _dpiX + 6;
            double maxX = wa.Right * _dpiX - mw - 6;
            double minY = wa.Top * _dpiY + 6;
            double maxY = wa.Bottom * _dpiY - mh - 4;
            _trayMenuWin.Left = Math.Max(minX, Math.Min(maxX, wx));
            _trayMenuWin.Top = Math.Max(minY, Math.Min(maxY, wy));

            // Set initial animation state BEFORE Show() so frame 1 never flashes at 100% opacity!
            var wrap = (UIElement)_trayMenuWin.Content;
            wrap.BeginAnimation(UIElement.OpacityProperty, null);
            _trayMenuScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _trayMenuScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _trayMenuMove.BeginAnimation(TranslateTransform.YProperty, null);
            wrap.Opacity = 0.0;
            _trayMenuScale.ScaleX = 0.94;
            _trayMenuScale.ScaleY = 0.94;
            _trayMenuMove.Y = 7.0;

            _trayMenuWin.Show();
            _trayMenuWin.Activate();

            var ease = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5.0 };
            var d = new Duration(TimeSpan.FromMilliseconds(165));
            wrap.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, d) { EasingFunction = ease });
            _trayMenuScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, d) { EasingFunction = ease });
            _trayMenuScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, d) { EasingFunction = ease });
            _trayMenuMove.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(7.0, 0.0, d) { EasingFunction = ease });
        }

    }
}
