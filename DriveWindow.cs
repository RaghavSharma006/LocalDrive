using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using Button = System.Windows.Controls.Button;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;
using FontFamily = System.Windows.Media.FontFamily;
using SystemColors = System.Windows.SystemColors;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace LocalDrive;

internal sealed class DriveWindow : Window
{
    private readonly ComboBox letters = new() { Width = 100, Margin = new Thickness(0, 0, 16, 0) };
    private readonly TextBlock status = new() { Text = "Sign in to connect your entire TeraBox account.", TextWrapping = TextWrapping.Wrap };
    private readonly Button login = new() { Content = "Sign in to TeraBox", Width = 150 };
    private readonly Button mount = new() { Content = "Connect drive", Width = 125 };
    private readonly System.Windows.Controls.CheckBox steamAccess = new() { Content = "Experimental Steam service access (current user and SYSTEM)", Margin = new Thickness(0, 4, 0, 8), IsChecked = true };
    private readonly Button unmount = new() { Content = "Disconnect", Width = 110, IsEnabled = false };
    private readonly Button exitApp = new() { Content = "Exit & disconnect", Padding = new Thickness(10, 7, 10, 7) };
    private readonly Button forceStop = new() { Content = "Force stop (keep cache)", Padding = new Thickness(10, 7, 10, 7), IsEnabled = false };
    private readonly Button removeApp = new() { Content = "Remove LocalDrive…", Padding = new Thickness(10, 7, 10, 7) };
    private bool forcedStop;
    private readonly Button syncNow = new() { Content = "Sync now", Padding = new Thickness(10, 7, 10, 7), IsEnabled = false };
    private readonly Button testAllocation = new() { Content = "Test game file access", Padding = new Thickness(10, 7, 10, 7), IsEnabled = false };
    private readonly Button open = new() { Content = "Open drive", Width = 110, IsEnabled = false };
    private readonly Button chooseCache = new() { Content = "Choose cache folder…", Padding = new Thickness(8) };
    private readonly TextBox cacheSize = new() { Width = 58, Text = CacheSettings.LoadSizeGb().ToString(), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Button saveCacheSize = new() { Content = "Save size", Padding = new Thickness(8) };
    private readonly Button openCache = new() { Content = "Open cache", Padding = new Thickness(8) };
    private readonly Button themeToggle = new() { Content = "Dark mode", Width = 100, Padding = new Thickness(8) };
    private readonly TextBlock cacheLocation = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock transfers = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly System.Windows.Threading.DispatcherTimer transferTimer = new() { Interval = TimeSpan.FromSeconds(60) };
    private bool checkingTransfers;
    private string? statusBeforeTray;
    private Process? process;
    private HttpClient? rc;
    private string? drive;
    private bool busy, closing;
    private bool darkTheme;
    private readonly bool previewMode;
    private Brush? currentSecondaryBrush;
    private readonly object engineOutputLock = new();
    private readonly Queue<string> engineStderr = new();
    private readonly System.Windows.Forms.NotifyIcon trayIcon = new() { Text = "LocalDrive", Icon = System.Drawing.SystemIcons.Application };
    private readonly TeraBoxSessionStore store = new(Path.Combine(Program.Home, "terabox.session.dpapi"));
    private readonly string mountConfigPath = Path.Combine(Program.Home, "rclone-mount.conf");

    public DriveWindow(bool connectOnStart = false, bool previewMode = false)
    {
        this.previewMode = previewMode;
        Title = "LocalDrive"; Width = 900; Height = 700; MinWidth = 760; MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.FromRgb(246, 248, 251));
        FontFamily = new FontFamily("Segoe UI"); FontSize = 14;
        var panel = new StackPanel { Margin = new Thickness(30), Orientation = System.Windows.Controls.Orientation.Vertical };
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        var heading = new Grid { Margin = new Thickness(0, 0, 0, 26) };
        heading.ColumnDefinitions.Add(new ColumnDefinition());
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var identity = new StackPanel();
        identity.Children.Add(new TextBlock { Text = "LocalDrive", FontSize = 30, FontWeight = FontWeights.SemiBold });
        identity.Children.Add(new TextBlock { Text = "Your TeraBox files, available as a Windows drive.", Margin = new Thickness(0, 4, 0, 0), Foreground = Brushes.SlateGray });
        heading.Children.Add(identity);
        Grid.SetColumn(themeToggle, 1); themeToggle.VerticalAlignment = VerticalAlignment.Top; heading.Children.Add(themeToggle);
        panel.Children.Add(heading);

        var driveCard = new StackPanel { Margin = new Thickness(20) };
        driveCard.Children.Add(new TextBlock { Text = "Cloud drive", FontSize = 19, FontWeight = FontWeights.SemiBold });
        driveCard.Children.Add(new TextBlock { Text = "Connect your account, then use it in File Explorer like any other drive.", Margin = new Thickness(0, 5, 0, 18), Foreground = Brushes.SlateGray, TextWrapping = TextWrapping.Wrap });
        var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        letters.Margin = new Thickness(0, 0, 10, 8); letters.Height = 38;
        actions.Children.Add(letters);
        foreach (var b in new[] { login, mount, unmount, open }) { b.Margin = new Thickness(0, 0, 8, 8); b.Padding = new Thickness(12, 8, 12, 8); b.MinHeight = 38; actions.Children.Add(b); }
        driveCard.Children.Add(actions);
        driveCard.Children.Add(steamAccess);
        var testRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 8) };
        testRow.Children.Add(testAllocation);
        driveCard.Children.Add(testRow);
        driveCard.Children.Add(new TextBlock { Text = "Steam service access is enabled by default. To switch to normal access, disconnect first, uncheck this option, then reconnect. Steam installation is not yet verified.", TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Brushes.SlateGray });
        status.Margin = new Thickness(0, 8, 0, 0); status.MinHeight = 24;
        driveCard.Children.Add(new Border { Padding = new Thickness(12, 10, 12, 10), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 6, 0, 0), Child = status });
        panel.Children.Add(Card(driveCard));

        var cacheCard = new StackPanel { Margin = new Thickness(20) };
        cacheCard.Children.Add(new TextBlock { Text = "Local cache", FontSize = 19, FontWeight = FontWeights.SemiBold });
        cacheCard.Children.Add(new TextBlock { Text = "Files are fetched when opened. Changes are staged here, then uploaded to TeraBox after an app closes the file.", Margin = new Thickness(0, 5, 0, 16), Foreground = Brushes.SlateGray, TextWrapping = TextWrapping.Wrap });
        var cacheRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10), LastChildFill = true };
        DockPanel.SetDock(chooseCache, Dock.Right); chooseCache.Padding = new Thickness(10, 7, 10, 7); cacheRow.Children.Add(chooseCache);
        cacheLocation.Margin = new Thickness(0, 0, 12, 0); cacheLocation.ToolTip = CacheSettings.Load(); cacheLocation.Text = "Folder: " + CacheSettings.Load();
        cacheRow.Children.Add(cacheLocation); cacheCard.Children.Add(cacheRow);
        var budgetRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        budgetRow.Children.Add(new TextBlock { Text = "Cleanup target", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        cacheSize.Height = 34; cacheSize.Padding = new Thickness(6); cacheSize.Margin = new Thickness(0, 0, 8, 0);
        budgetRow.Children.Add(cacheSize);
        budgetRow.Children.Add(new TextBlock { Text = "GB", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
        foreach (var b in new[] { saveCacheSize, openCache }) { b.Padding = new Thickness(10, 7, 10, 7); b.Margin = new Thickness(0, 0, 8, 0); budgetRow.Children.Add(b); }
        budgetRow.Children.Add(syncNow);
        cacheCard.Children.Add(budgetRow);
        cacheCard.Children.Add(new TextBlock { Text = "Steam mode waits 10 minutes after each closed file before uploading, to reduce staging and rename races. After Steam finishes and all game files are closed, use Sync now to release queued uploads. Keep the cache until sync completes.", Margin = new Thickness(0, 8, 0, 0), FontSize = 12, Foreground = Brushes.SlateGray, TextWrapping = TextWrapping.Wrap });
        transfers.Margin = new Thickness(0, 12, 0, 0); cacheCard.Children.Add(transfers);
        cacheCard.Children.Add(new TextBlock { Text = "The cleanup target is a limit for cached data, not reserved disk space. Active files and pending uploads can temporarily exceed it. Changes apply after reconnecting.", FontSize = 12, Foreground = Brushes.SlateGray, Margin = new Thickness(0, 14, 0, 0), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(Card(cacheCard));

        var manage = new StackPanel { Margin = new Thickness(20) };
        manage.Children.Add(new TextBlock { Text = "Stop or remove LocalDrive", FontSize = 19, FontWeight = FontWeights.SemiBold });
        manage.Children.Add(new TextBlock { Text = "Exit safely disconnects the drive. Force stop is for a stuck mount and keeps cached files. Remove uninstalls this app without deleting TeraBox cloud files.", Margin = new Thickness(0, 6, 0, 14), TextWrapping = TextWrapping.Wrap, Foreground = Brushes.SlateGray });
        var manageActions = new WrapPanel();
        foreach (var b in new[] { exitApp, forceStop, removeApp }) { b.Margin = new Thickness(0, 0, 8, 8); manageActions.Children.Add(b); }
        manage.Children.Add(manageActions);
        panel.Children.Add(Card(manage));

        panel.Children.Add(new TextBlock { Text = "LocalDrive runs in the notification area when this window is closed. Use Exit from its tray menu to safely finish uploads and disconnect.", Foreground = Brushes.SlateGray, FontSize = 12, Margin = new Thickness(2, 16, 2, 0), TextWrapping = TextWrapping.Wrap });
        RefreshLetters();
        login.Click += async (_, _) => await SignInAsync();
        mount.Click += async (_, _) => await ConnectAsync();
        unmount.Click += async (_, _) => await DisconnectAsync();
        testAllocation.Click += async (_, _) => await TestAllocationAsync();
        syncNow.Click += async (_, _) => await SyncNowAsync();
        exitApp.Click += async (_, _) => await ExitFromTrayAsync();
        forceStop.Click += async (_, _) => await ForceStopAsync();
        removeApp.Click += async (_, _) => await RemoveAsync();
        chooseCache.Click += (_, _) => ChooseCacheFolder();
        saveCacheSize.Click += (_, _) => SaveCacheBudget();
        openCache.Click += (_, _) => OpenCacheFolder();
        themeToggle.Click += (_, _) => ToggleTheme();
        open.Click += (_, _) => { if (drive != null) Process.Start(new ProcessStartInfo("explorer.exe", drive + "\\") { UseShellExecute = true }); };
        Closing += OnClosing;
        SourceInitialized += (_, _) =>
        {
            HwndSource? source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            source?.AddHook((IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                if (message != Program.RestoreWindowMessage) return IntPtr.Zero;
                Dispatcher.BeginInvoke(RestoreFromTray);
                handled = true;
                return IntPtr.Zero;
            });
        };
        transferTimer.Tick += async (_, _) => await UpdateTransfersAsync();
        ConfigureTray();
        darkTheme = CacheSettings.LoadDarkTheme(); ApplyTheme();
        // The first theme pass happens before WPF has built the visual tree. Run
        // it again once controls exist so dark mode reaches cards and child text.
        Loaded += (_, _) => ApplyTheme();
        bool savedLogin = !previewMode && store.Load() != null;
        if (previewMode)
        {
            login.IsEnabled = false;
            mount.IsEnabled = false;
            steamAccess.IsEnabled = false;
            forceStop.IsEnabled = false;
            removeApp.IsEnabled = false;
            status.Text = "UI preview — drive connection is disabled.";
        }
        else
        {
            if (connectOnStart || savedLogin) Loaded += async (_, _) => await ConnectAsync();
            if (savedLogin) status.Text = "Saved TeraBox login found. Connecting automatically…";
        }
    }

    private static Border Card(UIElement content) => new()
    {
        Background = Brushes.White,
        BorderBrush = new SolidColorBrush(Color.FromRgb(226, 231, 238)),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(14),
        Margin = new Thickness(0, 0, 0, 16),
        Child = content
    };

    private void RefreshLetters()
    {
        letters.Items.Clear();
        var used = DriveInfo.GetDrives().Select(d => d.Name[0]).ToHashSet();
        foreach (char c in Enumerable.Range('D', 23).Select(i => (char)i).Where(c => !used.Contains(c))) letters.Items.Add(c + ":");
        letters.SelectedItem = letters.Items.Contains("T:") ? "T:" : letters.Items.Cast<string>().FirstOrDefault();
    }

    private void ChooseCacheFolder()
    {
        var current = CacheSettings.Load();
        string initial = Directory.Exists(current) ? current : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dialog = new OpenFolderDialog { Title = "Choose where LocalDrive stores cached TeraBox data", InitialDirectory = initial };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            string folder = Path.GetFullPath(dialog.FolderName);
            if (DriveInfo.GetDrives().Any(d => string.Equals(d.RootDirectory.FullName, Path.GetPathRoot(folder), StringComparison.OrdinalIgnoreCase)) == false && !Directory.Exists(folder))
                throw new IOException("That drive is not available.");
            CacheSettings.SaveDirectory(folder);
            cacheLocation.Text = "Cache: " + folder;
            cacheLocation.ToolTip = folder;
            status.Text = process == null
                ? "Cache folder saved. It will be used the next time you connect."
                : "Cache folder saved for the next connection. This drive keeps using its current cache until you disconnect and reconnect.";
        }
        catch (Exception e) { status.Text = "Could not save that cache folder (" + e.GetType().Name + "). Choose an available folder."; }
    }

    private void SaveCacheBudget()
    {
        if (!int.TryParse(cacheSize.Text, out int size) || size is < 1 or > 4096)
        { status.Text = "Enter a cache size from 1 to 4096 GB."; return; }
        try
        {
            CacheSettings.SaveSizeGb(size);
            status.Text = process == null
                ? $"Cache target set to {size} GB for the next connection."
                : $"Cache target set to {size} GB for the next connection. Current mount keeps its existing limit.";
        }
        catch (Exception e) { status.Text = "Could not save the cache size (" + e.GetType().Name + ")."; }
    }

    private void OpenCacheFolder()
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", CacheSettings.Load()) { UseShellExecute = true }); }
        catch (Exception e) { status.Text = "Could not open cache folder (" + e.GetType().Name + ")."; }
    }

    private void ConfigureTray()
    {
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Open LocalDrive", null, (_, _) => RestoreFromTray());
        menu.Items.Add("Connect drive", null, async (_, _) => { if (process == null) await ConnectAsync(); else RestoreFromTray(); });
        menu.Items.Add("Disconnect drive", null, async (_, _) => { RestoreFromTray(); if (process != null) await DisconnectAsync(); });
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("Exit LocalDrive", null, async (_, _) => await ExitFromTrayAsync());
        menu.Items.Add("Force stop (keep cache)", null, async (_, _) => { RestoreFromTray(); await ForceStopAsync(); });
        menu.Items.Add("Remove LocalDrive…", null, async (_, _) => { RestoreFromTray(); await RemoveAsync(); });
        trayIcon.ContextMenuStrip = menu;
        trayIcon.MouseDoubleClick += (_, _) => RestoreFromTray();
        trayIcon.Visible = true;
    }

    private void RestoreFromTray()
    {
        Show(); ShowInTaskbar = true; WindowState = WindowState.Normal; Activate();
        if (!string.IsNullOrEmpty(statusBeforeTray)) status.Text = statusBeforeTray;
        statusBeforeTray = null;
        if (process != null && !process.HasExited && rc != null)
        {
            transferTimer.Start();
            _ = UpdateTransfersAsync();
        }
    }

    private async Task ExitFromTrayAsync()
    {
        if (busy) return;
        State(true);
        try
        {
            await CleanupAsync();
            CloseForExit();
        }
        catch (Exception e)
        {
            status.Text = "Exit is waiting for uploads or open files (" + e.GetType().Name + "). Close game files, use Sync now and retry after uploads finish.";
            RestoreFromTray(); State(false);
        }
    }

    private void CloseForExit()
    {
        closing = true;
        transferTimer.Stop();
        trayIcon.Visible = false;
        trayIcon.Dispose();
        Close();
    }

    private async Task ForceStopAsync()
    {
        if (previewMode || busy || process == null) return;
        if (System.Windows.MessageBox.Show(this,
            "Close Steam and all files on the mounted drive first. Force stop may interrupt uploads or lose unsaved changes. Local cache and sign-in will be kept. Stop the LocalDrive engine now?",
            "Force stop LocalDrive", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        State(true);
        forcedStop = true;
        try
        {
            var active = process;
            if (active != null && !active.HasExited)
            {
                active.Kill(entireProcessTree: true);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                await active.WaitForExitAsync(timeout.Token);
            }
            await CleanupAsync();
            RefreshLetters();
            status.Text = "Engine stopped. Cache retained; reconnect later to recover pending changes before deleting local data.";
        }
        catch (Exception e) { status.Text = "Force stop failed (" + e.GetType().Name + "). Keep the cache and retry."; }
        finally { State(false); }
    }

    private async Task RemoveAsync()
    {
        if (previewMode || busy) return;
        string installRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "LocalDrive");
        string script = Path.Combine(installRoot, "Uninstall-LocalDrive.ps1");
        if (!string.Equals(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), installRoot, StringComparison.OrdinalIgnoreCase) || !File.Exists(script))
        {
            status.Text = "This is not the installed copy of LocalDrive. Exit this build and uninstall the installed copy from Windows Settings.";
            return;
        }
        if (System.Windows.MessageBox.Show(this,
            "Close Steam and all files on this drive. LocalDrive will disconnect safely and uninstall itself. TeraBox cloud files are not deleted.",
            "Remove LocalDrive", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        State(true);
        string? temporaryScript = null;
        try
        {
            await CleanupAsync();
            bool deleteData = !forcedStop && System.Windows.MessageBox.Show(this,
                "Also remove local sign-in, settings and the default cache? Only choose Yes if all changes have uploaded. A custom cache outside LocalDrive's data folder is retained.",
                "Remove local data too?", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
            temporaryScript = Path.Combine(Path.GetTempPath(), "LocalDrive-uninstall-" + Guid.NewGuid().ToString("N") + ".ps1");
            File.Copy(script, temporaryScript);
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetTempPath()
            };
            foreach (var argument in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", temporaryScript,
                "-WaitForProcessId", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), "-TemporaryCopy" })
                info.ArgumentList.Add(argument);
            if (deleteData) info.ArgumentList.Add("-RemoveLocalData");
            using var helper = Process.Start(info) ?? throw new IOException("Could not start uninstaller");
            temporaryScript = null;
            CloseForExit();
        }
        catch (Exception e)
        {
            if (temporaryScript != null) { try { File.Delete(temporaryScript); } catch { } }
            status.Text = "Removal could not start (" + e.GetType().Name + "). Close open files and finish uploads. If stuck, force stop to retain the cache, then retry Remove.";
            State(false);
        }
    }

    private void ToggleTheme()
    {
        darkTheme = !darkTheme;
        CacheSettings.SaveTheme(darkTheme);
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        Brush background = BrushFrom(darkTheme ? 0x121418 : 0xF6F8FB);
        Brush card = BrushFrom(darkTheme ? 0x1F2229 : 0xFFFFFF);
        Brush foreground = BrushFrom(darkTheme ? 0xEEF0F4 : 0x1C222C);
        Brush secondary = BrushFrom(darkTheme ? 0xAAB3C2 : 0x64748B);
        Brush border = BrushFrom(darkTheme ? 0x3B414D : 0xE2E7EE);
        Brush buttonBackground = BrushFrom(darkTheme ? 0x30343E : 0xEEF2F7);
        Brush hover = BrushFrom(darkTheme ? 0x3B4351 : 0xE0E8F3);
        Brush pressed = BrushFrom(darkTheme ? 0x48566B : 0xD2DCE9);
        Brush disabledBackground = BrushFrom(darkTheme ? 0x282B31 : 0xEEF0F3);
        Brush disabledForeground = BrushFrom(darkTheme ? 0x858B95 : 0x838C99);
        Background = background;
        foreach (var element in Descendants(this))
        {
            if (element is Border panel) { panel.Background = card; panel.BorderBrush = border; }
            if (element is TextBlock text)
                text.Foreground = Equals(text.Foreground, Brushes.SlateGray) || Equals(text.Foreground, currentSecondaryBrush) ? secondary : foreground;
            if (element is Button button)
            {
                button.Background = buttonBackground; button.Foreground = foreground; button.BorderBrush = border;
                button.Resources[SystemColors.HighlightBrushKey] = hover;
                button.Resources[SystemColors.HighlightTextBrushKey] = foreground;
                button.Resources[SystemColors.ControlBrushKey] = buttonBackground;
                button.Resources[SystemColors.ControlTextBrushKey] = foreground;
                button.Resources[SystemColors.GrayTextBrushKey] = disabledForeground;
                button.Resources[SystemColors.ControlDarkBrushKey] = pressed;
            }
            if (element is ComboBox combo)
            {
                combo.Background = buttonBackground; combo.Foreground = foreground; combo.BorderBrush = border;
                combo.Resources[SystemColors.HighlightBrushKey] = hover;
                combo.Resources[SystemColors.HighlightTextBrushKey] = foreground;
                combo.Resources[SystemColors.WindowBrushKey] = card;
                combo.Resources[SystemColors.WindowTextBrushKey] = foreground;
                combo.Resources[SystemColors.ControlBrushKey] = buttonBackground;
                combo.Resources[SystemColors.ControlTextBrushKey] = foreground;
            }
            if (element is TextBox box)
            {
                box.Background = buttonBackground; box.Foreground = foreground; box.CaretBrush = foreground;
                box.BorderBrush = border;
                box.Resources[SystemColors.HighlightBrushKey] = hover;
                box.Resources[SystemColors.HighlightTextBrushKey] = foreground;
                box.Resources[SystemColors.GrayTextBrushKey] = disabledForeground;
            }
        }
        currentSecondaryBrush = secondary;
        themeToggle.Content = darkTheme ? "Light mode" : "Dark mode";
    }

    private static SolidColorBrush BrushFrom(int rgb) => new(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private void State(bool operation)
    {
        busy = operation; syncNow.IsEnabled = !previewMode && !busy && drive != null && process != null; testAllocation.IsEnabled = !previewMode && !busy && drive != null && process != null; exitApp.IsEnabled = !busy; removeApp.IsEnabled = !previewMode && !busy; forceStop.IsEnabled = !previewMode && !busy && process != null; steamAccess.IsEnabled = !previewMode && !busy && process == null; login.IsEnabled = !previewMode && !busy && process == null; mount.IsEnabled = !previewMode && !busy && process == null;
        chooseCache.IsEnabled = !busy;
        saveCacheSize.IsEnabled = !busy;
        letters.IsEnabled = !busy && process == null; unmount.IsEnabled = !busy && process != null; open.IsEnabled = !busy && process != null;
    }

    private async Task SignInAsync()
    {
        State(true);
        TeraBoxSession? signedInSession = null;
        try
        {
            var window = new TeraBoxSignInWindow { Owner = this };
            TeraBoxSession? session = window.ShowDialog() == true ? window.Session : null;
            if (session != null)
            {
                store.Save(session);
                signedInSession = session;
                status.Text = "Signed in. Connecting to TeraBox…";
            }
        }
        catch (Exception e) { status.Text = "Sign-in could not finish (" + e.GetType().Name + "). Retry Sign in to TeraBox."; }
        finally { State(false); }
        if (signedInSession != null) await ConnectAsync(signedInSession);
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); int port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop(); return port;
    }

    private async Task ConnectAsync(TeraBoxSession? capturedSession = null)
    {
        if (busy || process != null || previewMode) return;
        using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent())
        {
            if (new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
            {
                ConnectionDiagnostics.Record("connection-failed", "elevated-session", "checking-windows-session");
                status.Text = "LocalDrive is running as administrator. Exit from the tray, then open LocalDrive normally from the Start menu. Elevated mounts may be invisible in File Explorer.";
                return;
            }
        }
        State(true);
        string step = "checking-local-engine";
        int? mountExitCode = null;
        string? mountFailureCategory = null;
        try
        {
            string rclone = Path.Combine(Program.Engine, "tools", "rclone", "rclone.exe");
            if (!File.Exists(rclone)) throw new FileNotFoundException("Bundled TeraBox engine missing");
            if (letters.SelectedItem is not string selected) { status.Text = "No free drive letter is available."; return; }
            var session = capturedSession ?? store.Load();
            if (session == null) { status.Text = "Sign in to TeraBox first. The app will check the account and connect automatically after sign-in."; return; }
            if (DriveInfo.GetDrives().Any(d => d.Name.StartsWith(selected, StringComparison.OrdinalIgnoreCase))) { RefreshLetters(); status.Text = "That drive letter is now in use. Choose another."; return; }
            ConnectionDiagnostics.Record("terabox-session-loaded");
            status.Text = "TeraBox sign-in captured. Preparing your drive…";

            step = "preparing-local-cache";
            status.Text = "Checking your selected cache folder…";
            string cacheDirectory = CacheSettings.ValidateAndPrepare(CacheSettings.Load(), selected[0] + ":");
            int rcPort = FreePort();
            string rcPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            TeraBoxSessionStore.WriteRcloneConfig(session, mountConfigPath);
            rc = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{rcPort}/"), Timeout = TimeSpan.FromSeconds(5) };
            rc.DefaultRequestHeaders.Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("localdrive:" + rcPassword)));
            var info = new ProcessStartInfo(rclone) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            info.ArgumentList.Add("mount"); info.ArgumentList.Add("localdrive:"); info.ArgumentList.Add(selected);
            int cacheSizeGb = CacheSettings.LoadSizeGb();
            foreach (string arg in MountConfiguration.CommonArguments(cacheDirectory, cacheSizeGb, steamAccess.IsChecked == true)) info.ArgumentList.Add(arg);
            foreach (string arg in new[] { "--stats", "0", "--vfs-cache-max-age", "24h", "--buffer-size", "0", "--volname", "TeraBox · LocalDrive", "--rc", "--rc-addr", $"127.0.0.1:{rcPort}", "--config", mountConfigPath }) info.ArgumentList.Add(arg);
            if (FuseTraceDiagnostics.Enabled)
            {
                info.ArgumentList.Add("-vv");
                info.ArgumentList.Add("--debug-fuse");
                FuseTraceDiagnostics.Reset();
            }
            info.Environment["RCLONE_RC_USER"] = "localdrive"; info.Environment["RCLONE_RC_PASS"] = rcPassword;
            step = "mounting-windows-drive";
            ConnectionDiagnostics.Record(step);
            process = Process.Start(info) ?? throw new IOException("Could not start filesystem engine");
            lock (engineOutputLock) engineStderr.Clear();
            process.OutputDataReceived += (_, _) => { };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is null) return;
                FuseTraceDiagnostics.Record(e.Data);
                lock (engineOutputLock)
                {
                    if (engineStderr.Count == 24) engineStderr.Dequeue();
                    engineStderr.Enqueue(e.Data);
                }
            };
            process.BeginOutputReadLine(); process.BeginErrorReadLine();
            MountDiagnostics.RecordMount(selected, process.Id, cacheDirectory, cacheSizeGb);
            status.Text = "Mounting drive…";
            ConnectionDiagnostics.Record("mounting-windows-drive");
            bool ready = false;
            for (int i = 0; i < 40; i++)
            {
                if (process.HasExited)
                {
                    process.WaitForExit(); // Complete asynchronous stderr delivery before classifying.
                    mountExitCode = process.ExitCode;
                    string stderr;
                    lock (engineOutputLock) stderr = string.Join("\n", engineStderr);
                    mountFailureCategory = MountDiagnostics.ClassifyEngineFailure(stderr);
                    MountDiagnostics.RecordFailure(selected, mountExitCode.Value, mountFailureCategory, stderr);
                    throw new IOException("Filesystem engine exited");
                }
                if (Directory.Exists(selected + "\\"))
                {
                    try { using var response = await rc.PostAsJsonAsync("core/version", new { }); ready = response.IsSuccessStatusCode; } catch (HttpRequestException) { }
                    if (ready) break;
                }
                await Task.Delay(500);
            }
            if (!ready) throw new TimeoutException("Mount was not ready");
            TeraBoxSessionStore.DeleteRcloneConfig(mountConfigPath);
            drive = selected;
            transferTimer.Start();
            await UpdateTransfersAsync();
            ConnectionDiagnostics.Record("connected-read-write");
            trayIcon.Text = "LocalDrive — TeraBox connected";
            status.Text = "Connected at " + drive + (steamAccess.IsChecked == true ? " — experimental Steam access." : " — normal access.") + (steamAccess.IsChecked == true ? " Uploads delayed 10 minutes; use Sync now after installing." : " Changes upload after files close.");
            process.EnableRaisingEvents = true;
            process.Exited += (_, _) => Dispatcher.BeginInvoke(async () => { if (!closing && !busy && process?.HasExited == true) { await CleanupAsync(); status.Text = "The filesystem engine stopped. Reconnect to retry."; State(false); } });
        }
        catch (Exception e)
        {
            string errorKind = e switch
            {
                RcloneCommandException command => command.DiagnosticCategory + "-exit-" + command.ExitCode,
                _ when mountExitCode.HasValue => "mount-exit-" + mountExitCode.Value + ":" + mountFailureCategory,
                _ => e.GetType().Name
            };
            ConnectionDiagnostics.Record("connection-failed", errorKind, step);
            try { await CleanupAsync(); }
            catch { status.Text = "The engine is still running. Close open drive files, then use Disconnect."; return; }
            status.Text = ConnectionError(e, mountFailureCategory) + " Step: " + step + ".";
            trayIcon.Text = "LocalDrive — disconnected";
        }
        finally { State(false); }
    }

    private static string ConnectionError(Exception error, string? mountFailureCategory = null) => error switch
    {
        RcloneCommandException e when e.DiagnosticCategory == "terabox-session-rejected" => "TeraBox rejected the saved session while checking your account. Sign in again, then reconnect.",
        RcloneCommandException e when e.DiagnosticCategory == "terabox-forbidden" => "The TeraBox web sign-in is saved, but TeraBox denied the account-list request (HTTP 403). This is a provider/session restriction, not a WinFsp mount failure. Sign in again and retry.",
        RcloneCommandException e when e.DiagnosticCategory == "terabox-throttled" => "TeraBox temporarily limited the account check. Wait a few minutes, then reconnect.",
        RcloneCommandException e when e.DiagnosticCategory == "terabox-network-error" => "The TeraBox account check timed out or could not reach the service. Check your connection and retry.",
        RcloneCommandException e => "The TeraBox engine returned error " + e.ExitCode + ". The drive was not mounted.",
        FileNotFoundException => "TeraBox sign-in is saved, but the drive engine is missing. Run Setup-LocalDrive.cmd from the extracted setup folder to finish installation, then open LocalDrive from the Start menu.",
        IOException e when e.Message == "Filesystem engine exited" => MountFailureMessage(mountFailureCategory),
        OperationCanceledException => "TeraBox did not finish its account check within 45 seconds. Check your connection, then retry.",
        InvalidOperationException e when e.Message.StartsWith("Choose a cache folder", StringComparison.Ordinal) => e.Message,
        IOException e when e.Message.StartsWith("The selected cache folder", StringComparison.Ordinal) => e.Message,
        HttpRequestException => "Could not reach the local drive-control endpoint. Reconnect and retry.",
        TimeoutException => "The drive did not become ready. Confirm WinFsp is installed and choose an unused drive letter.",
        _ => "Could not connect (" + error.GetType().Name + "). No drive was mounted. Retry Connect drive; the failed step below identifies where to investigate."
    };

    private static string MountFailureMessage(string? category) => category switch
    {
        "terabox-session-rejected" => "TeraBox declined the saved browser session while starting the drive. Sign in again and retry.",
        "terabox-forbidden" => "The browser sign-in was captured, but TeraBox denied the drive request (HTTP 403). If it repeats after signing in again, TeraBox may be restricting this unofficial connection.",
        "terabox-throttled" => "TeraBox temporarily limited the drive request. Wait a few minutes, then reconnect.",
        "terabox-network-error" => "The drive engine could not reach TeraBox during mount. Check your network and retry.",
        "winfsp-unavailable" => "TeraBox sign-in is valid, but WinFsp did not accept the mount. The bundled driver or launcher is unavailable; run LocalDrive setup again, then restart Windows if it installs a driver.",
        "drive-letter-in-use" => "TeraBox sign-in is valid, but Windows rejected the selected drive letter as already in use. Choose another free letter and reconnect.",
        "mount-access-denied" => "TeraBox sign-in is valid, but Windows denied the mount request. Check the WinFsp service/driver state and retry LocalDrive without changing Windows security settings.",
        "invalid-mount-options" => "TeraBox sign-in is valid, but the drive engine rejected its mount options. The failure details are in the LocalDrive connection diagnostics.",
        "mount-transport-error" => "TeraBox sign-in is valid, but the drive engine failed during mount setup. Check the network and retry; the connection diagnostics contain a safe error category.",
        _ => "TeraBox sign-in is valid, but the drive engine exited while mounting. Its exit code and a redacted failure category were saved in LocalDrive connection diagnostics."
    };

    private async Task TestAllocationAsync()
    {
        if (busy || previewMode || drive == null || process == null) return;
        string root = drive + "\\";
        State(true);
        status.Text = "Testing file creation, 10 MiB allocation, write, flush, shrink and rename…";
        try
        {
            string result = await Task.Run(() => AllocationProbe.Run(root));
            status.Text = result;
        }
        catch (Exception e)
        {
            status.Text = "Allocation test could not complete (" + e.GetType().Name + ").";
        }
        finally { State(false); }
    }

    private async Task DisconnectAsync()
    {
        if (busy || previewMode) return;
        State(true); status.Text = "Disconnecting…";
        try { await CleanupAsync(); status.Text = "Disconnected. Cached files and your local sign-in are kept."; RefreshLetters(); }
        catch (Exception e) { status.Text = "Disconnect failed (" + e.GetType().Name + "). Close game files, use Sync now and wait for uploads before retrying."; }
        finally { State(false); }
    }

    private async Task CleanupAsync()
    {
        var active = process;
        if (active != null && !active.HasExited)
        {
            // Preserve cached changes instead of stopping an engine with unfinished uploads.
            if (drive != null)
            {
                if (rc == null) throw new IOException("Cannot verify pending uploads");
                var pending = await ReadTransfersAsync();
                if (!pending.SafeToDisconnect) throw new IOException("Uploads remain pending");
            }
            try { if (rc != null) { using var response = await rc.PostAsJsonAsync("core/quit", new { }); } } catch { }
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try { await active.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { throw new IOException("Close files and try disconnecting again"); }
        }
        process = null; active?.Dispose(); rc?.Dispose(); rc = null;
        transferTimer.Stop(); transfers.Text = "";
        TeraBoxSessionStore.DeleteRcloneConfig(mountConfigPath);
        drive = null;
    }

    private async Task SyncNowAsync()
    {
        if (busy || previewMode || rc == null || process == null || process.HasExited || drive == null) return;
        if (System.Windows.MessageBox.Show(this,
            "Finish Steam installations and close game files first. Release all currently queued uploads now?",
            "Sync queued files", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        State(true);
        try
        {
            using var response = await rc.PostAsJsonAsync("vfs/queue", new { });
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            int released = 0, skipped = 0;
            if (json.RootElement.TryGetProperty("queue", out var queue) && queue.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in queue.EnumerateArray())
                {
                    if (item.GetProperty("uploading").GetBoolean()) continue;
                    long id = item.GetProperty("id").GetInt64();
                    using var result = await rc.PostAsJsonAsync("vfs/queue-set-expiry", new { id, expiry = -1 });
                    if (result.IsSuccessStatusCode) released++; else skipped++;
                }
            }
            status.Text = $"Released {released} queued upload(s); {skipped} changed or could not be released. Keep LocalDrive open until uploads finish.";
            await UpdateTransfersAsync();
        }
        catch (Exception e) { status.Text = "Sync request failed (" + e.GetType().Name + "). Cache retained; retry Sync now."; }
        finally { State(false); }
    }

    private async Task<TransferState> ReadTransfersAsync()
    {
        using var response = await rc!.PostAsJsonAsync("vfs/stats", new { });
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return TransferState.Parse(json.RootElement);
    }

    private async Task UpdateTransfersAsync()
    {
        if (checkingTransfers || rc == null || process == null || process.HasExited) return;
        checkingTransfers = true;
        try
        {
            var state = await ReadTransfersAsync();
            transfers.Text = state.Description;
            transferTimer.Interval = state.OutOfSpace || state.Errors > 0 ? TimeSpan.FromSeconds(30)
                : state.Queued > 0 || state.Uploading > 0 ? TimeSpan.FromSeconds(5)
                : TimeSpan.FromSeconds(60);
        }
        catch { transfers.Text = "Upload status unavailable. Keep the app open until pending changes can be checked."; }
        finally { checkingTransfers = false; }
    }

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (closing) return;
        e.Cancel = true;
        if (busy) { status.Text = "Wait for the current operation to finish before closing."; return; }
        statusBeforeTray = status.Text;
        Hide(); ShowInTaskbar = false;
        transferTimer.Stop();
        trayIcon.Visible = true;
        trayIcon.Text = process == null ? "LocalDrive — disconnected" : "LocalDrive — TeraBox connected";
        status.Text = "LocalDrive is running in the notification area. Use its menu to reopen or exit.";
    }
}


