using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Windows.Forms; // Для трея
using Drawing = System.Drawing; // Чтобы не было конфликта имен с WPF

namespace DalimoDesktopinfo
{
    public partial class MainWindow : Window
    {
        private const string AboutInformation = "DalimoDesktopInfo\n\nАвтор: ZubovDS\nВерсия: 1.3.6\n\n© MadLab 2026";

        private DispatcherTimer _updateTimer;
        private DispatcherTimer _autoResetTimer; // Таймер для возврата окна
        private DispatcherTimer _toastTimer;
        private DispatcherTimer _restoreAfterMinimizeTimer;
        private DispatcherTimer _holidayTimer;
        private DispatcherTimer _yearProgressTimer;
        private DispatcherTimer _wishTimer;
        private DispatcherTimer _snowTimer;
        private DateTime _bootTime;
        private string _diagnosticResults = "Диагностика ещё не запускалась.";
        private bool _diagnosticsRunning;
        private string _themeMode = "Auto";
        private bool _isNewYearTheme;
        private bool _showingNewYearWish;
        private bool _snowflakesCreated;
        private readonly Random _random = new Random();
        private readonly List<Snowflake> _snowflakes = new List<Snowflake>();

        private NotifyIcon _notifyIcon; // Иконка в трее
                                        // 1. Объявляем системную функцию (безопасно и надёжно)
        [DllImport("kernel32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern long GetTickCount64();

        public MainWindow()
        {
            InitializeComponent();
            this.Loaded += MainWindow_Loaded;
            this.Closing += MainWindow_Closing;
            this.StateChanged += MainWindow_StateChanged;
            this.IsVisibleChanged += MainWindow_IsVisibleChanged;

            _bootTime = DateTime.Now.AddMilliseconds(-GetTickCount64());

            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _toastTimer.Tick += (s, e) =>
            {
                ToastPanel.Visibility = Visibility.Collapsed;
                _toastTimer.Stop();
            };

            _restoreAfterMinimizeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _restoreAfterMinimizeTimer.Tick += (s, e) =>
            {
                _restoreAfterMinimizeTimer.Stop();
                if (Visibility == Visibility.Visible && WindowState == WindowState.Minimized)
                {
                    WindowState = WindowState.Normal;
                }
            };

            // Таймер обновления данных (каждые 5 секунд)
            _updateTimer = new DispatcherTimer();
            _updateTimer.Interval = TimeSpan.FromSeconds(5);
            _updateTimer.Tick += (s, e) => UpdateData();
            _updateTimer.Start();

            // Таймер возврата окна на место (каждую минуту)
            _autoResetTimer = new DispatcherTimer();
            _autoResetTimer.Interval = TimeSpan.FromMinutes(1);
            _autoResetTimer.Tick += (s, e) => ResetWindowPosition();
            _autoResetTimer.Start();

            InitializeTrayIcon();
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            ApplySettings();
            InitializeHolidayFeatures();
            ResetWindowPosition();
        }

        private void InitializeHolidayFeatures()
        {
            if (_holidayTimer != null) return;

            UpdateNewYearCountdown();
            UpdateYearProgress();
            UpdateThemeForDate();

            _holidayTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            _holidayTimer.Tick += (s, e) =>
            {
                UpdateNewYearCountdown();
                UpdateThemeForDate();
            };
            _holidayTimer.Start();

            _yearProgressTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(1) };
            _yearProgressTimer.Tick += (s, e) => UpdateYearProgress();
            _yearProgressTimer.Start();

            _wishTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _wishTimer.Tick += (s, e) =>
            {
                _wishTimer.Stop();
                _showingNewYearWish = false;
                UpdateNewYearCountdown();
            };

            _snowTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _snowTimer.Tick += (s, e) => UpdateSnowflakes();
            if (_isNewYearTheme && IsVisible) _snowTimer.Start();
        }

        private void UpdateNewYearCountdown()
        {
            if (_showingNewYearWish) return;

            var now = DateTime.Now;
            var nextNewYear = new DateTime(now.Year + 1, 1, 1);
            var remaining = nextNewYear - now;
            NewYearCountdown.Text = string.Format(
                "🥨 До Нового года: {0} {1} {2}ч {3}м 🔔",
                remaining.Days,
                GetDayWord(remaining.Days),
                remaining.Hours,
                remaining.Minutes);
        }

        private static string GetDayWord(int days)
        {
            var lastTwoDigits = days % 100;
            if (lastTwoDigits >= 11 && lastTwoDigits <= 14) return "дней";

            switch (days % 10)
            {
                case 1: return "день";
                case 2:
                case 3:
                case 4: return "дня";
                default: return "дней";
            }
        }

        private void UpdateYearProgress()
        {
            var now = DateTime.Now;
            var yearStart = new DateTime(now.Year, 1, 1);
            var nextNewYear = new DateTime(now.Year + 1, 1, 1);
            var progress = (now - yearStart).TotalMilliseconds / (nextNewYear - yearStart).TotalMilliseconds * 100;
            NewYearProgress.Value = Math.Max(0, Math.Min(100, progress));
        }

        private void UpdateThemeForDate()
        {
            var now = DateTime.Now;
            if (_themeMode == "NewYear" && now.Month == 1 && now.Day == 1)
            {
                _themeMode = "Auto";
                var settings = SettingsManager.Load();
                settings.ThemeMode = _themeMode;
                try { SettingsManager.Save(settings); }
                catch { }
            }

            var shouldUseNewYearTheme = _themeMode == "NewYear"
                || _themeMode == "Auto" && now.Month == 12;
            SetNewYearTheme(shouldUseNewYearTheme);
        }

        private void SetNewYearTheme(bool enabled)
        {
            _isNewYearTheme = enabled;
            NewYearPanel.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            SnowCanvas.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;

            var snowCap = DiagnosticsButton.Template.FindName("ButtonSnowCap", DiagnosticsButton) as FrameworkElement;
            if (snowCap != null) snowCap.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;

            if (enabled)
            {
                CreateSnowflakes();
                if (_snowTimer != null && IsVisible) _snowTimer.Start();
            }
            else if (_snowTimer != null)
            {
                _snowTimer.Stop();
            }
        }

        private void CreateSnowflakes()
        {
            if (_snowflakesCreated) return;

            SnowCanvas.UpdateLayout();
            var width = Math.Max(1, SnowCanvas.ActualWidth > 0 ? SnowCanvas.ActualWidth : ActualWidth);
            var height = Math.Max(1, SnowCanvas.ActualHeight > 0 ? SnowCanvas.ActualHeight : ActualHeight);

            for (var i = 0; i < 20; i++)
            {
                var size = 2 + _random.NextDouble() * 3;
                var flake = new Snowflake
                {
                    Element = new Ellipse
                    {
                        Width = size,
                        Height = size,
                        Fill = Brushes.White,
                        Opacity = 0.4 + _random.NextDouble() * 0.5
                    },
                    X = _random.NextDouble() * width,
                    Y = _random.NextDouble() * height,
                    Speed = 0.8 + _random.NextDouble() * 1.5,
                    Drift = (_random.NextDouble() - 0.5) * 0.8
                };

                _snowflakes.Add(flake);
                SnowCanvas.Children.Add(flake.Element);
                Canvas.SetLeft(flake.Element, flake.X);
                Canvas.SetTop(flake.Element, flake.Y);
            }

            _snowflakesCreated = true;
        }

        private void UpdateSnowflakes()
        {
            var width = SnowCanvas.ActualWidth;
            var height = SnowCanvas.ActualHeight;
            if (width <= 0 || height <= 0) return;

            foreach (var flake in _snowflakes)
            {
                flake.Y += flake.Speed;
                flake.X += flake.Drift;
                if (flake.Y > height)
                {
                    flake.Y = -flake.Element.Height;
                    flake.X = _random.NextDouble() * width;
                }
                if (flake.X < 0) flake.X = width;
                else if (flake.X > width) flake.X = 0;

                Canvas.SetLeft(flake.Element, flake.X);
                Canvas.SetTop(flake.Element, flake.Y);
            }
        }

        private void MainWindow_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_snowTimer == null || !_isNewYearTheme) return;

            if (IsVisible) _snowTimer.Start();
            else _snowTimer.Stop();
        }

        private void NewYearCountdown_Click(object sender, MouseButtonEventArgs e)
        {
            var wishes = new[]
            {
                "Пусть новый год принесёт радость!",
                "Желаю счастья, здоровья и удачи!",
                "Пусть сбудутся самые добрые мечты!",
                "Тепла, уюта и отличного настроения!",
                "Пусть каждый день будет чуточку лучше!",
                "Побольше радостных событий в новом году!",
                "Пусть рядом будут любимые люди!",
                "Успехов, вдохновения и чудес!"
            };

            _showingNewYearWish = true;
            NewYearCountdown.Text = "🥨 " + wishes[_random.Next(wishes.Length)] + " 🔔";
            _wishTimer.Stop();
            _wishTimer.Start();
            e.Handled = true;
        }

        private sealed class Snowflake
        {
            public Ellipse Element;
            public double X;
            public double Y;
            public double Speed;
            public double Drift;
        }

        private void MainWindow_StateChanged(object sender, EventArgs e)
        {
            if (WindowState == WindowState.Minimized && Visibility == Visibility.Visible)
            {
                _restoreAfterMinimizeTimer.Stop();
                _restoreAfterMinimizeTimer.Start();
            }
            else
            {
                _restoreAfterMinimizeTimer.Stop();
            }
        }

        // --- Логика иконки в трее ---
        private void InitializeTrayIcon()
        {
            _notifyIcon = new NotifyIcon();

            // Загружаем иконку прямо из нашего .exe файла
            try
            {
                _notifyIcon.Icon = Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
            }
            catch
            {
                _notifyIcon.Icon = Drawing.SystemIcons.Application;
            }

            _notifyIcon.Text = "DalimoDesktopInfo";
            _notifyIcon.Visible = true;

            // Создаем контекстное меню для трея (точно такое же, как у виджета)
            var contextMenu = new ContextMenuStrip();

            var refreshItem = new ToolStripMenuItem("Обновить");
            refreshItem.Click += (s, e) => UpdateData();

            var diagnosticsItem = new ToolStripMenuItem("Диагностика");
            diagnosticsItem.Click += (s, e) => Dispatcher.BeginInvoke(new Action(() => RunDiagnosticsAsync()));

            var resetItem = new ToolStripMenuItem("Восстановить положение");
            resetItem.Click += (s, e) => ResetWindowPosition();

            var settingsItem = new ToolStripMenuItem("Настройки");
            settingsItem.Click += (s, e) =>
            {
                var sw = new SettingsWindow { Owner = this };
                if (sw.ShowDialog() == true) ApplySettings();
            };

            var aboutItem = new ToolStripMenuItem("О программе");
            aboutItem.Click += (s, e) =>
            {
                ShowAboutInformation();
            };

            var exitItem = new ToolStripMenuItem("Выход");
            exitItem.Click += (s, e) =>
            {
                _notifyIcon.Visible = false;
                // Разрешаем приложению закрыться
                System.Windows.Application.Current.ShutdownMode = ShutdownMode.OnMainWindowClose;
                System.Windows.Application.Current.Shutdown();
            };

            // Собираем меню
            contextMenu.Items.Add(refreshItem);
            contextMenu.Items.Add(diagnosticsItem);
            contextMenu.Items.Add(resetItem);
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add(settingsItem);
            contextMenu.Items.Add(aboutItem);
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add(exitItem);

            _notifyIcon.ContextMenuStrip = contextMenu;

            // Двойной клик по иконке показывает/скрывает виджет
            _notifyIcon.DoubleClick += (s, e) =>
            {
                if (this.IsVisible) this.Hide();
                else this.Show();
            };
        }

        // Обработка закрытия окна
        private void MainWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // Если приложение закрывается по команде "Выход", просто скрываем иконку
            if (System.Windows.Application.Current.ShutdownMode == ShutdownMode.OnMainWindowClose)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
                return;
            }

            // В остальных случаях (например, Alt+F4) скрываем окно в трей
            e.Cancel = true;
            this.Hide();
        }

        // --- Логика отображения ---

        public void ApplySettings()
        {
            var s = SettingsManager.Load();
            _themeMode = s.ThemeMode == "Default" || s.ThemeMode == "NewYear" ? s.ThemeMode : "Auto";

            try
            {
                var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(s.BackgroundColor);
                byte alpha = (byte)(s.BackgroundOpacity * 255 / 100);
                brush.Color = Color.FromArgb(alpha, brush.Color.R, brush.Color.G, brush.Color.B);
                MainBorder.Background = brush;
            }
            catch { }

            TxtHost.FontSize = s.HostFontSize;
            if (!string.IsNullOrWhiteSpace(s.HostColor))
            {
                try { TxtHost.Foreground = (SolidColorBrush)new BrushConverter().ConvertFromString(s.HostColor); }
                catch { TxtHost.Foreground = Brushes.White; }
            }

            TxtUser.FontSize = s.UserFontSize;
            if (!string.IsNullOrWhiteSpace(s.UserColor))
            {
                try { TxtUser.Foreground = (SolidColorBrush)new BrushConverter().ConvertFromString(s.UserColor); }
                catch { TxtUser.Foreground = Brushes.Yellow; }
            }

            TxtUptime.FontSize = s.UptimeFontSize;
            if (!string.IsNullOrWhiteSpace(s.UptimeColor))
            {
                try { TxtUptime.Foreground = (SolidColorBrush)new BrushConverter().ConvertFromString(s.UptimeColor); }
                catch { TxtUptime.Foreground = Brushes.Cyan; }
            }

            UpdateNewYearCountdown();
            UpdateYearProgress();
            UpdateThemeForDate();
            UpdateData();
        }

        private void ResetWindowPosition()
        {
            this.Left = SystemParameters.WorkArea.Width - this.ActualWidth - 10;
            this.Top = 10;
        }

        // --- Обработчики меню виджета ---
        private void MenuRefresh_Click(object sender, RoutedEventArgs e) => UpdateData();
        private async void MenuDiagnostics_Click(object sender, RoutedEventArgs e) => await RunDiagnosticsAsync();
        private void MenuResetPosition_Click(object sender, RoutedEventArgs e) => ResetWindowPosition();

        private void MenuSettings_Click(object sender, RoutedEventArgs e)
        {
            var sw = new SettingsWindow { Owner = this };
            if (sw.ShowDialog() == true) ApplySettings();
        }

        private void MenuAbout_Click(object sender, RoutedEventArgs e)
        {
            ShowAboutInformation();
        }

        private void ShowAboutInformation()
        {
            var aboutWindow = new Window
            {
                Title = "О программе",
                Width = 420,
                Height = 240,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this
            };

            var layout = new System.Windows.Controls.Grid { Margin = new Thickness(20) };
            layout.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });
            layout.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = GridLength.Auto });

            var logo = new System.Windows.Controls.Image
            {
                Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/madlab_logo%20128x128.png", UriKind.Absolute)),
                Width = 128,
                Height = 128,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 18, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            System.Windows.Controls.Grid.SetRowSpan(logo, 2);

            var information = new System.Windows.Controls.TextBlock
            {
                Text = AboutInformation,
                FontSize = 14,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            System.Windows.Controls.Grid.SetColumn(information, 1);

            var closeButton = new System.Windows.Controls.Button
            {
                Content = "Закрыть",
                Width = 90,
                IsCancel = true,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 0),
                Padding = new Thickness(8, 4, 8, 4)
            };
            System.Windows.Controls.Grid.SetColumn(closeButton, 1);
            System.Windows.Controls.Grid.SetRow(closeButton, 1);

            layout.Children.Add(logo);
            layout.Children.Add(information);
            layout.Children.Add(closeButton);
            aboutWindow.Content = layout;
            aboutWindow.ShowDialog();
        }

        private void MenuExit_Click(object sender, RoutedEventArgs e)
        {
            _notifyIcon.Visible = false;
            System.Windows.Application.Current.ShutdownMode = ShutdownMode.OnMainWindowClose;
            System.Windows.Application.Current.Shutdown();
        }

        private void DragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) this.DragMove();
        }

        private void CopyText_Click(object sender, MouseButtonEventArgs e)
        {
            var border = sender as System.Windows.Controls.Border;
            var text = (border?.Child as System.Windows.Controls.TextBlock ?? sender as System.Windows.Controls.TextBlock)?.Text;
            if (!string.IsNullOrWhiteSpace(text)) CopyToClipboard(text, "Скопировано");
            e.Handled = true;
        }

        private void ClickableText_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            AnimateClickableText(sender as System.Windows.Controls.Border, true);
        }

        private void ClickableText_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            AnimateClickableText(sender as System.Windows.Controls.Border, false);
        }

        private static void AnimateClickableText(System.Windows.Controls.Border border, bool isHovered)
        {
            if (border == null) return;

            var brush = border.Background as SolidColorBrush;
            if (brush == null || brush.IsFrozen)
            {
                brush = new SolidColorBrush(Color.FromArgb(0, 255, 255, 255));
                border.Background = brush;
            }

            brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation
            {
                To = isHovered ? Color.FromArgb(65, 255, 255, 255) : Color.FromArgb(0, 255, 255, 255),
                Duration = TimeSpan.FromMilliseconds(180)
            });

            var scale = border.RenderTransform as ScaleTransform;
            if (scale != null)
            {
                if (scale.IsFrozen)
                {
                    scale = scale.CloneCurrentValue();
                    border.RenderTransform = scale;
                }

                scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation
                {
                    To = isHovered ? 1.04 : 1.0,
                    Duration = TimeSpan.FromMilliseconds(140)
                });
            }
        }

        private void Status_Click(object sender, MouseButtonEventArgs e)
        {
            ShowDiagnosticResults();
            e.Handled = true;
        }

        private void CopyToClipboard(string text, string notification)
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
                ShowToast(notification);
            }
            catch
            {
                ShowToast("Не удалось скопировать");
            }
        }

        private void ShowToast(string message)
        {
            ToastText.Text = message;
            ToastPanel.Visibility = Visibility.Visible;
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        private void ShowDiagnosticResults()
        {
            var resultWindow = new Window
            {
                Title = "Результаты диагностики",
                Width = 480,
                Height = 320,
                MinWidth = 380,
                MinHeight = 240,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.CanResize
            };

            var layout = new System.Windows.Controls.DockPanel { Margin = new Thickness(10) };
            var buttons = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0)
            };
            System.Windows.Controls.DockPanel.SetDock(buttons, System.Windows.Controls.Dock.Bottom);

            var copyButton = new System.Windows.Controls.Button { Content = "Скопировать", Width = 110, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(6, 3, 6, 3) };
            copyButton.Click += (s, e) => CopyToClipboard(_diagnosticResults, "Готово");
            var closeButton = new System.Windows.Controls.Button { Content = "Закрыть", Width = 80, Padding = new Thickness(6, 3, 6, 3) };
            closeButton.Click += (s, e) => resultWindow.Close();
            buttons.Children.Add(copyButton);
            buttons.Children.Add(closeButton);

            var resultText = new System.Windows.Controls.TextBox
            {
                Text = _diagnosticResults,
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
                FontFamily = new FontFamily("Consolas")
            };
            layout.Children.Add(buttons);
            layout.Children.Add(resultText);
            resultWindow.Content = layout;
            resultWindow.ShowDialog();
        }

        private async void Diagnostics_Click(object sender, RoutedEventArgs e)
        {
            await RunDiagnosticsAsync();
        }

        private async Task RunDiagnosticsAsync()
        {
            if (_diagnosticsRunning) return;

            _diagnosticsRunning = true;
            DiagnosticsButton.IsEnabled = false;
            DiagnosticsButton.Content = "Проверка...";
            StatusIndicator.Fill = Brushes.Gray;

            try
            {
                var report = await Task.Run(() => RunDiagnostics(GetDefaultGatewayAddress()));
                _diagnosticResults = report.Item1;
                StatusIndicator.Fill = report.Item2 ? Brushes.LimeGreen : Brushes.Red;
                CopyToClipboard(_diagnosticResults, "Готово");
            }
            catch (Exception ex)
            {
                _diagnosticResults = "Не удалось выполнить диагностику: " + ex.Message;
                StatusIndicator.Fill = Brushes.Red;
                CopyToClipboard(_diagnosticResults, "Готово");
            }
            finally
            {
                DiagnosticsButton.Content = "Диагностика";
                DiagnosticsButton.IsEnabled = true;
                _diagnosticsRunning = false;
            }
        }

        private static string GetDefaultGatewayAddress()
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up ||
                    adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    adapter.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                try
                {
                    var gateway = adapter.GetIPProperties().GatewayAddresses
                        .Select(item => item.Address)
                        .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.Any.Equals(address));

                    if (gateway != null) return gateway.ToString();
                }
                catch (NetworkInformationException)
                {
                }
            }

            return null;
        }

        private Tuple<string, bool> RunDiagnostics(string gateway)
        {
            var output = new StringBuilder();
            bool allPassed = true;

            output.AppendLine("Результаты сетевой диагностики");
            output.AppendLine("Время: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            output.AppendLine();

            CheckPing(output, "77.88.8.8", "77.88.8.8", ref allPassed);
            CheckPing(output, "10.0.150.8", "10.0.150.8", ref allPassed);
            CheckPing(output, "192.168.120.8", "192.168.120.8", ref allPassed);

            if (string.IsNullOrWhiteSpace(gateway) || !IPAddress.TryParse(gateway.Trim(), out _))
            {
                output.AppendLine("Шлюз: ОШИБКА — IPv4-шлюз не найден в конфигурации сети Windows");
                allPassed = false;
            }
            else
            {
                CheckPing(output, "Шлюз (" + gateway.Trim() + ")", gateway.Trim(), ref allPassed);
            }

            try
            {
                var addresses = Dns.GetHostAddresses("dalimo.ru");
                if (addresses.Length == 0)
                {
                    output.AppendLine("DNS dalimo.ru: ОШИБКА — адреса не найдены");
                    allPassed = false;
                }
                else
                {
                    output.AppendLine("DNS dalimo.ru: УСПЕШНО — " + string.Join(", ", addresses.Select(address => address.ToString())));
                }
            }
            catch (Exception ex)
            {
                output.AppendLine("DNS dalimo.ru: ОШИБКА — " + ex.Message);
                allPassed = false;
            }

            return Tuple.Create(output.ToString().TrimEnd(), allPassed);
        }

        private static void CheckPing(StringBuilder output, string label, string address, ref bool allPassed)
        {
            try
            {
                using (var ping = new Ping())
                {
                    var reply = ping.Send(address, 1500);
                    if (reply.Status == IPStatus.Success)
                    {
                        output.AppendLine(label + ": УСПЕШНО — ответ от " + reply.Address + ", время " + reply.RoundtripTime + " мс");
                    }
                    else
                    {
                        output.AppendLine(label + ": ОШИБКА — " + reply.Status);
                        allPassed = false;
                    }
                }
            }
            catch (Exception ex)
            {
                output.AppendLine(label + ": ОШИБКА — " + ex.Message);
                allPassed = false;
            }
        }

        private void UpdateData()
        {
            TxtHost.Text = Environment.MachineName;
            TxtUser.Text = Environment.UserName;

            TimeSpan uptime = DateTime.Now - _bootTime;
            TxtUptime.Text = $"Uptime: {uptime.Days}d {uptime.Hours}h {uptime.Minutes}m";

            var s = SettingsManager.Load();
            var adapters = new List<NetworkInfo>();

            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                string mac = ni.GetPhysicalAddress().ToString();
                if (string.IsNullOrEmpty(mac)) continue;
                mac = string.Join(":", Enumerable.Range(0, mac.Length / 2).Select(i => mac.Substring(i * 2, 2)));

                string ip = "";
                foreach (var addr in ni.GetIPProperties().UnicastAddresses)
                {
                    if (addr.Address.AddressFamily == AddressFamily.InterNetwork) { ip = addr.Address.ToString(); break; }
                }

                if (string.IsNullOrEmpty(ip) || ip == "0.0.0.0") continue;

                Brush safeNameColor = Brushes.LightGreen;
                Brush safeMacColor = Brushes.LightGray;
                Brush safeIpColor = Brushes.Cyan;

                if (!string.IsNullOrWhiteSpace(s.NameColor))
                    try { safeNameColor = (SolidColorBrush)new BrushConverter().ConvertFromString(s.NameColor); } catch { }

                if (!string.IsNullOrWhiteSpace(s.MacColor))
                    try { safeMacColor = (SolidColorBrush)new BrushConverter().ConvertFromString(s.MacColor); } catch { }

                if (!string.IsNullOrWhiteSpace(s.IpColor))
                    try { safeIpColor = (SolidColorBrush)new BrushConverter().ConvertFromString(s.IpColor); } catch { }

                adapters.Add(new NetworkInfo
                {
                    Name = ni.Name,
                    Mac = mac,
                    Ip = ip,
                    NameSize = s.NameFontSize,
                    NameColor = safeNameColor,
                    MacSize = s.MacFontSize,
                    MacColor = safeMacColor,
                    IpSize = s.IpFontSize,
                    IpColor = safeIpColor
                });
            }
            NetworkList.ItemsSource = adapters;
        }
    }

    public class NetworkInfo
    {
        public string Name { get; set; } = string.Empty;
        public string Mac { get; set; } = string.Empty;
        public string Ip { get; set; } = string.Empty;
        public double NameSize { get; set; }
        public Brush NameColor { get; set; }
        public double MacSize { get; set; }
        public Brush MacColor { get; set; }
        public double IpSize { get; set; }
        public Brush IpColor { get; set; }
    }
}