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
        static void BuildIslandWindow() {
            _islandWin = new Window {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Topmost = true,
                ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize,
                Width = 540,
                Height = 220,
                WindowStartupLocation = WindowStartupLocation.Manual
            };
            _islandWin.SourceInitialized += (s, e) => {
                var h = new WindowInteropHelper(_islandWin).Handle;
                Win32.MakeToolWindow(h);
            };
            _islandWin.PreviewKeyDown += (s, e) => {
                if (_confirmRow != null && _confirmRow.Visibility == Visibility.Visible) {
                    if (e.Key == Key.Enter) { RespondConfirm(true); e.Handled = true; }
                    else if (e.Key == Key.Escape) { RespondConfirm(false); e.Handled = true; }
                }
            };

            var rootStack = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 0, 0) };

            // Main frosted glass Island Pill (fixed outer window prevents DWM jitter while animating Width!)
            var pillShadow = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
            pillShadow.Children.Add(new Border {
                CornerRadius = new CornerRadius(21),
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 24, ShadowDepth = 8, Opacity = 0.50 }
            });
            _islandPill = new Border {
                CornerRadius = new CornerRadius(21),
                Background = new SolidColorBrush(Color.FromArgb(234, 15, 19, 29)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Width = 256,
                Height = 42,
                ClipToBounds = true
            };
            var pillGrid = new Grid();
            pillGrid.Children.Add(new Rectangle {
                Height = 1, Margin = new Thickness(20, 0, 20, 0),
                VerticalAlignment = VerticalAlignment.Top, Opacity = 0.65,
                Fill = new LinearGradientBrush(
                    new GradientStopCollection {
                        new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.0),
                        new GradientStop(Color.FromArgb(120, 255, 255, 255), 0.5),
                        new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0)
                    }, new Point(0, 0), new Point(1, 0))
            });

            // Persistent left slot: Gemini sparkle stays visible in BOTH Rest & Composer; smoothly crossfades to spinner when Working
            // Right margin 7px + 1px border = 8px, exact concentric center for 26px circular buttons inside 42px pill!
            var outerRow = new Grid { Margin = new Thickness(13, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            outerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            outerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _islandLeftSlot = new Grid { Width = 20, Height = 20, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
            _islandSparkScale = new ScaleTransform(1, 1);
            var iBrush = MakeGeminiBrush(out _iSpark0, out _iSpark1, out _iSpark2, out _islandSparkRot);
            _islandSparkHost = new Grid { Width = 20, Height = 20, Opacity = 1 };
            _islandSparkHost.Children.Add(new System.Windows.Shapes.Path {
                Width = 17, Height = 17, Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Data = Geometry.Parse(SparkleData), Fill = iBrush,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _islandSparkScale
            });
            _islandSparkHost.MouseLeftButtonUp += (s, e) => { if (!_isWorking && !_islandMovedDuringDrag) OpenComposer(); };
            _islandLeftSlot.Children.Add(_islandSparkHost);

            _islandSpinnerHost = new Grid { Width = 15, Height = 15, Opacity = 0, Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _islandSpinnerHost.Children.Add(new Ellipse {
                Stroke = new SolidColorBrush(Color.FromArgb(52, 255, 255, 255)),
                StrokeThickness = 1.6
            });
            _spinnerRot = new RotateTransform(0, 7.5, 7.5);
            _islandSpinnerHost.Children.Add(new System.Windows.Shapes.Path {
                Stroke = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)),
                StrokeThickness = 1.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Data = Geometry.Parse("M 7.5,0.8 A 6.7,6.7 0 0 1 14.2,7.5"),
                RenderTransform = _spinnerRot
            });
            _islandLeftSlot.Children.Add(_islandSpinnerHost);
            Grid.SetColumn(_islandLeftSlot, 0);
            outerRow.Children.Add(_islandLeftSlot);

            // Right content area holds Rest / Working / Composer rows with smooth transitions
            var contentArea = new Grid { VerticalAlignment = VerticalAlignment.Center };

            // Rest Row (Grid pins close button flush & concentric to right edge)
            _restMove = new TranslateTransform(0, 0);
            _restRow = new Grid { VerticalAlignment = VerticalAlignment.Center, RenderTransform = _restMove };
            _restRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _restRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _hintText = new TextBlock {
                Text = "Bir şey yaz veya sor...",
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 13.5, Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.IBeam
            };
            _hintText.MouseLeftButtonUp += (s, e) => { if (!_islandMovedDuringDrag) OpenComposer(); };
            Grid.SetColumn(_hintText, 0);
            _restRow.Children.Add(_hintText);

            var closeBtn = MakeIconButton("\uE711", 26, (s, e) => Application.Current.Shutdown());
            closeBtn.Margin = new Thickness(6, 0, 0, 0);
            Grid.SetColumn(closeBtn, 1);
            _restRow.Children.Add(closeBtn);
            contentArea.Children.Add(_restRow);

            // Working / Thinking Row (Skydive-style spinner in left slot + label + Stop button pinned flush right)
            _workingMove = new TranslateTransform(0, 0);
            _workingRow = new Grid { Visibility = Visibility.Collapsed, Opacity = 0, VerticalAlignment = VerticalAlignment.Center, RenderTransform = _workingMove };
            _workingRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _workingRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _shimmerMove = new TranslateTransform(-1.0, 0);
            var shimmerBrush = new LinearGradientBrush(
                new GradientStopCollection {
                    new GradientStop(Color.FromRgb(126, 136, 154), 0.0),
                    new GradientStop(Color.FromRgb(126, 136, 154), 0.30),
                    new GradientStop(Color.FromRgb(255, 255, 255), 0.50),
                    new GradientStop(Color.FromRgb(126, 136, 154), 0.70),
                    new GradientStop(Color.FromRgb(126, 136, 154), 1.0)
                }, new Point(0, 0.5), new Point(1, 0.5)) {
                RelativeTransform = _shimmerMove
            };
            _workingText = new TextBlock {
                Text = _cfg.Lang == "tr" ? "Düşünüyor..." : "Thinking...",
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 13.5, FontWeight = FontWeights.Medium,
                Foreground = shimmerBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_workingText, 0);
            _workingRow.Children.Add(_workingText);

            var stopBtn = new Border {
                Width = 26, Height = 26, CornerRadius = new CornerRadius(13),
                Margin = new Thickness(8, 0, 0, 0), Cursor = Cursors.Hand,
                Background = new SolidColorBrush(Color.FromRgb(236, 236, 238)),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = _cfg.Lang == "tr" ? "Durdur" : "Stop"
            };
            stopBtn.Child = new Border {
                Width = 8.5, Height = 8.5, CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(Color.FromRgb(28, 30, 36)),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            stopBtn.MouseEnter += (s, e) => stopBtn.Background = new SolidColorBrush(Color.FromRgb(212, 212, 216));
            stopBtn.MouseLeave += (s, e) => stopBtn.Background = new SolidColorBrush(Color.FromRgb(236, 236, 238));
            stopBtn.MouseLeftButtonUp += (s, e) => {
                try { File.WriteAllText(CancelFile, DateTimeOffset.UtcNow.ToString("o"), Encoding.UTF8); } catch { }
                SetWorking(false);
                FlashStateTheme("error", 560);
            };
            Grid.SetColumn(stopBtn, 1);
            _workingRow.Children.Add(stopBtn);
            contentArea.Children.Add(_workingRow);

            // Detailed Confirmation Card Row (header + optional monospace command/detail box + icon buttons)
            _confirmMove = new TranslateTransform(0, 0);
            _confirmRow = new Grid { Visibility = Visibility.Collapsed, Opacity = 0, VerticalAlignment = VerticalAlignment.Center, RenderTransform = _confirmMove, Margin = new Thickness(0, 12, 6, 12) };
            _confirmRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _confirmRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _confirmRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _confirmText = new TextBlock {
                Text = "",
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 13.5, FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 8)
            };
            Grid.SetRow(_confirmText, 0);
            _confirmRow.Children.Add(_confirmText);

            _confirmDetailBox = new Border {
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.FromArgb(200, 9, 12, 20)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 4, 10),
                Visibility = Visibility.Collapsed
            };
            _confirmDetailText = new TextBlock {
                Text = "",
                FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New"),
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromRgb(186, 204, 232)),
                TextWrapping = TextWrapping.Wrap
            };
            _confirmDetailBox.Child = _confirmDetailText;
            Grid.SetRow(_confirmDetailBox, 1);
            _confirmRow.Children.Add(_confirmDetailBox);

            var confirmBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            bool isTr = _cfg.Lang == "tr";

            var denyBtn = new Border {
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(11, 6, 12, 6),
                Margin = new Thickness(0, 0, 7, 0),
                Background = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            var denyStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            denyStack.Children.Add(new TextBlock {
                Text = "\uE711", FontFamily = new FontFamily("Segoe MDL2 Assets, Segoe Fluent Icons"),
                FontSize = 10.5, Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center
            });
            denyStack.Children.Add(new TextBlock {
                Text = isTr ? "İptal" : "Cancel",
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 12.2, FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                VerticalAlignment = VerticalAlignment.Center
            });
            denyBtn.Child = denyStack;
            denyBtn.MouseEnter += (s, e) => denyBtn.Background = new SolidColorBrush(Color.FromArgb(62, 239, 68, 68));
            denyBtn.MouseLeave += (s, e) => denyBtn.Background = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255));
            denyBtn.MouseLeftButtonUp += (s, e) => RespondConfirm(false);
            confirmBtns.Children.Add(denyBtn);

            var approveBtn = new Border {
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(12, 6, 13, 6),
                Background = new SolidColorBrush(Color.FromRgb(238, 240, 244)),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            var approveStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            approveStack.Children.Add(new TextBlock {
                Text = "\uE73E", FontFamily = new FontFamily("Segoe MDL2 Assets, Segoe Fluent Icons"),
                FontSize = 11, FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(17, 24, 39)),
                Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center
            });
            approveStack.Children.Add(new TextBlock {
                Text = isTr ? "Onayla" : "Approve",
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 12.2, FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(17, 24, 39)),
                VerticalAlignment = VerticalAlignment.Center
            });
            approveBtn.Child = approveStack;
            approveBtn.MouseEnter += (s, e) => approveBtn.Background = new SolidColorBrush(Color.FromRgb(110, 231, 183));
            approveBtn.MouseLeave += (s, e) => approveBtn.Background = new SolidColorBrush(Color.FromRgb(238, 240, 244));
            approveBtn.MouseLeftButtonUp += (s, e) => RespondConfirm(true);
            confirmBtns.Children.Add(approveBtn);

            Grid.SetRow(confirmBtns, 2);
            _confirmRow.Children.Add(confirmBtns);
            contentArea.Children.Add(_confirmRow);

            // Expanded Prompt Composer Row (Gemini logo stays visible on left!)
            _composerMove = new TranslateTransform(0, 0);
            _composerRow = new Grid { Visibility = Visibility.Collapsed, Opacity = 0, VerticalAlignment = VerticalAlignment.Center, RenderTransform = _composerMove };
            _composerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _composerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var inputHost = new Grid { VerticalAlignment = VerticalAlignment.Center };
            _promptPlaceholder = new TextBlock {
                Text = _cfg.Lang == "tr" ? "Bir şey yaz veya sor..." : "Ask or type a task...",
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 13.8, Foreground = new SolidColorBrush(Color.FromArgb(120, 203, 213, 225)),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 0),
                IsHitTestVisible = false
            };
            inputHost.Children.Add(_promptPlaceholder);

            _promptBox = new TextBox {
                Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Foreground = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                CaretBrush = new SolidColorBrush(Color.FromRgb(125, 211, 252)),
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 13.8, VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(2, 10, 8, 10),
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MaxHeight = 156
            };
            _promptBox.TextChanged += (s, e) => {
                UpdateSendButtonState();
                if (_composerOpen) UpdateComposerHeight();
            };
            _promptBox.PreviewKeyDown += (s, e) => {
                if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) {
                    SubmitPrompt(_promptBox.Text.Trim());
                    e.Handled = true;
                } else if (e.Key == Key.Escape) {
                    CloseComposer();
                    e.Handled = true;
                }
            };
            inputHost.Children.Add(_promptBox);
            Grid.SetColumn(inputHost, 0);
            _composerRow.Children.Add(inputHost);

            _composerActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var actions = _composerActions;
            var sendScale = new ScaleTransform(1, 1);
            _sendBtn = new Border {
                Width = 26, Height = 26, CornerRadius = new CornerRadius(13),
                Background = new SolidColorBrush(Color.FromArgb(32, 255, 255, 255)),
                Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = sendScale
            };
            _sendArrow = new System.Windows.Shapes.Path {
                Width = 14, Height = 14, Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Stroke = new SolidColorBrush(Color.FromArgb(135, 255, 255, 255)),
                StrokeThickness = 1.85,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Data = Geometry.Parse("M 7,12 L 7,3.2 M 3.3,6.9 L 7,3.2 L 10.7,6.9")
            };
            _sendBtn.Child = _sendArrow;
            _sendBtn.MouseEnter += (s, e) => {
                var sc = new DoubleAnimation(1.08, new Duration(TimeSpan.FromMilliseconds(120))) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                sendScale.BeginAnimation(ScaleTransform.ScaleXProperty, sc);
                sendScale.BeginAnimation(ScaleTransform.ScaleYProperty, sc);
            };
            _sendBtn.MouseLeave += (s, e) => {
                var sc = new DoubleAnimation(1.0, new Duration(TimeSpan.FromMilliseconds(140))) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                sendScale.BeginAnimation(ScaleTransform.ScaleXProperty, sc);
                sendScale.BeginAnimation(ScaleTransform.ScaleYProperty, sc);
            };
            _sendBtn.MouseLeftButtonUp += (s, e) => SubmitPrompt(_promptBox.Text.Trim());
            actions.Children.Add(_sendBtn);

            var cancelBtn = MakeIconButton("\uE711", 26, (s, e) => CloseComposer());
            cancelBtn.Margin = new Thickness(4, 0, 0, 0);
            actions.Children.Add(cancelBtn);
            Grid.SetColumn(actions, 1);
            _composerRow.Children.Add(actions);
            contentArea.Children.Add(_composerRow);

            Grid.SetColumn(contentArea, 1);
            outerRow.Children.Add(contentArea);

            pillGrid.Children.Add(outerRow);
            _islandPill.Child = pillGrid;
            pillShadow.Children.Add(_islandPill);
            rootStack.Children.Add(pillShadow);

            // Smooth click-vs-drag anywhere on the pill so the user can park it anywhere on screen
            _islandPill.PreviewMouseLeftButtonDown += (s, e) => {
                // Don't hijack typing/caret selection inside the prompt TextBox
                if (_composerOpen && e.OriginalSource is FrameworkElement && IsDescendantOf((DependencyObject)e.OriginalSource, _promptBox)) return;
                _isDraggingIsland = true;
                _islandMovedDuringDrag = false;
                Win32.GetCursorPos(out _dragStartCursor);
                _dragStartLeft = _islandWin.Left;
                _dragStartTop = _islandWin.Top;
            };
            _islandPill.PreviewMouseMove += (s, e) => {
                if (!_isDraggingIsland) return;
                if (e.LeftButton != MouseButtonState.Pressed) { _isDraggingIsland = false; return; }
                Win32.POINT cur;
                Win32.GetCursorPos(out cur);
                double dx = (cur.X - _dragStartCursor.X) * _dpiX;
                double dy = (cur.Y - _dragStartCursor.Y) * _dpiY;
                if (!_islandMovedDuringDrag && (Math.Abs(dx) > 5 || Math.Abs(dy) > 5)) {
                    _islandMovedDuringDrag = true;
                    _islandCustomPos = true;
                    _islandPill.CaptureMouse();
                    _islandPill.Cursor = Cursors.SizeAll;
                }
                if (_islandMovedDuringDrag) {
                    var vs = SystemParameters.VirtualScreenLeft;
                    var vt = SystemParameters.VirtualScreenTop;
                    var vr = vs + SystemParameters.VirtualScreenWidth - _islandWin.Width;
                    var vb = vt + SystemParameters.VirtualScreenHeight - 54;
                    _islandWin.Left = Math.Max(vs - 80, Math.Min(vr + 80, _dragStartLeft + dx));
                    _islandWin.Top = Math.Max(vt, Math.Min(vb, _dragStartTop + dy));
                }
            };
            _islandPill.PreviewMouseLeftButtonUp += (s, e) => {
                if (!_isDraggingIsland) return;
                _isDraggingIsland = false;
                if (_islandMovedDuringDrag) {
                    _islandPill.ReleaseMouseCapture();
                    _islandPill.Cursor = null;
                    e.Handled = true;
                }
            };

            _islandWin.Content = rootStack;
            CenterIsland();
        }

        static bool IsDescendantOf(DependencyObject node, DependencyObject ancestor) {
            while (node != null) {
                if (node == ancestor) return true;
                node = VisualTreeHelper.GetParent(node);
            }
            return false;
        }

        static void UpdateSendButtonState() {
            bool hasText = !string.IsNullOrWhiteSpace(_promptBox.Text);
            if (_promptPlaceholder != null) {
                _promptPlaceholder.Visibility = string.IsNullOrEmpty(_promptBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_sendBtn != null && _sendArrow != null) {
                _sendBtn.Background = hasText
                    ? new SolidColorBrush(Color.FromRgb(238, 240, 244))
                    : new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
                _sendArrow.Stroke = hasText
                    ? new SolidColorBrush(Color.FromRgb(20, 23, 32))
                    : new SolidColorBrush(Color.FromArgb(125, 255, 255, 255));
            }
        }

        static void CenterIsland() {
            if (_islandCustomPos) return;
            var sc = Forms.Screen.PrimaryScreen.Bounds;
            double w = _islandWin.Width > 0 ? _islandWin.Width : 540;
            _islandWin.Left = (sc.Left * _dpiX) + (((sc.Width * _dpiX) - w) / 2.0);
            _islandWin.Top = (sc.Top * _dpiY) + 2;
        }

        static Border MakeIconButton(string glyph, double size, MouseButtonEventHandler onClick) {
            var b = new Border {
                Width = size, Height = size, CornerRadius = new CornerRadius(size / 2),
                Background = Brushes.Transparent, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center
            };
            b.Child = new TextBlock {
                Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets, Segoe Fluent Icons"),
                FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(180, 192, 210)),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            b.MouseEnter += (s, e) => b.Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));
            b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
            b.MouseLeftButtonUp += onClick;
            return b;
        }

        static void AnimatePillHeight(double targetH) {
            if (Math.Abs(targetH - _targetPillHeight) < 1.0) return;
            _targetPillHeight = targetH;
            var ease = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5.0 };
            _islandPill.BeginAnimation(FrameworkElement.HeightProperty, new DoubleAnimation(targetH, new Duration(TimeSpan.FromMilliseconds(220))) { EasingFunction = ease });

            bool multi = targetH > 46;
            if (_islandLeftSlot != null) {
                _islandLeftSlot.VerticalAlignment = multi ? VerticalAlignment.Bottom : VerticalAlignment.Center;
                _islandLeftSlot.Margin = multi ? new Thickness(0, 0, 10, 11) : new Thickness(0, 0, 10, 0);
            }
            if (_composerActions != null) {
                _composerActions.VerticalAlignment = multi ? VerticalAlignment.Bottom : VerticalAlignment.Center;
                _composerActions.Margin = multi ? new Thickness(0, 0, 0, 8) : new Thickness(0);
            }
        }

        static void UpdateComposerHeight() {
            string txt = _promptBox.Text;
            if (string.IsNullOrEmpty(txt)) {
                AnimatePillHeight(42);
                return;
            }
            string measure = txt.EndsWith("\n") ? (txt + " ") : txt;
            double textW = _promptBox.ActualWidth > 60 ? (_promptBox.ActualWidth - 12) : 336;
            var ft = new FormattedText(
                measure,
                System.Globalization.CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                new Typeface(_promptBox.FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                _promptBox.FontSize,
                Brushes.White,
                VisualTreeHelper.GetDpi(_islandWin).PixelsPerDip
            );
            ft.MaxTextWidth = textW;
            ft.Trimming = TextTrimming.None;
            double needed = Math.Ceiling(ft.Height) + 22; // top/bottom padding + border
            double clamped = Math.Max(42, Math.Min(180, needed));
            AnimatePillHeight(clamped);
        }

        static void AnimateIslandState(string mode) {
            var easeExp = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5.2 };
            var easeCubic = new CubicEase { EasingMode = EasingMode.EaseOut };
            var dWidth = new Duration(TimeSpan.FromMilliseconds(280));
            var dIn = new Duration(TimeSpan.FromMilliseconds(220));
            var dIcon = new Duration(TimeSpan.FromMilliseconds(190));

            double targetW = mode == "composer" ? 460 : (mode == "confirm" ? 460 : (mode == "working" ? 188 : 256));
            _islandPill.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(targetW, dWidth) { EasingFunction = easeExp });
            if (mode == "confirm") {
                // Measure exact confirmation card height cleanly (title + optional monospace box + button row + padding)
                double titleW = 398;
                var ftTitle = new FormattedText(
                    _confirmText != null ? (_confirmText.Text ?? "") : "",
                    System.Globalization.CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                    13.5, Brushes.White,
                    VisualTreeHelper.GetDpi(_islandWin).PixelsPerDip);
                ftTitle.MaxTextWidth = titleW;
                double h = 12 + Math.Ceiling(ftTitle.Height) + 8;
                if (_confirmDetailBox != null && _confirmDetailBox.Visibility == Visibility.Visible) {
                    var ftDet = new FormattedText(
                        _confirmDetailText.Text ?? "",
                        System.Globalization.CultureInfo.CurrentUICulture,
                        FlowDirection.LeftToRight,
                        new Typeface(new FontFamily("Cascadia Mono, Consolas, Courier New"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                        12.0, Brushes.White,
                        VisualTreeHelper.GetDpi(_islandWin).PixelsPerDip);
                    ftDet.MaxTextWidth = titleW - 22;
                    h += Math.Ceiling(ftDet.Height) + 16 + 10;
                }
                h += 30 + 14; // button row + bottom padding
                double cH = Math.Max(84, Math.Min(200, h));
                AnimatePillHeight(cH);
                if (_islandLeftSlot != null) {
                    _islandLeftSlot.VerticalAlignment = VerticalAlignment.Top;
                    _islandLeftSlot.Margin = new Thickness(0, 12, 10, 0);
                }
            } else if (mode != "composer") {
                if (_islandLeftSlot != null) {
                    _islandLeftSlot.VerticalAlignment = VerticalAlignment.Center;
                    _islandLeftSlot.Margin = new Thickness(0, 0, 10, 0);
                }
                AnimatePillHeight(42);
            } else {
                UpdateComposerHeight();
            }

            // Keep Gemini sparkle visible in ALL states (rest, composer, confirm, and thinking!)
            _islandSpinnerHost.Visibility = Visibility.Collapsed;
            _islandSpinnerHost.Opacity = 0;
            _islandSparkHost.Visibility = Visibility.Visible;
            _islandSparkHost.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, dIcon) { EasingFunction = easeCubic });

            // Switch active row with smooth fade + subtle horizontal glide
            UIElement showEl = mode == "composer" ? (UIElement)_composerRow : (mode == "confirm" ? (UIElement)_confirmRow : (mode == "working" ? (UIElement)_workingRow : (UIElement)_restRow));
            TranslateTransform showMove = mode == "composer" ? _composerMove : (mode == "confirm" ? _confirmMove : (mode == "working" ? _workingMove : _restMove));

            if (showEl != _restRow) _restRow.Visibility = Visibility.Collapsed;
            if (showEl != _composerRow) _composerRow.Visibility = Visibility.Collapsed;
            if (showEl != _workingRow) _workingRow.Visibility = Visibility.Collapsed;
            if (_confirmRow != null && showEl != _confirmRow) _confirmRow.Visibility = Visibility.Collapsed;

            showEl.Visibility = Visibility.Visible;
            showEl.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, dIn) { EasingFunction = easeCubic });
            showMove.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(8.0, 0.0, dWidth) { EasingFunction = easeExp });
        }


        static void ShowConfirm(string message, string detail) {
            if (string.IsNullOrWhiteSpace(message)) return;
            if (!_islandWin.IsVisible) {
                _islandWin.Show();
                CenterIsland();
            }
            _composerOpen = false;
            _isWorking = false;
            _confirmText.Text = message;
            if (!string.IsNullOrWhiteSpace(detail)) {
                _confirmDetailText.Text = detail;
                _confirmDetailBox.Visibility = Visibility.Visible;
            } else {
                _confirmDetailText.Text = "";
                _confirmDetailBox.Visibility = Visibility.Collapsed;
            }
            // Keep Gemini logo in iconic blue/purple/pink (never orange!) and turn ON the aurora overlay softly
            ApplyOverlayTheme("working");
            SetOverlayGlow(true);
            AnimateIslandState("confirm");
            _islandWin.Activate();
        }

        static void RespondConfirm(bool approved) {
            if (_updateConfirmActive) {
                _updateConfirmActive = false;
                AnimateIslandState("rest");
                if (approved) {
                    ApplyUpdateAndRestart();
                } else {
                    SetOverlayGlow(false);
                }
                return;
            }
            try {
                var payload = new Dictionary<string, object> {
                    { "approved", approved },
                    { "respondedAt", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }
                };
                File.WriteAllText(ConfirmFile, Json.Serialize(payload), Encoding.UTF8);
            } catch { }
            AnimateIslandState("rest");
            FlashStateTheme(approved ? "success" : "error", 520);
        }

        static void SetWorking(bool on) {
            _isWorking = on;
            if (on) {
                _composerOpen = false;
                _promptBox.Text = "";
                UpdateSendButtonState();
                AnimateIslandState("working");
            } else {
                // Always clear glow when task ends or user hits Stop
                SetOverlayGlow(false);
                AnimateIslandState("rest");
            }
        }

        static void OpenComposer() {
            if (!_islandWin.IsVisible) {
                _islandWin.Show();
                CenterIsland();
            }
            if (_composerOpen) { _promptBox.Focus(); return; }
            _isWorking = false;
            _composerOpen = true;
            UpdateSendButtonState();
            AnimateIslandState("composer");
            _islandWin.Activate();
            _promptBox.Focus();
        }

        static void CloseComposer() {
            _composerOpen = false;
            _promptBox.Text = "";
            UpdateSendButtonState();
            AnimateIslandState("rest");
        }

        static void SubmitPrompt(string text) {
            if (string.IsNullOrWhiteSpace(text)) { CloseComposer(); return; }
            try {
                if (File.Exists(CancelFile)) File.Delete(CancelFile);
                var payload = new Dictionary<string, object> {
                    { "prompt", text },
                    { "submittedAt", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() },
                    { "lang", _cfg.Lang }
                };
                File.WriteAllText(PromptFile, Json.Serialize(payload), Encoding.UTF8);
            } catch { }
            // No "Aldım" card! Just switch cleanly to the spinning working pill with Stop button.
            SetWorking(true);
        }

    }
}
