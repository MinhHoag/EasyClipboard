using EasyClipboard.HotspotProbe;
using static EasyClipboard.UiScale;

namespace EasyClipboard;

internal sealed class MainWindow : Form
{
    private static Color Canvas => SystemInformation.HighContrast ? SystemColors.Control :
        Program.LightTheme ? Color.FromArgb(226, 226, 226) : Color.FromArgb(29, 29, 29);
    internal static Color Surface => SystemInformation.HighContrast ? SystemColors.Window :
        Program.LightTheme ? Color.White : Color.Black;
    private static Color AppearanceSurface => SystemInformation.HighContrast || Program.LightTheme ? Surface : Color.FromArgb(34, 34, 34);
    internal static Color TextColor => SystemInformation.HighContrast ? SystemColors.WindowText : Program.LightTheme ? Color.FromArgb(25, 25, 25) : Color.White;
    internal static Color SelectionColor => Program.LightTheme ? Color.FromArgb(222, 222, 222) : Color.FromArgb(48, 48, 48);
    internal bool RestartRequested { get; private set; }
    internal bool RebuildRequested { get; private set; }
    internal bool ResumeReceivingAfterRestart { get; private set; }
    // Theme picked on the Customize tab: Program builds a fresh window in the same place, in the same process.
    internal bool ThemeSwitchRequested { get; private set; }
    internal Rectangle LastBounds { get; private set; }
    internal FormWindowState LastState { get; private set; }
    private readonly Identity _identity;
    private readonly HistoryBank _bank;
    private readonly HotspotHost _hotspot;
    private readonly WindowsClipboard _clipboard;
    private readonly TransferService _transfers;
    private readonly ClipboardExport _clipboardExport;
    // Not shown; tracks whether fetching is live this session. The user's choice lives in Settings (_fetchAllowed).
    private readonly CheckBox _allowFetch = new() { Enabled = false };
    private bool _fetchAllowed;
    private bool _closeToTray; // on by default; the user can turn it off in Settings
    private bool _startMinimized; // on by default; the user can turn it off in Settings
    private bool _startHidden; // suppresses the initial Show() so the app starts in the tray
    private bool _startReceivingOnHiddenLaunch;
    private bool _wantTailscale;
    private int _retryAttempt;
    private long _retryAt;
    internal static int RetrySeconds(int attempt) => Math.Min(60, 3 << Math.Min(5, attempt));

    private void ScheduleRetry()
    {
        if (!_wantTailscale || _quitting) return;
        var seconds = RetrySeconds(_retryAttempt++);
        _retryAt = Environment.TickCount64 + seconds * 1000;
        _status.Text = $"Waiting for Tailscale. Retrying in {seconds} seconds. Choose Stop to cancel.";
        UpdateReceiverControls();
    }

    private bool _startMinimizedToTaskbar; // when Start minimized is on but Close to tray is off
    private bool _deferShowExtras; // waits until first restore from taskbar before showing tour / update prompt
    internal const string StartMinimizedOffFile = "start-minimized-off";
    private string _receivingIntro = ""; // the Home pane's top lines while receiving; history lines follow
    private ReceiverServer? _server;
    private HotspotBinding? _binding;
    private readonly bool _preview;
    private readonly bool _demo;
    private bool _demoReceiving;
    private readonly ComboBox _mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = UiScale.Px(210) };
    private readonly ComboBox _interfaces = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = UiScale.Px(250) };
    private readonly Button _refresh = IconButton("Refresh networks");
    private readonly Label _tailscaleStatus = new() { AutoSize = true, Margin = UiScale.Pad(4, 5, 0, 0) };
    private bool HomeMode => _mode.SelectedIndex != 2;
    private bool HomeHttp => _mode.SelectedIndex == 0;
    private bool TailscaleMode => _mode.SelectedIndex == 3;
    private bool HttpTransport => HomeHttp || TailscaleMode;
    private const string DeveloperModePassword = "admin123";
    private readonly string _rememberDeveloperPath;
    private bool _developerUnlocked;
    private bool _checkingUpdates;
    private readonly ToolStripMenuItem _trayUpdate = new("Check for updates") { Visible = false };
    private readonly ToolStripMenuItem _trayReceive = new("Start receiving");
    private readonly TextBox _search = new() { PlaceholderText = "Search history (Ctrl+F)", AccessibleName = "Search history", Dock = DockStyle.Top };
    private CancellationTokenSource? _searchRequest;
    private readonly NotifyIcon _tray;
    private readonly Dictionary<string, Icon> _trayIcons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Icon> _windowIcons = new(StringComparer.Ordinal);
    private string _trayIconStyle = "Default";
    private string _appIconMode = "Dark";
    private bool UseLightIcon => _appIconMode == "Light" || (_appIconMode == "Match theme" && Program.LightTheme);
    private readonly HistoryList _items = new() { Dock = DockStyle.Fill };
    private readonly RadioButton _imagesOnly = new() { Text = "Images", AutoSize = true };
    private readonly RadioButton _textOnly = new() { Text = "Text", AutoSize = true };
    private readonly PreviewTextBox _text = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
    private readonly ZoomPicture _image = new() { Dock = DockStyle.Fill, Visible = false, BackColor = Surface };
    private readonly Label _status = new() { AutoSize = true, Dock = DockStyle.Top };
    // Small dim line over the preview: when the item was saved and what kind it is.
    private readonly Panel _previewInfo = new() { Dock = DockStyle.Top, Height = UiScale.Px(22), Padding = UiScale.Pad(2, 0, 2, 4), BackColor = Surface };
    private readonly Label _previewWhen = new() { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9), TextAlign = ContentAlignment.TopLeft };
    private readonly Label _previewKind = new() { Dock = DockStyle.Right, AutoSize = true, Font = new Font("Segoe UI", 9) };
    private readonly Label _connection = new() { AutoSize = true, Dock = DockStyle.Top };
    private readonly TextBox _setup = new() { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, Height = UiScale.Px(145) }; // sized to its text, so no scrollbar
    // _start is the play/pause toggle: Start when stopped, then Pause / Resume while receiving.
    private readonly Button _start = IconButton("Start receiving");
    private readonly Button _stop = IconButton("Stop receiving");
    private readonly StatusDot _dot = new() { Margin = UiScale.Pad(4, 0, 2, 0) };
    private readonly Label _state = new() { Text = "Stopped", AutoSize = true, Margin = Padding.Empty };
    private readonly ToolTip _tips = new();
    private readonly List<Action> _retheme = []; // re-run by the live theme switch
    private readonly List<Action> _rescale = []; // re-run (after _retheme) when the window's DPI changes
    private readonly List<Action> _postRescale = []; // re-run after layout settles at the new DPI
    private readonly System.Windows.Forms.Timer _blink = new() { Interval = 600 };
    private readonly CalendarView _calendar;
    private Action? _startTour;
    private Tour? _tour;
    private readonly CheckBox _pause = new ReadableCheckBox { Text = "Pause receiving", AutoSize = true, Padding = UiScale.Pad(6), Enabled = false };
    private readonly ToolStripMenuItem _trayPause = new("Pause receiving") { CheckOnClick = true, Enabled = false };
    private readonly ToolStripMenuItem _trayRestart = new("Restart EasyClipboard");
    private bool _quitting;
    private bool _closed;
    private bool _starting;
    private bool _refreshingHistory;
    private Guid? _previewedId;
    private readonly SemaphoreSlim _receiverGate = new(1, 1);
    private int _stopRequests;

    public MainWindow(string? dataRoot = null, bool startReceiving = false, bool demo = false, bool tour = false, bool rebuilt = false)
    {
        Text = demo ? "EasyClipboard Demo" : "EasyClipboard";
        ClientSize = Px(970, 750);
        MinimumSize = Px(760, 620);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10);
        BackColor = Canvas;
        Icon = Icon.ExtractIcon(Application.ExecutablePath, 0, 48) ?? SystemIcons.Application;
        // Bottom status lines read as labels: no closing period, whichever message is shown.
        foreach (var line in new[] { _status, _connection })
        {
            line.TextChanged += (_, _) => { if (line.Text.EndsWith('.')) line.Text = line.Text.TrimEnd('.'); line.Visible = line.Text.Length > 0; };
            line.LiveSetting = System.Windows.Forms.Automation.AutomationLiveSetting.Polite;
            line.TextChanged += (_, _) => { if (line.IsHandleCreated && line.Visible) line.AccessibilityObject.RaiseLiveRegionChanged(); };
            line.Text = line.Text.TrimEnd('.'); // the starting text was set before this hook
        }
        Disposed += (_, _) =>
        {
            foreach (var trayIcon in _trayIcons.Values) trayIcon.Dispose();
            foreach (var winIcon in _windowIcons.Values) winIcon.Dispose();
        };
        StyleTextBox(_setup);
        // One tab stop past the longest label ("History folder"), so every value starts in the same column.
        _setup.HandleCreated += (_, _) =>
        {
            var labelWidth = TextRenderer.MeasureText("History folder", _setup.Font).Width + LogicalToDeviceUnits(16);
            var averageChar = TextRenderer.MeasureText("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ", _setup.Font).Width / 52.0;
            var stops = new[] { (int)Math.Ceiling(labelWidth * 4 / averageChar) }; // EM_SETTABSTOPS takes dialog units: 4 per average character
            SendMessage(_setup.Handle, 0x00CB, 1, stops);
        };
        StyleTextBox(_text);
        foreach (var combo in new[] { _mode, _interfaces })
        {
            if (SystemInformation.HighContrast) continue;
            combo.FlatStyle = FlatStyle.Flat;
            combo.BackColor = Surface;
            combo.ForeColor = TextColor;
            combo.DrawMode = DrawMode.OwnerDrawFixed;
            combo.DrawItem += (_, e) =>
            {
                if (e.Index < 0)
                {
                    // Empty address box: say what to pick instead of showing a blank field.
                    if (combo != _interfaces) return;
                    using var empty = new SolidBrush(Surface);
                    e.Graphics.FillRectangle(empty, e.Bounds);
                    TextRenderer.DrawText(e.Graphics, TailscaleMode ? "Pick a Tailscale address" : "Pick a network", e.Font,
                        Rectangle.Inflate(e.Bounds, -2, 0), DisabledText,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    return;
                }
                var selected = (e.State & DrawItemState.Selected) != 0;
                using var background = new SolidBrush(selected ? SelectionColor : Surface);
                e.Graphics.FillRectangle(background, e.Bounds);
                TextRenderer.DrawText(e.Graphics, combo.GetItemText(combo.Items[e.Index]), e.Font,
                    Rectangle.Inflate(e.Bounds, -2, 0), combo.Enabled ? TextColor : DisabledText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                e.DrawFocusRectangle();
            };
        }
        _preview = dataRoot is not null;
        _demo = demo;
        _identity = new Identity(dataRoot ?? LocalFiles.DefaultRoot);
        _bank = new HistoryBank(dataRoot ?? LocalFiles.DefaultRoot, background: !_preview);
        if (demo)
            try { DemoHistory.Reset(_bank); } // same sample week every launch, in the demo's own folder
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        _rememberDeveloperPath = Path.Combine(_bank.Root, "remember-developer-mode");
        _developerUnlocked = File.Exists(_rememberDeveloperPath);
        _fetchAllowed = !File.Exists(Path.Combine(_bank.Root, "fetch-disabled")); // on by default
        _closeToTray = !File.Exists(Path.Combine(_bank.Root, "close-to-tray-off"));
        _startMinimized = !File.Exists(Path.Combine(_bank.Root, StartMinimizedOffFile));
        (_startHidden, _startMinimizedToTaskbar) = ResolveStartupVisibility(_bank.Root, _preview, _demo, rebuilt);
        _startReceivingOnHiddenLaunch = _startHidden && startReceiving;
        _deferShowExtras = _startMinimizedToTaskbar;
        if (_startMinimizedToTaskbar) WindowState = FormWindowState.Minimized;
        _hotspot = new HotspotHost(false) { Ssid = _identity.Ssid, Password = _identity.WifiPassword };
        _clipboard = new WindowsClipboard(this);
        _transfers = new TransferService(_bank, _clipboard);
        _clipboardExport = new ClipboardExport(_clipboard);
        _transfers.Changed += () => Ui(() => { _status.Text = "Received and copied. Ready to paste."; RefreshHistory(); });
        _hotspot.StatusChanged += message => Ui(() => _status.Text = message);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = Pad(22, 18, 22, 26), ColumnCount = 1, RowCount = 5 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);
        // Decorative edges live in the window margin (the layout's padding band).
        var edgeFile = Path.Combine(_bank.Root, "edges.txt");
        var edgeStyle = File.Exists(edgeFile) ? File.ReadAllText(edgeFile).Trim() : "None";
        var trayIconFile = Path.Combine(_bank.Root, "tray-icon.txt");
        var savedTrayStyle = File.Exists(trayIconFile) ? File.ReadAllText(trayIconFile).Trim() : "Default";
        if (savedTrayStyle is "Monochrome" or "Colored")
        {
            savedTrayStyle = savedTrayStyle == "Monochrome" ? "Minimal" : "Vibrant";
            try { LocalFiles.Write(trayIconFile, System.Text.Encoding.UTF8.GetBytes(savedTrayStyle)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        _trayIconStyle = savedTrayStyle is "Default" or "Vibrant" or "Minimal" ? savedTrayStyle : "Default";
        var appIconFile = Path.Combine(_bank.Root, "app-icon.txt");
        var savedAppIconMode = File.Exists(appIconFile) ? File.ReadAllText(appIconFile).Trim() : "Dark";
        _appIconMode = savedAppIconMode is "Dark" or "Light" or "Match theme" ? savedAppIconMode : "Dark";
        LoadTrayIcons();
        var brandImage = LoadBrandLogoBitmap(LogicalToDeviceUnits(48), UseLightIcon) ?? Icon.ToBitmap();
        Control? sideArtStart = null; // the tab row: side art runs beside the content box, below the tabs
        layout.Paint += (_, e) => EdgeArt.Draw(e.Graphics, layout.ClientRectangle, layout.Padding, edgeStyle, sideArtStart?.Bottom ?? 0);
        layout.Resize += (_, _) => layout.Invalidate();
        // Home, calendar and customize share the body cell; only one is visible.
        var home = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        home.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        home.RowStyles.Add(new RowStyle(SizeType.Absolute, Px(175)));
        home.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var header = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 1, Margin = Pad(0, 0, 0, 8) };
        foreach (var width in new[] { SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize })
            header.ColumnStyles.Add(new ColumnStyle(width, 100));
        var logo = new PictureBox { Image = brandImage, Size = Px(48, 48), SizeMode = PictureBoxSizeMode.Zoom, Margin = Padding.Empty, Cursor = Cursors.Hand };
        header.Controls.Add(logo, 0, 0);
        var titleFont = new Font(Font, FontStyle.Bold);
        HandleCreated += (_, _) => UpdateReceiverControls();
        Disposed += (_, _) =>
        {
            logo.Image?.Dispose();
            titleFont.Dispose();
        };
        var title = new Label { Text = "EasyClipboard", Font = titleFont, AutoSize = true, Margin = Pad(6, 0, 0, 2), Cursor = Cursors.Hand, AccessibleRole = AccessibleRole.Link };
        var state = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, WrapContents = false };
        state.Controls.AddRange([_dot, _state]);
        var titleStack = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Anchor = AnchorStyles.Left, Margin = Padding.Empty };
        titleStack.Controls.AddRange([title, state]);
        header.Controls.Add(titleStack, 1, 0);
        var settings = IconButton("Settings", CreateSettingsIcon(LogicalToDeviceUnits(22)));
        _retheme.Add(() => SetIcon(settings, CreateSettingsIcon(LogicalToDeviceUnits(22))));
        settings.Click += (_, _) => ShowSettings();
        _start.Anchor = _stop.Anchor = AnchorStyles.Left;
        _start.Margin = Pad(22, 0, 0, 0);
        header.Controls.Add(_start, 2, 0);
        header.Controls.Add(_stop, 3, 0);
        header.Controls.Add(settings, 5, 0);
        foreach (var button in new[] { _start, _stop, settings, _refresh }) _tips.SetToolTip(button, button.AccessibleName);
        layout.Controls.Add(header);
        Load += (_, _) => _dot.Size = new Size(LogicalToDeviceUnits(14), _state.Height); // same line height as the text, so it centers
        _rescale.Add(() => _dot.Size = new Size(LogicalToDeviceUnits(14), _state.Height));
        // Blink between full and dimmed green so the dot never disappears.
        var dimStart = Color.FromArgb((StartColor.R + Canvas.R * 2) / 3, (StartColor.G + Canvas.G * 2) / 3, (StartColor.B + Canvas.B * 2) / 3);
        _blink.Tick += (_, _) => _dot.ForeColor = _dot.ForeColor == StartColor ? dimStart : StartColor;
        var network = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty }; // no outer margin, so it lines up with Set up iPhone
        _mode.Items.AddRange(["Home Wi-Fi / LAN (HTTP)", "Home Wi-Fi / LAN (HTTPS)", "Private hotspot (HTTPS)", "Tailscale (encrypted tunnel)"]);
        _mode.AccessibleName = "Connection mode";
        _interfaces.AccessibleName = "PC network address";
        _mode.SelectedIndex = 3;
        _mode.Visible = _developerUnlocked;
        _interfaces.Visible = !_demo;
        var pairing = Button("Set up iPhone");
        PaintButton(pairing, Accent, Color.White); // blue: this is where setup happens
        _retheme.Add(() => PaintButton(pairing, Accent, Color.White));
        pairing.Click += (_, _) => ShowPairing();
        _refresh.Image = CreateRefreshIcon(LogicalToDeviceUnits(18));
        _retheme.Add(() => SetIcon(_refresh, CreateRefreshIcon(LogicalToDeviceUnits(18))));
        _refresh.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        _refresh.Size = new Size(LogicalToDeviceUnits(28), LogicalToDeviceUnits(28));
        _rescale.Add(() => _refresh.Size = new Size(LogicalToDeviceUnits(28), LogicalToDeviceUnits(28)));
        _refresh.Margin = Pad(0, 0, 6, 8);
        network.Controls.AddRange([_mode, _interfaces, _refresh, _tailscaleStatus]);
        // Set up iPhone sits on the right edge, under the settings gear.
        var networkRow = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        networkRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        networkRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pairing.Anchor = AnchorStyles.Top | AnchorStyles.Right; // same top as the row's other controls
        pairing.Margin = Pad(0, 0, 0, 8);
        networkRow.Controls.Add(network, 0, 0);
        networkRow.Controls.Add(pairing, 1, 0);
        layout.Controls.Add(networkRow);
        // Tab row: fetch toggle on the left, view tabs on the right, touching the body below.
        var calendarTab = new WrapTab { Icon = CreateCalendarIcon(LogicalToDeviceUnits(22)), Text = "Calendar", AccessibleName = "Calendar", ForeColor = TextColor, ActiveColor = CalendarView.HeaderColor };
        var shopTab = new WrapTab { Icon = CreatePaletteIcon(LogicalToDeviceUnits(22)), Text = "Customize", AccessibleName = "Customize", ForeColor = TextColor, ActiveColor = CalendarView.Page };
        // Home's wrap joins the setup pane, so it uses that pane's surface color.
        var homeTab = new WrapTab { Icon = CreateHomeIcon(LogicalToDeviceUnits(22)), Text = "Home", AccessibleName = "Home", ForeColor = TextColor, ActiveColor = Surface, Active = true, FlushLeft = true };
        _tips.SetToolTip(calendarTab, "Calendar");
        _tips.SetToolTip(shopTab, "Customize");
        _tips.SetToolTip(homeTab, "Home");
        // Home sits flush with the left edge so its wrap runs straight down into the panel.
        var tabRow = new CompositedTable { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = Pad(0, 2, 0, 0) };
        foreach (var width in new[] { SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent })
            tabRow.ColumnStyles.Add(new ColumnStyle(width, 100));
        _retheme.Add(() =>
        {
            calendarTab.Icon = CreateCalendarIcon(LogicalToDeviceUnits(22));
            shopTab.Icon = CreatePaletteIcon(LogicalToDeviceUnits(22));
            homeTab.Icon = CreateHomeIcon(LogicalToDeviceUnits(22));
            calendarTab.ActiveColor = CalendarView.HeaderColor;
            shopTab.ActiveColor = CalendarView.Page;
            homeTab.ActiveColor = Surface;
            foreach (var tab in new[] { calendarTab, shopTab, homeTab }) { tab.ForeColor = TextColor; tab.Invalidate(); }
        });
        tabRow.Controls.Add(homeTab, 0, 0);
        tabRow.Controls.Add(calendarTab, 1, 0);
        tabRow.Controls.Add(shopTab, 2, 0);
        layout.Controls.Add(tabRow);
        sideArtStart = tabRow;
        tabRow.LocationChanged += (_, _) => layout.Invalidate();
        // FlowLayoutPanel top-aligns its row; center everything on the Pairing button instead.
        Load += (_, _) =>
        {
            foreach (Control control in network.Controls)
                if (control != pairing)
                    control.Margin = control.Margin with { Top = pairing.Margin.Top + (pairing.Height - control.Height) / 2 };
        };
        _refresh.Click += (_, _) => RefreshInterfaces();
        _mode.SelectedIndexChanged += (_, _) =>
        {
            _wantTailscale = false;
            _pause.Checked = false;
            _interfaces.Enabled = _refresh.Enabled = HomeMode;
            RefreshInterfaces();
            ShowStoppedSetup();
        };
        _pause.CheckedChanged += (_, _) => { _transfers.Paused = _pause.Checked; UpdateReceiverControls(); };
        _allowFetch.CheckedChanged += (_, _) => _clipboardExport.Enabled = _allowFetch.Checked;
        home.Controls.Add(new RoundedPane(_setup) { Margin = Pad(0, 0, 0, 3), SquareTopLeft = true }); // joins the Home tab
        // Fit the setup pane to its wrapped lines: pane padding 8 top and bottom, plus the 3 margin below.
        void FitSetup()
        {
            if (!_setup.IsHandleCreated) return;
            var lines = _setup.GetLineFromCharIndex(Math.Max(0, _setup.TextLength - 1)) + 1;
            home.RowStyles[0].Height = lines * _setup.Font.Height + LogicalToDeviceUnits(8 + 8 + 3 + 4); // live DPI: this reruns after a monitor move
        }
        _setup.TextChanged += (_, _) => FitSetup();
        _setup.SizeChanged += (_, _) => FitSetup();
        _setup.HandleCreated += (_, _) => FitSetup();
        var split = new SplitContainer { Dock = DockStyle.Fill, Size = Px(900, 350), SplitterDistance = Px(350), Margin = Padding.Empty };
        var history = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = Surface };
        history.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        history.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        history.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        history.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        history.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var filters = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        var all = new RadioButton { Text = "All", AutoSize = true, Checked = true };
        foreach (var filter in new[] { all, _imagesOnly, _textOnly })
        {
            if (!SystemInformation.HighContrast)
            {
                filter.Appearance = Appearance.Button;
                filter.FlatStyle = FlatStyle.Flat;
                filter.UseVisualStyleBackColor = false;
                filter.FlatAppearance.BorderSize = 0;
                filter.FlatAppearance.CheckedBackColor = SelectionColor;
                filter.ForeColor = TextColor;
                RoundButtonCorners(filter);
            }
            filter.CheckedChanged += (_, _) =>
            {
                if (filter.Checked) RefreshHistory();
            };
            filters.Controls.Add(filter);
        }
        history.Controls.Add(filters, 0, 0);
        _search.BackColor = Surface;
        _search.ForeColor = TextColor;
        _search.TextChanged += (_, _) => RefreshHistory(updateCalendar: false);
        _search.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) _search.Clear();
            else if (e.KeyCode is Keys.Down or Keys.Enter && _items.EntryCount > 0)
            {
                _items.Focus();
                _items.SelectFirst();
            }
            else return;
            e.SuppressKeyPress = true;
        };
        history.Controls.Add(_search, 0, 1);
        history.Controls.Add(_items, 0, 2);
        // Item actions sit on the preview they act on: Copy Again far left, Delete far right.
        var copy = Button("Copy again", floating: true);
        copy.Click += async (_, _) => { if (_items.SelectedItem is HistoryEntry entry) await CopyEntryAsync(entry); };
        async Task CopyEntryAsync(HistoryEntry entry)
        {
            try
            {
                var item = _bank.Find(entry.Id);
                if (item is null) { RefreshHistory(); return; }
                await _clipboard.ApplyAsync(item, () => { });
                _status.Text = "Copied. Ready to paste.";
            }
            catch (Exception) { _status.Text = "Couldn't copy that item. Try again."; }
        }
        var delete = Button("Delete", floating: true);
        // Colour plan A: blue fill for the main action, red fill for the destructive one.
        PaintButton(copy, Accent, Color.White);
        PaintButton(delete, Danger, Color.White);
        _retheme.Add(() => { PaintButton(copy, Accent, Color.White); PaintButton(delete, Danger, Color.White); });
        delete.Click += (_, _) => { if (_items.SelectedItem is HistoryEntry entry) DeleteEntry(entry); };
        void DeleteEntry(HistoryEntry entry)
        {
            var skipFile = Path.Combine(_bank.Root, "delete-no-confirm");
            if (!File.Exists(skipFile))
            {
                if (!Confirm("Delete this item?", entry.Label, "Delete", this, destructive: true, offerDontAsk: true, out var dontAsk)) return;
                if (dontAsk)
                    try { LocalFiles.Write(skipFile, []); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } // it just asks again next time
            }
            Guard(() => { _bank.Delete(entry.Id); RefreshHistory(); });
        }
        _items.KeyDown += async (_, e) =>
        {
            if (e.KeyData == Keys.Escape) { _search.Clear(); e.SuppressKeyPress = true; return; }
            if (_items.SelectedItem is not HistoryEntry entry) return;
            if (e.KeyData == Keys.Delete) { e.SuppressKeyPress = true; DeleteEntry(entry); }
            else if (e.KeyData == (Keys.Control | Keys.C) || e.KeyData == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await CopyEntryAsync(entry);
            }
        };
        void UpdateItemActions() => copy.Enabled = delete.Enabled = _items.SelectedItem is not null;
        _items.SelectedIndexChanged += (_, _) => UpdateItemActions();
        UpdateItemActions();
        // The two buttons float over the bottom corners of the preview, with no bar of their own.
        var previewBody = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Surface };
        _previewInfo.Controls.AddRange([_previewWhen, _previewKind]);
        previewBody.Controls.AddRange([copy, delete, _text, _image, _previewInfo]); // buttons first, so they sit on top; the date line docks first
        // Read-only preview: text can still be selected, but no blinking caret suggests it can be typed in.
        _text.GotFocus += (_, _) => HideCaret(_text.Handle);
        _text.MouseUp += (_, _) => HideCaret(_text.Handle);
        _text.KeyUp += (_, _) => HideCaret(_text.Handle);
        copy.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        delete.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        void PlaceItemActions()
        {
            var gap = LogicalToDeviceUnits(10);
            var bottom = previewBody.ClientSize.Height - gap;
            copy.Location = new Point(gap, bottom - copy.Height);
            // Clear of the text box's scroll bar on the right; photos have none.
            var scrollBar = _text.Visible ? SystemInformation.VerticalScrollBarWidth : 0;
            delete.Location = new Point(previewBody.ClientSize.Width - delete.Width - gap - scrollBar, bottom - delete.Height);
        }
        previewBody.Layout += (_, _) => PlaceItemActions();
        void Shadows(object? sender, PaintEventArgs e)
        {
            if (!copy.Enabled || SystemInformation.HighContrast || sender is not Control content) return;
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var unit = content.DeviceDpi / 96f;
            ReadOnlySpan<byte> opacity = [8, 8, 7, 6, 5, 4, 3, 2, 1, 1];
            foreach (var button in new[] { copy, delete })
            {
                var bounds = (RectangleF)button.Bounds;
                bounds.Offset(-content.Left, -content.Top + 1.5f * unit);
                for (int layer = opacity.Length; layer >= 1; layer--)
                {
                    var spread = (layer - 0.5f) * unit;
                    using var path = new System.Drawing.Drawing2D.GraphicsPath();
                    path.AddRoundedRectangle(RectangleF.Inflate(bounds, spread, spread), new SizeF(5 * unit + spread, 5 * unit + spread));
                    using var shade = new SolidBrush(Color.FromArgb(opacity[layer - 1], Color.Black));
                    g.FillPath(shade, path);
                }
            }
        }
        _image.Paint += Shadows;
        _text.Paint += Shadows;


        // Bulk clears sit under the list they clear.
        var clear = Button("Clear history");
        clear.Click += (_, _) =>
        {
            var total = _bank.ListEntries().Count;
            if (total == 0) { _status.Text = "History is already empty."; return; }
            if (Confirm(total == 1 ? "Delete the 1 saved item?" : $"Delete all {total} saved items?", "This can't be undone.", "Delete all"))
                Guard(() => { _bank.Clear(); RefreshHistory(); });
        };
        var duplicates = Button("Clear duplicates");
        duplicates.Click += async (_, _) =>
        {
            if (!Confirm("Clear duplicates?", "Keeps the newest copy of each item and deletes the other copies. This can't be undone.", "Clear duplicates")) return;

            duplicates.Enabled = false;
            try
            {
                var removed = await Task.Run(_bank.ClearDuplicates);
                _status.Text = removed switch
                {
                    0 => "No duplicate entries found.",
                    1 => "Removed 1 duplicate entry.",
                    _ => $"Removed {removed} duplicate entries."
                };
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { _status.Text = "Couldn't remove duplicates. " + FolderFix; }
            finally
            {
                if (!IsDisposed)
                {
                    RefreshHistory();
                    duplicates.Enabled = true;
                }
            }
        };
        var clears = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Margin = Pad(0, 10, 0, 0) };
        clears.Controls.AddRange([duplicates, clear]);
        _search.TextChanged += (_, _) => clears.Enabled = string.IsNullOrWhiteSpace(_search.Text);
        history.Controls.Add(clears, 0, 3);

        // Right-click an item: when it was saved, then Copy or Delete.
        var itemMenu = new ContextMenuStrip();
        var savedDate = new ToolStripLabel();
        var savedTime = new ToolStripLabel();
        HistoryEntry? menuEntry = null;
        itemMenu.Items.AddRange([savedDate, savedTime, new ToolStripSeparator(),
            new ToolStripMenuItem("Copy", null, async (_, _) => { if (menuEntry is not null) await CopyEntryAsync(menuEntry); }),
            new ToolStripMenuItem("Delete", null, (_, _) => { if (menuEntry is not null) DeleteEntry(menuEntry); })]);
        itemMenu.Opening += (_, e) =>
        {
            // The row under the mouse, or the selected row when opened from the keyboard.
            var point = _items.PointToClient(Cursor.Position);
            menuEntry = _items.ClientRectangle.Contains(point) ? _items.EntryAt(point) : _items.SelectedItem;
            if (menuEntry is null) { e.Cancel = true; return; }
            _items.Select(menuEntry.Id);
            var saved = menuEntry.ReceivedAt.ToLocalTime();
            savedDate.Text = saved.ToString("D");
            savedTime.Text = saved.ToString("t");
        };
        _items.ContextMenuStrip = itemMenu;
        split.SplitterWidth = Px(8);
        split.Panel1MinSize = split.Panel2MinSize = Px(25); // the WinForms default of 25, in device pixels
        // History / Preview start at 350 of 900 at any DPI or window width. Dragging works while on Home; switching
        // tabs (ShowPage) puts it back.
        void ResetSplit()
        {
            var max = split.Width - split.Panel2MinSize - split.SplitterWidth;
            if (max < split.Panel1MinSize) return; // too narrow to place it yet
            var distance = Math.Clamp((int)Math.Round(split.Width * (350.0 / 900.0)), split.Panel1MinSize, max);
            if (split.SplitterDistance != distance) split.SplitterDistance = distance;
        }
        Load += (_, _) => ResetSplit();
        _postRescale.Add(ResetSplit);
        split.Panel1.Controls.Add(new RoundedPane(history));
        split.Panel2.Controls.Add(new RoundedPane(previewBody));
        _tips.SetToolTip(_image, "Scroll or use + and - to zoom. Drag or use arrow keys to move. Double-click or press Home to fit.");
        home.Controls.Add(split);
        _calendar = new CalendarView(id => _bank.Find(id)) { Dock = DockStyle.Fill, Margin = Padding.Empty };
        var weekLabel = new Label { AutoSize = true, Anchor = AnchorStyles.Left, BackColor = CalendarView.HeaderColor, ForeColor = TextColor, Font = titleFont, Margin = Pad(10, 0, 12, 0) };
        _calendar.WeekChanged += () => weekLabel.Text = $"{_calendar.WeekStart:MMM d} - {_calendar.WeekStart.AddDays(6):MMM d, yyyy}";
        var previous = IconButton("Previous week", CreateChevronIcon(LogicalToDeviceUnits(18), left: true));
        var next = IconButton("Next week", CreateChevronIcon(LogicalToDeviceUnits(18), left: false));
        _retheme.Add(() =>
        {
            SetIcon(previous, CreateChevronIcon(LogicalToDeviceUnits(18), left: true));
            SetIcon(next, CreateChevronIcon(LogicalToDeviceUnits(18), left: false));
        });
        var today = Button("This week");
        today.Anchor = AnchorStyles.Right;
        today.Margin = Pad(0, 0, 4, 0);
        PaintButton(today, Inverted, Program.LightTheme ? Color.White : Color.FromArgb(20, 20, 20)); // inverted: a jump, not a setting
        _retheme.Add(() => PaintButton(today, Inverted, Program.LightTheme ? Color.White : Color.FromArgb(20, 20, 20)));
        _tips.SetToolTip(previous, previous.AccessibleName);
        _tips.SetToolTip(next, next.AccessibleName);
        previous.Click += (_, _) => _calendar.ShowWeek(_calendar.WeekStart.AddDays(-7));
        next.Click += (_, _) => _calendar.ShowWeek(_calendar.WeekStart.AddDays(7));
        today.Click += (_, _) => _calendar.ShowWeek(DateTime.Today, selectDay: true);
        var weekNav = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, BackColor = CalendarView.HeaderColor, Padding = Pad(8, 8, 8, 0), ColumnCount = 5, RowCount = 1, Margin = Padding.Empty };
        foreach (var width in new[] { SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize })
            weekNav.ColumnStyles.Add(new ColumnStyle(width, 100));
        weekNav.Controls.Add(previous, 0, 0);
        weekNav.Controls.Add(next, 1, 0);
        weekNav.Controls.Add(weekLabel, 2, 0);
        weekNav.Controls.Add(today, 4, 0);
        // Full black or white so the calendar stands apart from the gray window.
        var calendarPage = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = CalendarView.Page, Margin = Padding.Empty, Visible = false };
        calendarPage.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        calendarPage.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        calendarPage.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        calendarPage.Controls.Add(weekNav, 0, 0);
        calendarPage.Controls.Add(_calendar, 0, 1);
        // The whole page scrolls, so more sections can be added later; nothing inside has its own scroll box.
        var customizePage = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 10, BackColor = CalendarView.Page, Margin = Padding.Empty, Padding = Pad(20, 16, 20, 16), Visible = false, AutoScroll = true };
        customizePage.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var row = 0; row < 10; row++) customizePage.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        // Theme: switches straight away by rebuilding the window in place (no relaunch).
        customizePage.Controls.Add(new Label { Text = "Theme", Font = titleFont, AutoSize = true, ForeColor = TextColor, Margin = Pad(0, 0, 0, 4) }, 0, 0);
        var themes = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = CalendarView.Page, Margin = Pad(0, 0, 0, 8) };
        foreach (var name in new[] { "Dark", "Light", "System" })
        {
            var option = new ThemeTile(name) { Selected = name == Program.Appearance }; // a little window in that theme, like the Edges tiles
            _retheme.Add(() => option.Selected = name == Program.Appearance);
            option.Click += (_, _) =>
            {
                if (name == Program.Appearance) return;
                try { LocalFiles.Write(Path.Combine(_bank.Root, Program.AppearanceFile), System.Text.Encoding.UTF8.GetBytes(name)); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                { _status.Text = "Couldn't save the theme."; return; }
                ApplyThemeLive(name);
            };
            themes.Controls.Add(option);
        }
        customizePage.Controls.Add(themes, 0, 1);
        // App icon: dark clipboard, light clipboard, or match the current window theme.
        customizePage.Controls.Add(new Label { Text = "App icon", Font = titleFont, AutoSize = true, ForeColor = TextColor, Margin = Pad(0, 0, 0, 4) }, 0, 2);
        var appIconTiles = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = CalendarView.Page, Margin = Pad(0, 0, 0, 8) };
        var trayTiles = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = CalendarView.Page, Margin = Pad(0, 0, 0, 8) };
        void RefreshAppIcon()
        {
            var nextBrand = LoadBrandLogoBitmap(LogicalToDeviceUnits(48), UseLightIcon) ?? Icon.ToBitmap();
            var oldBrand = logo.Image;
            logo.Image = nextBrand;
            oldBrand?.Dispose();
            foreach (TrayIconTile trayTile in trayTiles.Controls)
                trayTile.SetPreviews(CreateTrayPreviews(trayTile.Style, nextBrand, UseLightIcon));
            UpdateReceiverControls();
        }
        _retheme.Add(() => { if (_appIconMode == "Match theme") RefreshAppIcon(); });
        var previewSize = LogicalToDeviceUnits(48);
        foreach (var mode in new[] { "Dark", "Light", "Match theme" })
        {
            var darkPreview = LoadBrandLogoBitmap(previewSize, light: false) ?? Icon.ToBitmap();
            var lightPreview = LoadBrandLogoBitmap(previewSize, light: true) ?? Icon.ToBitmap();
            var tile = new AppIconTile(mode, darkPreview, lightPreview) { Selected = mode == _appIconMode };
            tile.Click += (_, _) =>
            {
                if (mode == _appIconMode) return;
                try { LocalFiles.Write(appIconFile, System.Text.Encoding.UTF8.GetBytes(mode)); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                { _status.Text = "Couldn't save the app icon."; return; }
                _appIconMode = mode;
                foreach (AppIconTile other in appIconTiles.Controls) other.Selected = other == tile;
                RefreshAppIcon();
            };
            appIconTiles.Controls.Add(tile);
        }
        customizePage.Controls.Add(appIconTiles, 0, 3);
        // New DPI: redraw the header logo, the tray tile previews (both inside RefreshAppIcon) and the app icon tiles.
        _rescale.Add(() =>
        {
            RefreshAppIcon();
            var size = LogicalToDeviceUnits(48);
            foreach (AppIconTile tile in appIconTiles.Controls)
                tile.SetPreviews(LoadBrandLogoBitmap(size, light: false) ?? Icon.ToBitmap(), LoadBrandLogoBitmap(size, light: true) ?? Icon.ToBitmap());
        });
        // Tray icon: brand icon with state dot (Default), colored dot-grid (Vibrant), or monochrome dot-grid (Minimal).
        customizePage.Controls.Add(new Label { Text = "Tray icon", Font = titleFont, AutoSize = true, ForeColor = TextColor, Margin = Pad(0, 0, 0, 4) }, 0, 4);
        foreach (var style in new[] { "Default", "Vibrant", "Minimal" })
        {
            var tile = new TrayIconTile(style, CreateTrayPreviews(style, brandImage, UseLightIcon)) { Selected = style == _trayIconStyle };
            tile.Click += (_, _) =>
            {
                if (style == _trayIconStyle) return;
                try { LocalFiles.Write(trayIconFile, System.Text.Encoding.UTF8.GetBytes(style)); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                { _status.Text = "Couldn't save the tray icon style."; return; }
                _trayIconStyle = style;
                foreach (TrayIconTile other in trayTiles.Controls) other.Selected = other == tile;
                UpdateReceiverControls();
            };
            trayTiles.Controls.Add(tile);
        }
        customizePage.Controls.Add(trayTiles, 0, 5);
        customizePage.Controls.Add(new Label { Text = "Frame", Font = titleFont, AutoSize = true, ForeColor = TextColor, Margin = Pad(0, 0, 0, 4) }, 0, 6);
        customizePage.Controls.Add(new Label { Text = "Decorate the sides and bottom of the window.", AutoSize = true, ForeColor = DisabledText, Margin = Pad(0, 0, 0, 12) }, 0, 7);
        var edgeTiles = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, BackColor = CalendarView.Page, Margin = Padding.Empty }; // wraps onto new rows as more styles are added
        foreach (var style in EdgeArt.Styles)
        {
            var tile = new EdgeTile(style) { Selected = style == edgeStyle };
            tile.Click += (_, _) =>
            {
                try { LocalFiles.Write(edgeFile, System.Text.Encoding.UTF8.GetBytes(style)); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                { _status.Text = "Couldn't save the frame style."; return; }
                edgeStyle = style;
                foreach (EdgeTile other in edgeTiles.Controls) other.Selected = other == tile;
                layout.Invalidate();
            };
            edgeTiles.Controls.Add(tile);
        }
        customizePage.Controls.Add(edgeTiles, 0, 8);
        var body = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        body.Controls.AddRange([home, calendarPage, customizePage]);
        // Round all four page corners like the Home panes.
        foreach (var page in new Control[] { calendarPage, customizePage })
            page.SizeChanged += (_, _) =>
            {
                if (SystemInformation.HighContrast || page.Width < 30 || page.Height < 30) return;
                var d = LogicalToDeviceUnits(20);
                using var shape = new System.Drawing.Drawing2D.GraphicsPath();
                shape.AddArc(0, 0, d, d, 180, 90);
                shape.AddArc(page.Width - d, 0, d, d, 270, 90);
                shape.AddArc(page.Width - d, page.Height - d, d, d, 0, 90);
                shape.AddArc(0, page.Height - d, d, d, 90, 90);
                shape.CloseFigure();
                page.Region?.Dispose();
                page.Region = new Region(shape);
            };
        layout.Controls.Add(body);
        // Buffer the panels that repaint on a page swap (the edge art lives on layout), so they don't flicker.
        var buffered = typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        foreach (var panel in new Control[] { layout, body, home, calendarPage, customizePage }) buffered.SetValue(panel, true);
        if (rebuilt) Shown += (_, _) => ShowPage(customizePage); // the theme was picked there
        void ShowPage(Control page)
        {
            if (page == calendarPage && !calendarPage.Visible) _calendar.ShowWeek(DateTime.Today, selectDay: true);
            var switching = !page.Visible;
            body.SuspendLayout(); // one layout pass for the whole swap
            foreach (Control view in body.Controls) view.Visible = view == page;
            body.ResumeLayout();
            if (switching)
            {
                // Custom sizes last only until the next tab switch.
                ResetSplit();
                _calendar.ResetColumnSizes();
            }
            calendarTab.Active = page == calendarPage;
            shopTab.Active = page == customizePage;
            homeTab.Active = page == home;
            if (page == calendarPage) _calendar.Focus();
        }
        calendarTab.Click += (_, _) => ShowPage(calendarPage.Visible ? home : calendarPage);
        shopTab.Click += (_, _) => ShowPage(customizePage.Visible ? home : customizePage);
        homeTab.Click += (_, _) => ShowPage(home);
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyData != (Keys.Control | Keys.F)) return;
            ShowPage(home);
            _search.Focus();
            _search.SelectAll();
            e.SuppressKeyPress = true;
        };
        _calendar.VisibleChanged += (_, _) => { if (_calendar.Visible) _calendar.Preload(); };
        // Double-click a calendar card to see it full size in the home preview.
        _calendar.Activated += entry =>
        {
            // Get Home ready while it's still hidden, with screen updates paused, then show it in one repaint.
            SendMessage(body.Handle, WmSetRedraw, IntPtr.Zero, IntPtr.Zero);
            try
            {
                _search.Clear();
                all.Checked = true; // the entry must be in the list to preview it
                _items.Select(entry.Id);
                ShowPage(home);
            }
            finally
            {
                SendMessage(body.Handle, WmSetRedraw, 1, IntPtr.Zero);
                body.Refresh();
            }
        };
        title.Click += (_, _) => ShowPage(home);
        logo.Click += (_, _) => ShowPage(home);
        // Single auto-shrinking footer so a hidden status line never leaves a blank gap above _connection,
        // and the text stays clear of the bottom decorative frame band.
        var footer = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Margin = Pad(2, 6, 2, 6), BackColor = Canvas };
        footer.Controls.Add(_connection); // Dock.Top stacks last-added on top: _status above _connection
        footer.Controls.Add(_status);
        void SyncFooter() => footer.Visible = _status.Visible || _connection.Visible;
        _status.VisibleChanged += (_, _) => SyncFooter();
        _connection.VisibleChanged += (_, _) => SyncFooter();
        SyncFooter();
        layout.Controls.Add(footer);
        _items.SelectedIndexChanged += (_, _) => Preview();
        VisibleChanged += (_, _) => { Preview(); UpdateReceiverControls(); };
        Resize += (_, _) => Preview();
        _start.Click += async (_, _) =>
        {
            if (_server is not null || _demoReceiving) _pause.Checked = !_pause.Checked;
            else await StartAsync();
        };
        _stop.Click += async (_, _) => await StopAsync();
        _stop.Enabled = false;
        var menu = new ContextMenuStrip();
        var menuVersion = Application.ProductVersion.Split('+')[0];
        menu.Items.Add(new ToolStripMenuItem($"EasyClipboard v{menuVersion}") { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Open history", null, (_, _) => OpenWindow());
        _trayPause.CheckedChanged += (_, _) => _pause.Checked = _trayPause.Checked;
        _pause.CheckedChanged += (_, _) => _trayPause.Checked = _pause.Checked;
        _trayReceive.Click += async (_, _) =>
        {
            if (_server is not null || _demoReceiving || _wantTailscale) await StopAsync();
            else await StartAsync();
        };
        menu.Items.Add(_trayReceive);
        menu.Items.Add(_trayPause);
        _trayUpdate.Click += async (_, _) => { OpenWindow(); await CheckForUpdateAsync(interactive: true); };
        menu.Items.Add(_trayUpdate);
        if (!_preview)
        {
            var startup = new ToolStripMenuItem("Start with Windows");
            menu.Opening += (_, _) => startup.Checked = StartsWithWindows; // Settings can change it too
            startup.Click += (_, _) => Guard(() => SetStartWithWindows(!StartsWithWindows));
            menu.Items.Add(startup);
        }
        menu.Items.Add("Set up iPhone", null, (_, _) => { OpenWindow(); ShowPairing(); });
        _trayRestart.Click += (_, _) => Restart(rebuildSource: _developerUnlocked);
        menu.Items.Add(_trayRestart);
        menu.Items.Add("Quit", null, (_, _) => { _quitting = true; Close(); });
        _tray = new NotifyIcon { Icon = Icon, Text = "EasyClipboard", ContextMenuStrip = menu, Visible = !_preview };
        _tray.DoubleClick += (_, _) => OpenWindow();
        var networkTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        networkTimer.Tick += async (_, _) =>
        {
            if (_quitting || !TailscaleMode || _starting || _stopRequests > 0 || !_bank.Ready.IsCompletedSuccessfully) return;
            if (_server is not null)
            {
                try { if (_binding?.IsPresent() == true) return; }
                catch (System.Net.NetworkInformation.NetworkInformationException) { return; }
                ShowTailscaleStatus(false);
                await StopAsync(reconnect: true);
                ScheduleRetry();
            }
            else if (_wantTailscale)
            {
                if (Environment.TickCount64 >= _retryAt) await StartAsync();
            }
            else if (Visible && !_interfaces.DroppedDown) RefreshInterfaces();
        };
        if (!_preview)
        {
            networkTimer.Start();
            if (File.Exists(LegacyStartup) && !File.Exists(StartupFile))
                Guard(() =>
                {
                    var command = File.ReadAllText(LegacyStartup).TrimEnd();
                    var target = Path.Combine(AppContext.BaseDirectory, "EasyClipboard.exe").Replace("%", "%%");
                    if (command.Contains(target, StringComparison.OrdinalIgnoreCase) && command.EndsWith("--start-receiving", StringComparison.OrdinalIgnoreCase))
                        SetStartWithWindows(true);
                });
        }
        FormClosing += async (_, args) =>
        {
            if (_closed) return;
            args.Cancel = true;
            if (!_quitting && !_demo && _closeToTray)
            {
                Hide();
                var noticeFile = Path.Combine(_bank.Root, "tray-notice-shown");
                if (!File.Exists(noticeFile))
                {
                    _tray.ShowBalloonTip(6000, "EasyClipboard is still running",
                        "It keeps receiving from the tray. Right-click the tray icon to quit, or turn this off in Settings.", ToolTipIcon.Info);
                    try { LocalFiles.Write(noticeFile, []); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                }
                return;
            }
            _quitting = true;
            Enabled = false;
            networkTimer.Dispose();
            _blink.Dispose();
            _tour?.Dispose();
            await StopAsync();
            try { await _bank.Ready; } catch (Exception) { } // Finish any migration before another process opens history.
            _tray.Dispose();
            _identity.Dispose();
            _searchRequest?.Cancel();
            _closed = true;
            var currentImage = _image.Image;
            _image.Image = null;
            currentImage?.Dispose();
            Close();
        };
        RefreshInterfaces();
        ShowStoppedSetup();
        if (_bank.Ready.IsCompletedSuccessfully) RefreshHistory();
        else
        {
            clear.Enabled = duplicates.Enabled = false;
            _text.Text = "Loading saved clips...";
            if (IsHandleCreated) BeginInvoke((Action)FinishHistory);
            else HandleCreated += (_, _) => BeginInvoke((Action)FinishHistory);
            async void FinishHistory()
            {
                try { await _bank.Ready; }
                catch (Exception) { if (!_quitting) _status.Text = "Cannot open history. " + FolderFix; return; }
                if (_quitting || IsDisposed) return;
                clear.Enabled = duplicates.Enabled = true;
                RefreshHistory();
                UpdateReceiverControls();
            }
        }
        if (!_startMinimizedToTaskbar) Shown += (_, _) => OpenWindow();
        else Shown += (_, _) => _startMinimizedToTaskbar = false;
        // First-time tour: once per data folder (every launch for --demo-tour). Not in screenshot previews.
        var tourDone = Path.Combine(_bank.Root, "tour-done");
        _startTour = () =>
        {
            if (_tour is not null || _quitting) return;
            ShowPage(home);
            // Kept short on purpose: only what someone needs before their first transfer.
            _tour = new Tour(this, [
                new("Start", "Choose Start receiving. Active means ready.",
                    () => [_start, _stop, titleStack]),
                new("Network", "Pick this PC's Tailscale address.",
                    () => [network]),
                new("iPhone setup", "Scan the setup code in Set up iPhone with \"First time Setup\". These are the values it saves.",
                    () => [pairing], ShortcutValues),
                new("Done", "Everything else is in Settings, including this tour.",
                    () => [settings]),
            ], text => SettingsButton(text));
            _tour.Finished += () =>
            {
                _tour = null;
                if (!tour) try { LocalFiles.Write(tourDone, []); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            };
            _tour.Start();
        };
        void RunShowExtras()
        {
            if ((!_preview || _demo) && !rebuilt && (tour || !File.Exists(tourDone))) BeginInvoke(_startTour);
        }
        Shown += (_, _) => { if (!_deferShowExtras) RunShowExtras(); };
        if (_deferShowExtras)
            Resize += (_, _) =>
            {
                if (!_deferShowExtras || WindowState == FormWindowState.Minimized) return;
                _deferShowExtras = false;
                RunShowExtras();
            };
        if (startReceiving && !_startHidden) Shown += async (_, _) => await StartAsync();
    }

    internal void FinishPreview() { _quitting = true; Close(); }

    private void SwitchTheme()
    {
        if (_quitting) return;
        ThemeSwitchRequested = true;
        ResumeReceivingAfterRestart = TailscaleMode && _server is not null;
        LastBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        LastState = WindowState == FormWindowState.Maximized ? FormWindowState.Maximized : FormWindowState.Normal;
        _quitting = true;
        // Program swaps a ready window in on top before this one closes; without it (demo, previews) just close.
        if (ThemeSwitch is { } swap) swap(); else Close();
    }

    internal event Action? ThemeSwitch;

    // Prototype: switch the theme in place. Remember the old colours, switch, then swap each old colour for its
    // new one on every control, restyle the buttons and redraw the icons. Custom-drawn parts read the new colours
    // on their next paint.
    private void ApplyThemeLive(string appearance)
    {
        Color[] Backs() => [Canvas, Surface, SelectionColor, CalendarView.Page, CalendarView.HeaderColor];
        Color[] Fores() => [TextColor, DisabledText];
        var oldBacks = Backs();
        var oldFores = Fores();
        Program.ApplyAppearance(appearance);
        var newBacks = Backs();
        var newFores = Fores();
        var dark = !Program.LightTheme;
        static int Find(Color[] palette, Color color) => Array.FindIndex(palette, entry => entry.ToArgb() == color.ToArgb());
        void Walk(Control control)
        {
            if (control is ReadableButton button) StyleButton(button);
            else
            {
                if (control is ButtonBase { FlatStyle: FlatStyle.Flat } flat && Find(oldBacks, flat.FlatAppearance.CheckedBackColor) is var pill and >= 0)
                    flat.FlatAppearance.CheckedBackColor = newBacks[pill]; // the All / Images / Text pills
                if (Find(oldBacks, control.BackColor) is var back and >= 0) control.BackColor = newBacks[back];
                if (Find(oldFores, control.ForeColor) is var fore and >= 0) control.ForeColor = newFores[fore];
            }
            // Scrollbars and text-box frames come from Windows' own theme, chosen when the control was made.
            if (control.IsHandleCreated && control is TextBoxBase or ScrollableControl or ScrollBar or ComboBox)
                SetWindowTheme(control.Handle, control is ComboBox ? (dark ? "DarkMode_CFD" : "CFD") : (dark ? "DarkMode_Explorer" : "Explorer"), null);
            foreach (Control child in control.Controls) Walk(child);
        }
        SuspendLayout();
        try
        {
            Walk(this);
            foreach (var action in _retheme) action();
            UpdateReceiverControls(); // play/stop icons
        }
        finally { ResumeLayout(); }
        var titleBar = dark ? 1 : 0; // DWMWA_USE_IMMERSIVE_DARK_MODE: the title bar follows the theme too
        DwmSetWindowAttribute(Handle, 20, ref titleBar, sizeof(int));
        Invalidate(true);
    }

    // Moved to a monitor with another DPI (or the scale changed live). WinForms has already rescaled the controls'
    // bounds, fonts and margins by newDpi / oldDpi; redraw what was baked at the old DPI. Every redraw goes through
    // SetIcon / SetPreviews / RefreshAppIcon, which dispose the bitmap they replace.
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        // Drop the old floor first: moving to a lower DPI, it would stop the window shrinking to the suggested size.
        var floor = MinimumSize;
        if (e.DeviceDpiNew != e.DeviceDpiOld) MinimumSize = Size.Empty;
        base.OnDpiChanged(e);
        if (e.DeviceDpiNew == e.DeviceDpiOld) { MinimumSize = floor; return; }
        SuspendLayout();
        try
        {
            MinimumSize = LogicalToDeviceUnits(new Size(760, 620));
            foreach (var action in _retheme) action(); // icons at the new size (colors are unchanged)
            foreach (var action in _rescale) action();
            UpdateReceiverControls(); // play/stop icons
        }
        finally { ResumeLayout(true); }
        PerformLayout();
        foreach (var action in _postRescale) action();
        Invalidate(true);
    }

    // After a theme swap: start receiving once the old window has let go of the port.
    internal void StartReceivingSoon() => BeginInvoke(async () => await StartAsync());

    private void Restart(bool rebuildSource = false)
    {
        if (_quitting) return;
        RestartRequested = true;
        RebuildRequested = rebuildSource;
        ResumeReceivingAfterRestart = TailscaleMode && _server is not null;
        _quitting = true;
        Close();
    }

    internal void RequestActivation() => Ui(OpenWindow);
    internal void CheckOnLaunch() => BeginInvoke(async () => await CheckForUpdateAsync(interactive: false));

    internal static (bool HiddenToTray, bool MinimizedToTaskbar) ResolveStartupVisibility(
        string root, bool preview, bool demo, bool rebuilt)
    {
        if (preview || demo || rebuilt || !File.Exists(Path.Combine(root, "tour-done"))) return (false, false);
        var startMinimized = !File.Exists(Path.Combine(root, StartMinimizedOffFile));
        if (!startMinimized) return (false, false);
        var closeToTray = !File.Exists(Path.Combine(root, "close-to-tray-off"));
        return closeToTray ? (true, false) : (false, true);
    }

    protected override bool ShowWithoutActivation => _startMinimizedToTaskbar || base.ShowWithoutActivation;

    protected override void SetVisibleCore(bool value)
    {
        if (_startHidden && value)
        {
            _startHidden = false;
            base.SetVisibleCore(false);
            if (_startReceivingOnHiddenLaunch)
            {
                _startReceivingOnHiddenLaunch = false;
                if (!IsHandleCreated) CreateHandle();
                BeginInvoke(async () => await StartAsync());
            }
            var noticeFile = Path.Combine(_bank.Root, "start-minimized-notice-shown");
            if (!File.Exists(noticeFile))
            {
                _tray.ShowBalloonTip(6000, "EasyClipboard is running in the tray",
                    "Double-click the tray icon to open it, or turn off Start minimized in Settings.", ToolTipIcon.Info);
                try { LocalFiles.Write(noticeFile, []); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
            return;
        }
        base.SetVisibleCore(value);
    }

    private void OpenWindow()
    {
        if (_quitting) return;
        _startHidden = false;
        _startMinimizedToTaskbar = false;
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        // Windows may refuse focus to a background launch; a TopMost blip still raises the window.
        TopMost = true;
        TopMost = false;
        Activate();

    }

    private void ShowSettings()
    {
        using var dialog = new Form
        {
            Text = "Settings", ClientSize = Px(600, 825), StartPosition = FormStartPosition.CenterParent, AutoScaleMode = AutoScaleMode.Dpi,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, BackColor = Canvas, Font = Font
        };
        CloseOnEscape(dialog);
        using var bold = new Font(Font, FontStyle.Bold);
        var options = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = Pad(18), ColumnCount = 1 };

        var fetch = new PillSwitch { Checked = _fetchAllowed, AccessibleName = "Let iPhone get this PC's clipboard" };
        fetch.CheckedChanged += (_, _) =>
        {
            if (fetch.Checked == _fetchAllowed) return;
            if (!SaveFlag("fetch-disabled", on: !fetch.Checked)) { fetch.Checked = _fetchAllowed; return; }
            _fetchAllowed = fetch.Checked;
            _allowFetch.Checked = _fetchAllowed && (_server is not null || _demoReceiving);
        };

        var limitsText = Line(LimitsSummary());
        string LimitsSummary() => $"Up to {_bank.Preferences.MaxItems} items, {_bank.Preferences.RetentionDays} days, {_bank.Preferences.MaxMegabytes} MB. The oldest are deleted first.";
        var storage = SettingsButton("Edit limits");
        storage.Enabled = _bank.Ready.IsCompletedSuccessfully;
        storage.Click += (_, _) => { ConfigureStorage(dialog); limitsText.Text = LimitsSummary(); };

        var tray = new PillSwitch { Checked = _closeToTray, AccessibleName = "Close to tray", Enabled = !_demo };
        tray.CheckedChanged += (_, _) =>
        {
            if (tray.Checked == _closeToTray) return;
            if (!SaveFlag("close-to-tray-off", on: !tray.Checked)) { tray.Checked = _closeToTray; return; }
            _closeToTray = tray.Checked;
            if (_server is null && !_starting) ShowStoppedSetup(); // its last line mentions the tray
        };
        var startMinimized = new PillSwitch { Checked = _startMinimized, AccessibleName = "Start minimized", Enabled = !_preview && !_demo };
        startMinimized.CheckedChanged += (_, _) =>
        {
            if (startMinimized.Checked == _startMinimized) return;
            if (!SaveFlag(StartMinimizedOffFile, on: !startMinimized.Checked)) { startMinimized.Checked = _startMinimized; return; }
            _startMinimized = startMinimized.Checked;
        };
        var startup = new PillSwitch { Checked = !_preview && StartsWithWindows, AccessibleName = "Start with Windows", Enabled = !_preview && !_demo };
        startup.CheckedChanged += (_, _) =>
        {
            if (startup.Checked == StartsWithWindows) return;
            try { SetStartWithWindows(startup.Checked); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Alert(dialog, "Couldn't change the Windows startup setting. Fix: Win+R → shell:startup → make sure the folder isn't read-only", "Settings");
            }
            startup.Checked = StartsWithWindows;
        };

        var version = Application.ProductVersion.Split('+')[0];
        var updateResult = Line($"Version {version}");
        var updates = SettingsButton("Check now");
        updates.Enabled = !_demo;
        updates.Click += async (_, _) =>
        {
            updates.Enabled = false;
            updateResult.Text = $"Version {version}. Checking…";
            await CheckForUpdateAsync(interactive: true, dialog, message => updateResult.Text = $"Version {version}. {message}");
            if (!dialog.IsDisposed) updates.Enabled = true;
        };

        // A lock icon instead of a big button: most people never need this.
        var developer = IconButton(_developerUnlocked ? "Lock developer mode" : "Unlock developer mode");
        developer.Enabled = _server is null && !_demoReceiving && !_starting && _stopRequests == 0;
        SetIcon(developer, CreateLockIcon(LogicalToDeviceUnits(22), locked: !_developerUnlocked, developer.Enabled ? TextColor : DisabledText));
        _tips.SetToolTip(developer, developer.AccessibleName);
        developer.Click += (_, _) =>
        {
            if (!_developerUnlocked && !PromptForDeveloperPassword(dialog)) return;
            if (_developerUnlocked)
            {
                try { File.Delete(_rememberDeveloperPath); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    Alert(dialog, "Could not clear the remembered developer setting.", "Settings");
                    return;
                }
            }
            _developerUnlocked = !_developerUnlocked;
            _mode.SelectedIndex = 3;
            _mode.Visible = _developerUnlocked;
            UpdateReceiverControls();
            dialog.Close();
        };

        var links = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, Anchor = AnchorStyles.Right };
        foreach (var (text, url) in new[] { ("Setup guide", "https://github.com/MinhHoag/EasyClipboard/blob/main/docs/install.md"), ("GitHub repo", "https://github.com/MinhHoag/EasyClipboard"), ("Latest release", "https://github.com/MinhHoag/EasyClipboard/releases/latest") })
            links.Controls.Add(Link(text, () =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
                catch (System.ComponentModel.Win32Exception) { Alert(dialog, $"Couldn't open {url}", "Settings"); }
            }));
        var tour = Link("Take the tour", () => { dialog.Close(); BeginInvoke(() => _startTour?.Invoke()); });

        // Order: what people change most, then upkeep, the rarely used developer switch, then credits and help.
        AddSettingRow("iPhone", (Toggle("Let iPhone get this PC's clipboard", "ECReceive can copy what's on this PC while receiving. Only your paired iPhone can."), fetch));
        AddSettingRow("Storage limit", (limitsText, storage));
        AddSettingRow("Windows",
            (Toggle("Close to tray", "Closing the window keeps it running in the tray."), tray),
            (Toggle("Start minimized", "Starts in the tray instead of opening the window (or minimized if Close to tray is off)."), startMinimized),
            (Toggle("Start with Windows", "Opens and starts receiving when you sign in."), startup));
        AddSettingRow("Updates", (updateResult, updates));
        AddSettingRow("Developer mode", (Line("Advanced connection options. Stop receiving first."), developer));
        AddSettingRow("About", (Line("Made by MinhHoag"), links), (Line("New here? See the main parts of EasyClipboard."), tour));
        var desiredHeight = dialog.ClientSize.Height;
        var maxHeight = Screen.FromControl(this).WorkingArea.Height - LogicalToDeviceUnits(64);
        if (maxHeight > 0 && desiredHeight > maxHeight)
        {
            dialog.ClientSize = new Size(dialog.ClientSize.Width + SystemInformation.VerticalScrollBarWidth, maxHeight);
            dialog.AutoScroll = true;
            options.Dock = DockStyle.Top;
            options.Height = desiredHeight;
        }
        dialog.Controls.Add(options);
        dialog.ShowDialog(this);

        RoundedPane SettingsSection(string title, Control contents) => new(contents)
        {
            Caption = title, AccessibleName = title, AccessibleRole = AccessibleRole.Grouping,
            Padding = Pad(15, 24, 15, 12)
        };

        LinkLabel Link(string text, Action open)
        {
            var link = new LinkLabel { Text = text, AutoSize = true, Margin = Pad(12, 0, 0, 0) };
            link.LinkColor = link.ActiveLinkColor = link.VisitedLinkColor = Program.LightTheme ? Color.FromArgb(0, 95, 184) : Color.FromArgb(120, 180, 255);
            link.LinkClicked += (_, _) => open();
            return link;
        }

        bool SaveFlag(string name, bool on)
        {
            var file = Path.Combine(_bank.Root, name);
            try { if (on) LocalFiles.Write(file, []); else File.Delete(file); return true; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Alert(dialog, "Couldn't save that setting. " + FolderFix, "Settings");
                return false;
            }
        }

        void AddSettingRow(string title, params (Control Text, Control Action)[] lines)
        {
            // Each line's share of the height follows its text, so a three-line switch isn't clipped and one-liners stay compact.
            float LineHeight(Control text) => Math.Max(text.GetPreferredSize(Px(350, 0)).Height, Font.Height * 2);
            options.RowStyles.Add(new RowStyle(SizeType.Percent, lines.Sum(line => LineHeight(line.Text)) + Font.Height * 2));
            var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = lines.Length, BackColor = AppearanceSurface };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (var index = 0; index < lines.Length; index++)
            {
                row.RowStyles.Add(new RowStyle(SizeType.Percent, LineHeight(lines[index].Text)));
                lines[index].Action.Anchor = AnchorStyles.Right;
                lines[index].Action.Margin = Pad(12, 0, 0, 0);
                row.Controls.Add(lines[index].Text, 0, index);
                row.Controls.Add(lines[index].Action, 1, index);
            }
            options.Controls.Add(SettingsSection(title, row), 0, options.Controls.Count);
        }

        Label Line(string text) => new() { AutoSize = true, Text = text, MaximumSize = Px(350, 0), Margin = Padding.Empty, Anchor = AnchorStyles.Left };

        // A switch's name in bold, then a dimmer line on what it does.
        Control Toggle(string name, string help)
        {
            var heading = Line(name);
            heading.Font = bold;
            var line = Line(help);
            line.ForeColor = DisabledText;
            var stack = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty, Anchor = AnchorStyles.Left };
            stack.Controls.AddRange([heading, line]);
            return stack;
        }
    }

    // Tour step: which value goes into which iPhone Shortcut field, each with a Copy button.
    private Control ShortcutValues()
    {
        var baseUrl = ReceiverBaseUrl();
        var token = PairingKey;
        (string Shortcut, string Field, string Shown, string? Copy)[] rows =
              [("ECSend", "SendURL", baseUrl is null ? "Pick a network first" : baseUrl + ReceiverServer.SendPath, baseUrl is null ? null : baseUrl + ReceiverServer.SendPath),
               ("ECReceive", "ReceiveURL", baseUrl is null ? "Pick a network first" : baseUrl + ReceiverServer.ReceivePath, baseUrl is null ? null : baseUrl + ReceiverServer.ReceivePath),
               ("Both", "Auth Key", $"Bearer {token[..4]}…{token[^4..]}", $"Bearer {token}")]; // key masked on screen; Copy gets all of it
        var table = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Margin = Padding.Empty };
        var muted = Program.LightTheme ? Color.FromArgb(105, 105, 105) : Color.FromArgb(150, 150, 150);
        var bold = new Font(Font, FontStyle.Bold);
        var mono = new Font("Consolas", Font.Size * 0.95f);
        table.Disposed += (_, _) => { bold.Dispose(); mono.Dispose(); };
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            var name = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Pad(0, 4, 14, 4) };
            name.Controls.Add(new Label { Text = row.Shortcut, Font = bold, AutoSize = true, Margin = Padding.Empty });
            name.Controls.Add(new Label { Text = row.Field, ForeColor = muted, AutoSize = true, Margin = Padding.Empty });
            var value = new Label { Text = row.Shown, Font = mono, AutoSize = true, Anchor = AnchorStyles.Left, Margin = Pad(0, 4, 10, 4) };
            var copy = Button("Copy");
            copy.Anchor = AnchorStyles.Right;
            copy.Visible = row.Copy is not null; // nothing to copy in the demo or before a network is picked
            copy.AccessibleName = $"Copy {row.Shortcut} {row.Field}";
            copy.Click += (_, _) =>
            {
                try { Clipboard.SetText(row.Copy!); copy.Text = "Copied"; }
                catch (System.Runtime.InteropServices.ExternalException) { copy.Text = "Try again"; }
            };
            // Fixed cells: a hidden Copy button must not let the next row slide into its place.
            table.Controls.Add(name, 0, index);
            table.Controls.Add(value, 1, index);
            table.Controls.Add(copy, 2, index);
        }
        return table;
    }

    // A drawn circle (not a "●" glyph, which sits low in its line), centered on the status text.
    private sealed class StatusDot : Control
    {
        public StatusDot()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Size = LogicalToDeviceUnits(new Size(14, 20));
            TabStop = false;
        }

        protected override void OnForeColorChanged(EventArgs e) { Invalidate(); base.OnForeColorChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var diameter = LogicalToDeviceUnits(10);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(ForeColor);
            e.Graphics.FillEllipse(brush, (Width - diameter) / 2f, (Height - diameter) / 2f + 1, diameter, diameter);
        }
    }

    private static Color StartColor => Program.LightTheme ? Color.FromArgb(38, 140, 64) : Color.FromArgb(92, 196, 108);
    private static Color PauseColor => Program.LightTheme ? Color.FromArgb(151, 101, 8) : Color.FromArgb(232, 186, 64);
    private static Color StopColor => Program.LightTheme ? Color.FromArgb(196, 58, 52) : Color.FromArgb(230, 92, 86);

    private static Button IconButton(string name, Bitmap? image = null)
    {
        var button = Button("", iconOnly: true);
        button.AutoSize = false;
        button.MinimumSize = Size.Empty;
        button.Size = UiScale.Px(36, 36);
        button.Anchor = AnchorStyles.Right;
        button.AccessibleName = name;
        button.Margin = UiScale.Pad(4, 0, 0, 0);
        if (image is not null) SetIcon(button, image);
        return button;
    }

    private static void SetIcon(Button button, Bitmap image)
    {
        var old = button.Image;
        button.Image = image;
        old?.Dispose();
    }

    // Solid media shapes: p = play, z = pause, s = stop.
    private Bitmap CreateReceiverIcon(char kind, Color color)
    {
        var size = LogicalToDeviceUnits(22);
        var bitmap = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(color);
        float s = size;
        if (kind == 'p') graphics.FillPolygon(brush, [new PointF(s * .24f, s * .12f), new PointF(s * .88f, s * .5f), new PointF(s * .24f, s * .88f)]);
        else if (kind == 'z') { graphics.FillRectangle(brush, s * .2f, s * .14f, s * .2f, s * .72f); graphics.FillRectangle(brush, s * .6f, s * .14f, s * .2f, s * .72f); }
        else
        {
            using var square = new System.Drawing.Drawing2D.GraphicsPath();
            square.AddRoundedRectangle(Rectangle.Round(new RectangleF(s * .16f, s * .16f, s * .68f, s * .68f)), new Size(size / 6, size / 6));
            graphics.FillPath(brush, square);
        }
        return bitmap;
    }

    private static Bitmap CreateCalendarIcon(int size)
    {
        var bitmap = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(TextColor);
        float s = size;
        using var page = new System.Drawing.Drawing2D.GraphicsPath();
        page.AddRoundedRectangle(Rectangle.Round(new RectangleF(s * .1f, s * .16f, s * .8f, s * .76f)), new Size(size / 5, size / 5));
        page.AddRectangle(new RectangleF(s * .2f, s * .42f, s * .6f, s * .4f)); // cut-out day area
        graphics.FillPath(brush, page);
        graphics.FillRectangle(brush, s * .26f, s * .06f, s * .12f, s * .2f);
        graphics.FillRectangle(brush, s * .62f, s * .06f, s * .12f, s * .2f);
        graphics.FillRectangle(brush, s * .28f, s * .5f, s * .14f, s * .12f);
        return bitmap;
    }

    private static Bitmap CreateHomeIcon(int size)
    {
        var bitmap = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float s = size;
        using var house = new System.Drawing.Drawing2D.GraphicsPath { FillMode = System.Drawing.Drawing2D.FillMode.Alternate };
        house.AddPolygon([new PointF(s * .5f, s * .08f), new PointF(s * .96f, s * .48f), new PointF(s * .84f, s * .48f), new PointF(s * .84f, s * .9f),
            new PointF(s * .16f, s * .9f), new PointF(s * .16f, s * .48f), new PointF(s * .04f, s * .48f)]);
        house.AddRectangle(new RectangleF(s * .41f, s * .6f, s * .18f, s * .3f)); // door cut-out
        using var brush = new SolidBrush(TextColor);
        graphics.FillPath(brush, house);
        return bitmap;
    }

    // Paint palette with four paint holes, traced from a 24-unit SVG icon.
    private static Bitmap CreatePaletteIcon(int size)
    {
        var bitmap = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        graphics.ScaleTransform(size / 24f, size / 24f);
        using var palette = new System.Drawing.Drawing2D.GraphicsPath { FillMode = System.Drawing.Drawing2D.FillMode.Alternate };
        PointF P(float x, float y) => new(x, y);
        palette.AddBezier(P(12, 2), P(6.49f, 2), P(2, 6.49f), P(2, 12));
        palette.AddBezier(P(2, 12), P(2, 17.51f), P(6.49f, 22), P(12, 22));
        palette.AddBezier(P(12, 22), P(13.38f, 22), P(14.5f, 20.88f), P(14.5f, 19.5f)); // thumb notch
        palette.AddBezier(P(14.5f, 19.5f), P(14.5f, 18.89f), P(14.27f, 18.3f), P(13.86f, 17.83f));
        palette.AddBezier(P(13.86f, 17.83f), P(13.78f, 17.73f), P(13.73f, 17.62f), P(13.73f, 17.5f));
        palette.AddBezier(P(13.73f, 17.5f), P(13.73f, 17.22f), P(13.95f, 17), P(14.23f, 17));
        palette.AddLine(P(14.23f, 17), P(16, 17));
        palette.AddBezier(P(16, 17), P(19.31f, 17), P(22, 14.31f), P(22, 11));
        palette.AddBezier(P(22, 11), P(22, 6.04f), P(17.51f, 2), P(12, 2));
        palette.CloseFigure();
        foreach (var (x, y) in new[] { (6.5f, 11.5f), (9.5f, 7.5f), (14.5f, 7.5f), (17.5f, 11.5f) })
            palette.AddEllipse(x - 2f, y - 2f, 4, 4);
        using var brush = new SolidBrush(TextColor);
        graphics.FillPath(brush, palette);
        return bitmap;
    }

    // Padlock traced from the user's two 24-unit SVG icons: a closed shackle, or one swung open with a rounded end.
    private static Bitmap CreateLockIcon(int size, bool locked, Color color)
    {
        var bitmap = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        graphics.ScaleTransform(size / 24f, size / 24f);
        using var brush = new SolidBrush(color);
        using var shackle = new System.Drawing.Drawing2D.GraphicsPath();
        if (locked)
        {
            shackle.AddArc(6.5f, 2.5f, 11, 11, 180, 180); // outer edge, radius 5.5 around (12, 8)
            shackle.AddLine(17.5f, 8, 17.5f, 10);
            shackle.AddLine(14.5f, 10, 14.5f, 8);
            shackle.AddArc(9.5f, 5.5f, 5, 5, 0, -180); // inner edge, radius 2.5
            shackle.AddLine(9.5f, 8, 9.5f, 10);
            shackle.AddLine(6.5f, 10, 6.5f, 8);
        }
        else
        {
            shackle.AddLine(17.5f, 10, 17.5f, 8);
            shackle.AddArc(6.5f, 2.5f, 11, 11, 0, -166.9f); // outer edge, ending at (6.64, 6.75)
            shackle.AddArc(9.5f, 5.5f, 5, 5, -167.3f, 167.3f); // inner edge, from (9.56, 7.45) back to (14.5, 8)
            shackle.AddLine(14.5f, 8, 14.5f, 10);
            graphics.FillEllipse(brush, 8.1f - 1.5f, 7.1f - 1.5f, 3, 3); // the open end's round cap
        }
        shackle.CloseFigure();
        graphics.FillPath(brush, shackle);
        using var body = new System.Drawing.Drawing2D.GraphicsPath();
        body.AddRoundedRectangle(new RectangleF(4, 10, 16, 10.5f), new SizeF(4, 4)); // corner radius 2, as in the SVG
        graphics.FillPath(brush, body);
        return bitmap;
    }

    // Preview tile for one edge style on the Customize page.
    // Theme choice drawn as a small EasyClipboard window in that theme; System is half dark, half light.
    private abstract class ChoiceTile : Control
    {
        protected bool _selected;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Selected
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                Invalidate();
                if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
            }
        }
        protected override AccessibleObject CreateAccessibilityInstance() => new ChoiceAccessibility(this);
        private sealed class ChoiceAccessibility(ChoiceTile owner) : ControlAccessibleObject(owner)
        {
            public override AccessibleStates State => base.State | (owner.Selected ? AccessibleStates.Checked : AccessibleStates.None);
            public override string DefaultAction => "Select";
            public override void DoDefaultAction() => owner.OnClick(EventArgs.Empty);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (Parent is null || keyData is not (Keys.Left or Keys.Right or Keys.Up or Keys.Down)) return base.ProcessCmdKey(ref msg, keyData);
            var group = Parent.Controls.OfType<ChoiceTile>().Where(x => x.GetType() == GetType() && x.CanSelect).ToList();
            if (group.Count == 0) return false;
            var next = group[(group.IndexOf(this) + group.Count + (keyData is Keys.Left or Keys.Up ? -1 : 1)) % group.Count];
            next.Focus();
            next.OnClick(EventArgs.Empty);
            return true;
        }
    }

    private sealed class ThemeTile : ChoiceTile
    {
        private readonly string _theme;

        public ThemeTile(string theme)
        {
            _theme = theme;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            Size = LogicalToDeviceUnits(new Size(158, 126)); // same as the Edges tiles
            Margin = UiScale.Pad(0, 0, 12, 12);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleName = theme;
            AccessibleRole = AccessibleRole.RadioButton;
        }

        private void DrawWindow(Graphics graphics, Rectangle area, bool light)
        {
            var canvas = light ? Color.FromArgb(226, 226, 226) : Color.FromArgb(29, 29, 29);
            var surface = light ? Color.White : Color.Black;
            var ink = light ? Color.FromArgb(25, 25, 25) : Color.White;
            var dim = light ? Color.FromArgb(185, 185, 185) : Color.FromArgb(75, 75, 75);
            var accent = light ? Color.FromArgb(0, 95, 184) : Color.FromArgb(30, 58, 110);
            int U(int value) => LogicalToDeviceUnits(value);
            using (var brush = new SolidBrush(canvas)) graphics.FillRectangle(brush, area);
            using (var brush = new SolidBrush(ink)) graphics.FillRectangle(brush, area.X + U(10), area.Y + U(9), U(10), U(10)); // app icon
            using (var brush = new SolidBrush(dim)) graphics.FillRectangle(brush, area.X + U(24), area.Y + U(11), U(30), U(6)); // title
            using (var brush = new SolidBrush(accent)) graphics.FillRectangle(brush, area.Right - U(40), area.Y + U(9), U(30), U(10)); // setup button
            // The Home tab: its tab bump, the history list on the left and the preview on the right.
            using var panelBrush = new SolidBrush(surface);
            graphics.FillRectangle(panelBrush, area.X + U(10), area.Y + U(24), U(16), U(6)); // Home tab
            var top = area.Y + U(30);
            var split = area.X + area.Width * 45 / 100;
            var history = Rectangle.FromLTRB(area.X + U(10), top, split - U(2), area.Bottom - U(8));
            var preview = Rectangle.FromLTRB(split + U(2), top, area.Right - U(10), area.Bottom - U(8));
            graphics.FillRectangle(panelBrush, history);
            graphics.FillRectangle(panelBrush, preview);
            using var line = new SolidBrush(dim);
            for (var row = 0; row < 4; row++) // history rows: time, then text
            {
                var y = history.Y + U(6) + row * U(9);
                if (y + U(4) > history.Bottom - U(3)) break;
                graphics.FillRectangle(line, history.X + U(5), y, U(9), U(4));
                graphics.FillRectangle(line, history.X + U(17), y, history.Width - U(23), U(4));
            }
            var picture = Rectangle.Inflate(preview, -U(8), -U(7));
            using (var sky = new SolidBrush(light ? Color.FromArgb(150, 200, 240) : Color.FromArgb(60, 90, 130))) graphics.FillRectangle(sky, picture);
            using (var hill = new SolidBrush(light ? Color.FromArgb(70, 100, 120) : Color.FromArgb(35, 50, 65)))
                graphics.FillPolygon(hill, [new Point(picture.X, picture.Bottom), new Point(picture.X + picture.Width / 3, picture.Y + picture.Height / 2),
                    new Point(picture.X + picture.Width * 2 / 3, picture.Bottom - picture.Height / 4), new Point(picture.Right, picture.Y + picture.Height / 3), new Point(picture.Right, picture.Bottom)]);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(Parent?.BackColor ?? CalendarView.Page);
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var label = Font.Height + LogicalToDeviceUnits(10);
            var frame = new Rectangle(1, 1, Width - 3, Height - label - 2);
            using var path = new System.Drawing.Drawing2D.GraphicsPath();
            path.AddRoundedRectangle(frame, new Size(LogicalToDeviceUnits(16), LogicalToDeviceUnits(16)));
            graphics.SetClip(path);
            if (_theme == "System")
            {
                DrawWindow(graphics, frame, light: false);
                graphics.SetClip(Rectangle.FromLTRB(frame.X + frame.Width / 2, frame.Y, frame.Right, frame.Bottom), System.Drawing.Drawing2D.CombineMode.Intersect);
                DrawWindow(graphics, frame, light: true);
            }
            else DrawWindow(graphics, frame, light: _theme == "Light");
            graphics.ResetClip();
            using var outline = new Pen(_selected ? TextColor : Program.LightTheme ? Color.FromArgb(205, 205, 205) : Color.FromArgb(60, 60, 60), _selected ? 2 : 1);
            graphics.DrawPath(outline, path);
            TextRenderer.DrawText(graphics, _theme, Font, new Rectangle(0, Height - label, Width, label), TextColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(frame, -3, -3));
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode is Keys.Enter or Keys.Space) OnClick(EventArgs.Empty);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    private sealed class AppIconTile : ChoiceTile
    {
        private readonly string _mode;
        private Bitmap _dark;
        private Bitmap _light;

        public void SetPreviews(Bitmap dark, Bitmap light)
        {
            var (oldDark, oldLight) = (_dark, _light);
            (_dark, _light) = (dark, light);
            oldDark.Dispose();
            oldLight.Dispose();
            Invalidate();
        }

        public AppIconTile(string mode, Bitmap dark, Bitmap light)
        {
            _mode = mode;
            _dark = dark;
            _light = light;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            Size = LogicalToDeviceUnits(new Size(158, 126));
            Margin = UiScale.Pad(0, 0, 12, 12);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleName = mode;
            AccessibleRole = AccessibleRole.RadioButton;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(Parent?.BackColor ?? CalendarView.Page);
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            var label = Font.Height + LogicalToDeviceUnits(10);
            var frame = new Rectangle(1, 1, Width - 3, Height - label - 2);
            using var path = new System.Drawing.Drawing2D.GraphicsPath();
            path.AddRoundedRectangle(frame, new Size(LogicalToDeviceUnits(16), LogicalToDeviceUnits(16)));
            using (var canvas = new SolidBrush(Canvas)) graphics.FillPath(canvas, path);
            var iconSize = LogicalToDeviceUnits(48);
            var iconRect = new Rectangle(frame.X + (frame.Width - iconSize) / 2, frame.Y + (frame.Height - iconSize) / 2, iconSize, iconSize);
            graphics.SetClip(path);
            if (_mode == "Match theme")
            {
                graphics.DrawImage(_dark, iconRect);
                graphics.SetClip(Rectangle.FromLTRB(frame.X + frame.Width / 2, frame.Y, frame.Right, frame.Bottom), System.Drawing.Drawing2D.CombineMode.Intersect);
                graphics.DrawImage(_light, iconRect);
            }
            else graphics.DrawImage(_mode == "Light" ? _light : _dark, iconRect);
            graphics.ResetClip();
            using var outline = new Pen(_selected ? TextColor : Program.LightTheme ? Color.FromArgb(205, 205, 205) : Color.FromArgb(60, 60, 60), _selected ? 2 : 1);
            graphics.DrawPath(outline, path);
            TextRenderer.DrawText(graphics, _mode, Font, new Rectangle(0, Height - label, Width, label), TextColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(frame, -3, -3));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _dark.Dispose();
                _light.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode is Keys.Enter or Keys.Space) OnClick(EventArgs.Empty);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    private sealed class TrayIconTile : ChoiceTile
    {
        private readonly string _style;
        private Bitmap[] _previews;
        public string Style => _style;

        public TrayIconTile(string style, Bitmap[] previews)
        {
            _style = style;
            _previews = previews;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            Size = LogicalToDeviceUnits(new Size(158, 126));
            Margin = UiScale.Pad(0, 0, 12, 12);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleName = style;
            AccessibleRole = AccessibleRole.RadioButton;
        }

        public void SetPreviews(Bitmap[] previews)
        {
            var old = _previews;
            _previews = previews;
            foreach (var preview in old) preview.Dispose();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(Parent?.BackColor ?? CalendarView.Page);
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            var label = Font.Height + LogicalToDeviceUnits(10);
            var frame = new Rectangle(1, 1, Width - 3, Height - label - 2);
            using var path = new System.Drawing.Drawing2D.GraphicsPath();
            path.AddRoundedRectangle(frame, new Size(LogicalToDeviceUnits(16), LogicalToDeviceUnits(16)));
            using (var canvas = new SolidBrush(Canvas)) graphics.FillPath(canvas, path);
            // Mini Windows taskbar strip so white monochrome glyphs stay high-contrast in both themes.
            var strip = new Rectangle(frame.X + LogicalToDeviceUnits(8), frame.Y + LogicalToDeviceUnits(24),
                frame.Width - LogicalToDeviceUnits(16), LogicalToDeviceUnits(48));
            using (var stripPath = new System.Drawing.Drawing2D.GraphicsPath())
            {
                var r = LogicalToDeviceUnits(8);
                stripPath.AddRoundedRectangle(strip, new Size(r, r));
                using var stripFill = new SolidBrush(Program.LightTheme ? Color.FromArgb(245, 247, 250) : Color.FromArgb(20, 20, 20));
                graphics.FillPath(stripFill, stripPath);
                using var stripBorder = new Pen(Program.LightTheme ? Color.FromArgb(205, 205, 205) : Color.FromArgb(60, 60, 60), 1);
                graphics.DrawPath(stripBorder, stripPath);
            }
            if (_previews.Length > 0)
            {
                var size = LogicalToDeviceUnits(32);
                var gap = LogicalToDeviceUnits(12);
                var total = _previews.Length * size + (_previews.Length - 1) * gap;
                var startX = strip.X + (strip.Width - total) / 2;
                var y = strip.Y + (strip.Height - size) / 2;
                for (var i = 0; i < _previews.Length; i++)
                    graphics.DrawImage(_previews[i], startX + i * (size + gap), y, size, size);
            }
            using var outline = new Pen(_selected ? TextColor : Program.LightTheme ? Color.FromArgb(205, 205, 205) : Color.FromArgb(60, 60, 60), _selected ? 2 : 1);
            graphics.DrawPath(outline, path);
            TextRenderer.DrawText(graphics, _style, Font, new Rectangle(0, Height - label, Width, label), TextColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(frame, -3, -3));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                foreach (var preview in _previews) preview.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode is Keys.Enter or Keys.Space) OnClick(EventArgs.Empty);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    private sealed class EdgeTile : ChoiceTile
    {
        private readonly string _style;

        public EdgeTile(string style)
        {
            _style = style;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            Size = LogicalToDeviceUnits(new Size(158, 126)); // five fit across the default window, so no scrolling
            Margin = UiScale.Pad(0, 0, 12, 12);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleName = EdgeArt.Label(style);
            AccessibleRole = AccessibleRole.RadioButton;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(Parent?.BackColor ?? CalendarView.Page);
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var label = Font.Height + LogicalToDeviceUnits(10);
            var frame = new Rectangle(1, 1, Width - 3, Height - label - 2);
            using var path = new System.Drawing.Drawing2D.GraphicsPath();
            path.AddRoundedRectangle(frame, new Size(LogicalToDeviceUnits(16), LogicalToDeviceUnits(16)));
            using (var canvas = new SolidBrush(Canvas)) graphics.FillPath(canvas, path);
            var band = LogicalToDeviceUnits(11);
            var pad = LogicalToDeviceUnits(8);
            using (var inner = new SolidBrush(Surface)) graphics.FillRectangle(inner, frame.X + band + 4, frame.Y + pad, frame.Width - band * 2 - 8, frame.Height - pad - band - 6);
            graphics.SetClip(path);
            EdgeArt.Draw(graphics, Rectangle.Inflate(frame, -6, -6), new Padding(band, 0, band, band), _style); // inset so art never touches the outline
            graphics.ResetClip();
            using var outline = new Pen(_selected ? TextColor : Program.LightTheme ? Color.FromArgb(205, 205, 205) : Color.FromArgb(60, 60, 60), _selected ? 2 : 1);
            graphics.DrawPath(outline, path);
            TextRenderer.DrawText(graphics, EdgeArt.Label(_style), Font, new Rectangle(0, Height - label, Width, label), TextColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(frame, -3, -3));
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode is Keys.Enter or Keys.Space) OnClick(EventArgs.Empty);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    // One-line fix for a history folder Windows won't let us write to; the README will carry the full steps.
    private string FolderFix => $"Fix: %LOCALAPPDATA%\\{Path.GetFileName(_bank.Root)} → Properties → Security → Full control for your account";

    private static string StartupFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "EasyClipboard.lnk");
    private static string LegacyStartup => Path.ChangeExtension(StartupFile, ".cmd");
    private static bool StartsWithWindows => File.Exists(StartupFile) || File.Exists(LegacyStartup);

    private static void SetStartWithWindows(bool on)
    {
        if (on)
        {
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!)!;
                dynamic link = shell.CreateShortcut(StartupFile);
                link.TargetPath = Path.Combine(AppContext.BaseDirectory, "EasyClipboard.exe");
                link.WorkingDirectory = AppContext.BaseDirectory;
                link.Arguments = "--start-receiving";
                link.Save();
                if (!File.Exists(StartupFile)) throw new IOException("Windows could not save the shortcut.");
            }
            catch (System.Runtime.InteropServices.COMException error) { throw new IOException("Cannot create the startup shortcut.", error); }
        }
        else File.Delete(StartupFile);
        File.Delete(LegacyStartup);
    }

    // Esc closes a popup without saving anything it hasn't saved already.
    private static void CloseOnEscape(Form dialog)
    {
        dialog.HandleCreated += (_, _) =>
        {
            var dark = !Program.LightTheme && !SystemInformation.HighContrast ? 1 : 0;
            DwmSetWindowAttribute(dialog.Handle, 20, ref dark, sizeof(int));
        };
        dialog.KeyPreview = true;
        dialog.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { e.Handled = true; dialog.Close(); } };
    }

    // A yes/no question whose yes button says what it does. Cancel (or Esc) changes nothing.
    private bool Confirm(string heading, string text, string action, IWin32Window? owner = null, bool destructive = true) =>
        Confirm(heading, text, action, owner, destructive, offerDontAsk: false, out _);

    // A themed popup instead of TaskDialog, which stays bright white in dark mode. Cancel has focus and
    // answers Enter, so a stray keypress never deletes anything; the action button is red when it destroys.
    private bool Confirm(string heading, string text, string action, IWin32Window? owner, bool destructive, bool offerDontAsk, out bool dontAsk)
    {
        using var dialog = new Form
        {
            Text = Text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
            Font = Font, BackColor = Canvas, ForeColor = TextColor
        };
        dialog.AutoScaleMode = AutoScaleMode.Dpi;
        CloseOnEscape(dialog);
        using var bold = new Font(Font.FontFamily, Font.Size * 1.15f, FontStyle.Bold);
        var panel = new TableLayoutPanel { AutoSize = true, Padding = Pad(20, 18, 20, 14), ColumnCount = 1, BackColor = Canvas };
        panel.Controls.Add(new Label { Text = heading, Font = bold, AutoSize = true, MaximumSize = Px(420, 0), ForeColor = TextColor, Margin = Pad(0, 0, 0, 8) });
        panel.Controls.Add(new Label
        {
            Text = Snippet(text), AutoSize = true, MaximumSize = Px(420, 0), MinimumSize = Px(320, 0),
            ForeColor = DisabledText, UseMnemonic = false, Margin = Pad(0, 0, 0, 14)
        });
        var check = new ReadableCheckBox { Text = "Don't ask again", AutoSize = true, ForeColor = TextColor, Margin = Pad(0, 0, 0, 10) };
        if (offerDontAsk) panel.Controls.Add(check);
        var yes = SettingsButton(action);
        if (destructive) PaintButton(yes, Danger, Color.White); else PaintButton(yes, Accent, Color.White);
        yes.DialogResult = DialogResult.OK;
        var cancel = SettingsButton("Cancel");
        cancel.DialogResult = DialogResult.Cancel;
        var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, Margin = Padding.Empty, WrapContents = false, BackColor = Canvas };
        yes.Margin = Pad(0, 0, 8, 0);
        cancel.Margin = Padding.Empty;
        buttons.Controls.AddRange([yes, cancel]);
        panel.Controls.Add(buttons);
        dialog.Controls.Add(panel);
        dialog.AcceptButton = dialog.CancelButton = cancel;
        dialog.ActiveControl = cancel;
        var confirmed = dialog.ShowDialog(owner ?? this) == DialogResult.OK;
        dontAsk = confirmed && check.Checked;
        return confirmed;

        // Long clipboard snippets: a few lines are enough to recognise the item.
        static string Snippet(string value)
        {
            var lines = value.Replace("\r\n", "\n").Split('\n');
            var shown = string.Join(Environment.NewLine, lines.Take(6));
            if (shown.Length > 320) shown = shown[..320].TrimEnd();
            return shown.Length < value.Length || lines.Length > 6 ? shown + "\u2026" : shown;
        }
    }

    // Themed one-button alert instead of Windows MessageBox, which stays bright white in dark mode.
    private void Alert(IWin32Window? owner, string message, string title)
    {
        using var dialog = new Form
        {
            Text = title, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
            Font = Font, BackColor = Canvas, ForeColor = TextColor
        };
        dialog.AutoScaleMode = AutoScaleMode.Dpi;
        CloseOnEscape(dialog);
        var panel = new TableLayoutPanel { AutoSize = true, Padding = Pad(20, 18, 20, 14), ColumnCount = 1, BackColor = Canvas };
        panel.Controls.Add(new Label
        {
            Text = message, AutoSize = true, MaximumSize = Px(420, 0), MinimumSize = Px(300, 0),
            ForeColor = TextColor, UseMnemonic = false, Margin = Pad(0, 0, 0, 14)
        });
        var ok = SettingsButton("OK");
        ok.DialogResult = DialogResult.OK;
        ok.Anchor = AnchorStyles.Right;
        ok.Margin = Padding.Empty;
        panel.Controls.Add(ok);
        dialog.Controls.Add(panel);
        dialog.AcceptButton = dialog.CancelButton = ok;
        dialog.ActiveControl = ok;
        dialog.ShowDialog(owner ?? this);
    }

    private static Bitmap CreateChevronIcon(int size, bool left)
    {
        var bitmap = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float s = size;
        using var pen = new Pen(TextColor, s * .16f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round, LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
        float near = left ? s * .62f : s * .38f, far = left ? s * .34f : s * .66f;
        graphics.DrawLines(pen, [new PointF(near, s * .18f), new PointF(far, s * .5f), new PointF(near, s * .82f)]);
        return bitmap;
    }

    private static Bitmap CreateRefreshIcon(int size)
    {
        var bitmap = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float s = size;
        using var pen = new Pen(TextColor, s * .14f);
        graphics.DrawArc(pen, s * .16f, s * .16f, s * .68f, s * .68f, -60, 300);
        using var brush = new SolidBrush(TextColor);
        graphics.FillPolygon(brush, [new PointF(s * .6f, s * .02f), new PointF(s * .98f, s * .2f), new PointF(s * .62f, s * .4f)]);
        return bitmap;
    }

    private static Bitmap CreateSettingsIcon(int size)
    {
        var bitmap = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var shape = new System.Drawing.Drawing2D.GraphicsPath();
        var center = size / 2f;
        float[] radii = [.34f, .48f, .48f, .34f];
        var points = Enumerable.Range(0, 32).Select(index =>
        {
            var angle = (index - 1.5) * Math.PI / 16;
            var radius = size * radii[index % 4];
            return new PointF(center + radius * (float)Math.Cos(angle), center + radius * (float)Math.Sin(angle));
        }).ToArray();
        shape.AddPolygon(points);
        shape.AddEllipse(size * .29f, size * .29f, size * .42f, size * .42f);
        using var brush = new SolidBrush(TextColor);
        graphics.FillPath(brush, shape);
        return bitmap;
    }

    private bool PromptForDeveloperPassword(Form owner)
    {
        using var prompt = new Form
        {
            Text = "Unlock developer mode",
            ClientSize = Px(420, 178), StartPosition = FormStartPosition.CenterParent, AutoScaleMode = AutoScaleMode.Dpi,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, BackColor = Canvas, Font = Font
        };
        var fields = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = Pad(14), FlowDirection = FlowDirection.TopDown, WrapContents = false };
        var password = new TextBox { Width = Px(378), MaxLength = 256, UseSystemPasswordChar = true, AccessibleName = "Developer password" };
        StyleTextBox(password);
        fields.Controls.Add(new Label { Text = "Enter the developer password.", AutoSize = true });
        fields.Controls.Add(password);
        var remember = new CheckBox { Text = "Remember on this PC", AutoSize = true };
        fields.Controls.Add(remember);
        var action = SettingsButton("Unlock", primary: true);
        action.Click += (_, _) =>
        {
            if (password.Text != DeveloperModePassword)
            {
                Alert(prompt, "The developer password is incorrect.", prompt.Text);
                password.SelectAll();
                password.Focus();
                return;
            }
            if (remember.Checked)
            {
                try { LocalFiles.Write(_rememberDeveloperPath, []); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    Alert(prompt, "Could not remember developer mode. Uncheck the option to unlock just for this session.", prompt.Text);
                    return;
                }
            }
            prompt.DialogResult = DialogResult.OK;
        };
        fields.Controls.Add(action);
        prompt.AcceptButton = action;
        CloseOnEscape(prompt);
        prompt.Controls.Add(fields);
        return prompt.ShowDialog(owner) == DialogResult.OK;
    }

    // report shows results in place (Settings); without it an interactive check uses message boxes.
    private async Task CheckForUpdateAsync(bool interactive, Form? owner = null, Action<string>? report = null)
    {
        if (_quitting || _preview) return;
        if (_checkingUpdates)
        {
            report?.Invoke("Checking for updates. Try again in a moment.");
            return;
        }
        _checkingUpdates = true;
        void Say(string message)
        {
            if (report is not null) report(message);
            else if (interactive) Alert(owner ?? this, message, "Updates");
        }
        try
        {
            var sourceFile = Path.Combine(AppContext.BaseDirectory, "update-source.txt");
            var source = File.Exists(sourceFile) ? File.ReadAllText(sourceFile).Trim() : null;
            if (!Uri.TryCreate(source, UriKind.Absolute, out var feed) || feed.Scheme != Uri.UriSchemeHttps)
            {
                Say("This build can't check for updates. Download the latest release to update.");
                return;
            }
            // A github.com repo address reads its public Releases; anything else is a plain HTTPS folder.
            // No token is ever embedded, so a GitHub feed only works once the repo is public.
            Velopack.Sources.IUpdateSource updates = feed.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
                ? new Velopack.Sources.GithubSource(feed.AbsoluteUri.TrimEnd('/'), null, false, null)
                : new Velopack.Sources.SimpleWebSource(feed, null, 30);
            var manager = new Velopack.UpdateManager(updates, null, null);
            if (!manager.IsInstalled)
            {
                Say("Updates work in the installed app.");
                return;
            }
            var update = await manager.CheckForUpdatesAsync();
            if (_quitting || IsDisposed) return;
            _trayUpdate.Visible = false;
            if (update is null)
            {
                Say("You're up to date.");
                return;
            }
            if (!interactive && (!Visible || WindowState == FormWindowState.Minimized))
            {
                _trayUpdate.Text = $"Update to {update.TargetFullRelease.Version}...";
                _trayUpdate.Visible = true;
                _tray.ShowBalloonTip(6000, "EasyClipboard update available",
                    "Right-click the tray icon to review the update.", ToolTipIcon.Info);
                return;
            }
            if (!Confirm($"Update to version {update.TargetFullRelease.Version}?", "EasyClipboard downloads it, then restarts.", "Update and restart", owner, destructive: false))
            {
                Say($"Version {update.TargetFullRelease.Version} is available.");
                return;
            }
            if (!await DownloadUpdateWithProgressAsync(manager, update, owner)) return;
            if (_quitting || IsDisposed) return;
            await StopAsync();
            manager.ApplyUpdatesAndRestart(update);
        }
        catch (Exception)
        {
            if (!IsDisposed) Say("Couldn't check for updates. Try again later.");
        }
        finally { _checkingUpdates = false; }
    }

    // Themed modal-like progress popup shown while Velopack downloads an update package.
    private async Task<bool> DownloadUpdateWithProgressAsync(Velopack.UpdateManager manager, Velopack.UpdateInfo update, Form? owner)
    {
        var version = update.TargetFullRelease.Version;
        var parent = owner ?? this;
        var wasEnabled = parent.Enabled;
        var downloading = true;
        using var dialog = new Form
        {
            Text = Text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
            Font = Font, BackColor = Canvas, ForeColor = TextColor,
            Icon = _trayIcons.GetValueOrDefault(UseLightIcon ? "tray-light-active" : "tray-active") ?? Icon
        };
        dialog.AutoScaleMode = AutoScaleMode.Dpi;
        dialog.HandleCreated += (_, _) =>
        {
            var titleBar = Program.LightTheme ? 0 : 1; // DWMWA_USE_IMMERSIVE_DARK_MODE
            DwmSetWindowAttribute(dialog.Handle, 20, ref titleBar, sizeof(int));
        };
        dialog.FormClosing += (_, e) =>
        {
            if (downloading && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
        };

        using var bold = new Font(Font.FontFamily, Font.Size * 1.15f, FontStyle.Bold);
        using var smallFont = new Font(Font.FontFamily, Font.Size * 0.9f);
        var panel = new TableLayoutPanel { AutoSize = true, Padding = Pad(20, 18, 20, 18), ColumnCount = 1, BackColor = Canvas };
        var heading = new Label { Text = $"Downloading version {version}...", Font = bold, AutoSize = true, MaximumSize = Px(380, 0), ForeColor = TextColor, Margin = Pad(0, 0, 0, 6) };
        var copy = new Label { Text = "EasyClipboard will restart when ready.", AutoSize = true, MaximumSize = Px(380, 0), MinimumSize = Px(340, 0), ForeColor = DisabledText, Margin = Pad(0, 0, 0, 14) };
        var bar = new UpdateProgressBar(
            Program.LightTheme ? Color.FromArgb(0xD0, 0xD0, 0xD0) : Color.FromArgb(0x2D, 0x2D, 0x2D),
            Program.LightTheme ? Color.FromArgb(0x00, 0x5F, 0xB8) : Color.FromArgb(0x3B, 0x82, 0xF6))
        {
            Size = Px(360, 8),
            Margin = Pad(0, 0, 0, 6)
        };
        var meta = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty, BackColor = Canvas };
        meta.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        meta.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var phase = new Label { Text = "Downloading update package", Font = smallFont, AutoSize = true, ForeColor = DisabledText, Margin = Padding.Empty };
        var pct = new Label { Text = "0%", Font = smallFont, AutoSize = true, ForeColor = DisabledText, Margin = Padding.Empty, Anchor = AnchorStyles.Right };
        meta.Controls.Add(phase, 0, 0);
        meta.Controls.Add(pct, 1, 0);

        panel.Controls.AddRange([heading, copy, bar, meta]);
        dialog.Controls.Add(panel);

        void ReportProgress(int value)
        {
            var clamped = Math.Clamp(value, 0, 100);
            if (dialog.IsDisposed || !dialog.IsHandleCreated) return;
            dialog.BeginInvoke(() =>
            {
                if (dialog.IsDisposed) return;
                bar.Percent = clamped;
                pct.Text = $"{clamped}%";
                if (clamped >= 100)
                {
                    heading.Text = "Restarting EasyClipboard...";
                    copy.Text = $"Applying version {version} now.";
                    phase.Text = "Ready to restart";
                }
            });
        }

        parent.Enabled = false;
        dialog.Show(parent);
        dialog.Update();
        try
        {
            await manager.DownloadUpdatesAsync(update, ReportProgress);
            if (_quitting || IsDisposed) return false;
            bar.Percent = 100;
            pct.Text = "100%";
            heading.Text = "Restarting EasyClipboard...";
            copy.Text = $"Applying version {version} now.";
            phase.Text = "Ready to restart";
            dialog.Refresh();
            return true;
        }
        finally
        {
            downloading = false;
            if (!dialog.IsDisposed) dialog.Close();
            if (!parent.IsDisposed) parent.Enabled = wasEnabled;
        }
    }

    private sealed class UpdateProgressBar : Control
    {
        private readonly Color _trackColor;
        private readonly Color _fillColor;
        private int _percent;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public int Percent
        {
            get => _percent;
            set
            {
                var clamped = Math.Clamp(value, 0, 100);
                if (_percent == clamped) return;
                _percent = clamped;
                Invalidate();
            }
        }

        public UpdateProgressBar(Color trackColor, Color fillColor)
        {
            _trackColor = trackColor;
            _fillColor = fillColor;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var rect = new RectangleF(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            var r = Math.Min(rect.Height, rect.Width);
            using var trackPath = new System.Drawing.Drawing2D.GraphicsPath();
            trackPath.AddRoundedRectangle(rect, new SizeF(r, r));
            using var trackBrush = new SolidBrush(_trackColor);
            e.Graphics.FillPath(trackBrush, trackPath);

            if (_percent <= 0) return;
            var fillWidth = rect.Width * (_percent / 100f);
            if (fillWidth < 1f) return;
            var fillRect = new RectangleF(0, 0, fillWidth, rect.Height);
            var fr = Math.Min(fillRect.Height, fillRect.Width);
            using var fillPath = new System.Drawing.Drawing2D.GraphicsPath();
            fillPath.AddRoundedRectangle(fillRect, new SizeF(fr, fr));
            using var fillBrush = new SolidBrush(_fillColor);
            e.Graphics.FillPath(fillBrush, fillPath);
        }
    }

    private async Task StartAsync()
    {
        if (_demo)
        {
            _demoReceiving = true;
            _allowFetch.Checked = _fetchAllowed;
            ShowStoppedSetup();
            UpdateReceiverControls();
            return;
        }
        try { await _bank.Ready; }
        catch (Exception) { if (!_quitting) _status.Text = "Cannot open history. " + FolderFix; return; }
        if (_starting || _stopRequests > 0 || _quitting || _server is not null) return;
        if (TailscaleMode)
        {
            RefreshInterfaces();
            _wantTailscale = true;
            if (_interfaces.SelectedItem is null) { ScheduleRetry(); return; }
        }
        _starting = true;
        _allowFetch.Checked = false;
        UpdateReceiverControls();
        await _receiverGate.WaitAsync();
        try
        {
            if (HomeMode)
            {
                _binding = _interfaces.SelectedItem as HotspotBinding
                    ?? throw new InvalidOperationException(TailscaleMode ? "Connect Tailscale on this PC, then click Refresh networks. No active Tailscale IPv4 address was found."
                        : "Choose an active home Wi-Fi or Ethernet address. Click Refresh networks if needed.");
                if (!_binding.IsPresent()) throw new InvalidOperationException("That address is no longer active. Refresh networks and select the current address.");
            }
            else
            {
                await _hotspot.StartAsync();
                _binding = _hotspot.Binding!;
            }
            var server = new ReceiverServer(_binding, _identity, _transfers, allowHomeHttp: HttpTransport, clipboardExport: _clipboardExport);
            _server = server;
            server.PeerActivity += activity => Ui(() =>
            {
                if (!ReferenceEquals(_server, server)) return;
                // Plain words, but keep how long it took.
                var what = activity.Operation switch
                {
                    "Transfer" => "received from iPhone",
                    "PC clipboard fetch" => "sent to iPhone",
                    "Page check" => "iPhone checked the connection",
                    _ => "iPhone request",
                };
                var took = $"{activity.ElapsedMilliseconds / 1000.0:F1}s";
                _connection.Text = !activity.Finished ? $"Last: {what}, in progress"
                    : activity.StatusCode is >= 200 and < 300 ? $"Last: {what}, took {took}, {activity.At:t}"
                    : activity.StatusCode is { } status ? $"Last: {what} failed ({status switch
                    {
                        401 => "wrong pairing key, run \"First time Setup\" again",
                        403 => "turn on \"Let iPhone get this PC's clipboard\" in Settings",
                        429 => "busy, try again",
                        _ => $"error {status}",
                    }}), {activity.At:t}"
                    : $"Last: {what} was cut off, {activity.At:t}";
            });
            await server.StartAsync();
            _retryAttempt = 0;
            _allowFetch.Checked = _fetchAllowed && _stopRequests == 0 && !_quitting;
            _connection.Text = "Waiting for your iPhone. Run ECSend to try it.";
            var connection = TailscaleMode ? "Works on any Wi-Fi or cellular while both devices are on Tailscale."
                : HomeMode ? "Keep the iPhone on the same house Wi-Fi / LAN as this PC." : $"Join private Wi-Fi: {_identity.Ssid}";
            var trust = TailscaleMode ? null
                : HomeHttp ? "No iPhone profile is needed. HTTP content and the pairing key are unencrypted."
                : $"Certificate install: http://{_binding.Address}:{ReceiverServer.SetupPort}/install.mobileconfig";
            // The URLs live in Set up iPhone; Home says what happens to history instead.
            _receivingIntro = $"Receiving. Copy on your iPhone, then run ECSend. Run ECReceive to get this PC's clipboard.\r\n{connection}" +
                (trust is null ? "" : $"\r\n{trust}");
            ShowReceivingSetup();
            _status.Text = ""; // the setup pane above says it's receiving
        }
        catch (Exception error)
        {
            await StopCoreAsync();
            if (_wantTailscale)
            {
                ScheduleRetry();
                if (error is IOException) _status.Text = "Could not open the receiver port. Close any other receiver. Retrying automatically.";
            }
            else _status.Text = error is InvalidOperationException ? error.Message :
                "Could not start receiving. Check the selected network and close any other receiver, then try again.";
        }
        finally { _starting = false; _receiverGate.Release(); UpdateReceiverControls(); }
    }

    private async Task StopAsync(bool reconnect = false)
    {
        if (!reconnect) { _wantTailscale = false; _retryAttempt = 0; _retryAt = 0; }
        if (_demo)
        {
            _demoReceiving = false;
            _allowFetch.Checked = _pause.Checked = false;
            ShowStoppedSetup();
            UpdateReceiverControls();
            return;
        }
        _allowFetch.Checked = false;
        _stopRequests++;
        UpdateReceiverControls();
        await _receiverGate.WaitAsync();
        try { await StopCoreAsync(); }
        finally { _stopRequests--; _receiverGate.Release(); UpdateReceiverControls(); }
    }

    private void UpdateReceiverControls()
    {
        var busy = _starting || _stopRequests > 0 || _quitting;
        var running = _server is not null || _demoReceiving;
        var paused = running && _pause.Checked;
        _start.Enabled = _bank.Ready.IsCompletedSuccessfully && !busy && (running || _demo || !TailscaleMode || _interfaces.Items.Count > 0);
        _stop.Enabled = !busy && (running || _wantTailscale);
        _trayReceive.Text = running || _wantTailscale ? "Stop receiving" : "Start receiving";
        _trayReceive.Enabled = !busy && _bank.Ready.IsCompletedSuccessfully &&
            (running || _wantTailscale || TailscaleMode || !HomeMode || _interfaces.SelectedItem is not null);
        SetIcon(_start, CreateReceiverIcon(running && !paused ? 'z' : 'p', !_start.Enabled ? DisabledText : running && !paused ? PauseColor : StartColor));
        SetIcon(_stop, CreateReceiverIcon('s', _stop.Enabled ? StopColor : DisabledText));
        _start.AccessibleName = !running ? HomeMode ? "Start receiving" : "Start hotspot" : paused ? "Resume receiving" : "Pause receiving";
        _tips.SetToolTip(_start, _start.AccessibleName);
        _state.Text = _starting ? "Starting" : _stopRequests > 0 ? "Stopping" : paused ? "Paused" : running ? "Active" : _wantTailscale ? "Reconnecting" : "Stopped";
        _blink.Enabled = running && !paused && !busy && Visible && WindowState != FormWindowState.Minimized && SystemInformation.UIEffectsEnabled;
        _dot.ForeColor = paused ? PauseColor : running ? StartColor : DisabledText;
        _mode.Enabled = _bank.Ready.IsCompletedSuccessfully && _developerUnlocked && !busy && !running && !_wantTailscale;
        _interfaces.Enabled = _refresh.Enabled = !busy && !running && HomeMode;
        _allowFetch.Enabled = !busy && running;
        _pause.Enabled = _trayPause.Enabled = !busy && running;
        UpdateTrayIcon(paused ? "paused" : running && !busy ? "active" : "stopped");
    }

    private void LoadTrayIcons()
    {
        var assembly = typeof(MainWindow).Assembly;
        var traySize = SystemInformation.SmallIconSize;
        var windowSize = SystemInformation.IconSize;
        foreach (var variant in new[] { "", "light-" })
            foreach (var key in new[] { $"tray-{variant}dot-active", $"tray-{variant}dot-paused", $"tray-{variant}dot-stopped", $"tray-{variant}color-active", $"tray-{variant}color-paused", $"tray-{variant}color-stopped", $"tray-{variant}active", $"tray-{variant}paused", $"tray-{variant}stopped" })
            {
                using var smallStream = assembly.GetManifestResourceStream($"EasyClipboard.{key}.ico");
                if (smallStream is not null) _trayIcons[key] = new Icon(smallStream, traySize);
                using var bigStream = assembly.GetManifestResourceStream($"EasyClipboard.{key}.ico");
                if (bigStream is not null) _windowIcons[key] = new Icon(bigStream, windowSize);
            }
    }

    private static Bitmap? LoadBrandLogoBitmap(int size, bool light = false)
    {
        // Decode the 256 px PNG frame from tray-active.ico (or tray-light-active.ico) and downscale with HighQualityBicubic
        // (PictureBox.Zoom uses low-quality bilinear scaling, which makes the 256->48 dots look jagged).
        var resource = light ? "EasyClipboard.tray-light-active.ico" : "EasyClipboard.tray-active.ico";
        using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream(resource);
        if (stream is null) return null;
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        var bytes = ms.ToArray();
        if (bytes.Length < 6) return null;
        var count = BitConverter.ToUInt16(bytes, 4);
        for (var i = 0; i < count; i++)
        {
            var entry = 6 + i * 16;
            if (entry + 16 > bytes.Length) break;
            if (bytes[entry] != 0) continue; // width == 0 means 256 px
            var len = BitConverter.ToInt32(bytes, entry + 8);
            var off = BitConverter.ToInt32(bytes, entry + 12);
            if (off < 0 || len <= 0 || off + len > bytes.Length) break;
            using var png = new MemoryStream(bytes, off, len, writable: false);
            using var src = Image.FromStream(png);
            var dst = new Bitmap(size, size);
            using (var g = Graphics.FromImage(dst))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.DrawImage(src, 0, 0, size, size);
            }
            return dst;
        }
        return null;
    }

    private static Bitmap[] CreateTrayPreviews(string style, Bitmap brandImage, bool light = false)
    {
        var variant = light ? "light-" : "";
        var prefix = style switch
        {
            "Default" => $"tray-{variant}dot-",
            "Vibrant" => $"tray-{variant}color-",
            _ => $"tray-{variant}"
        };
        var assembly = typeof(MainWindow).Assembly;
        var list = new List<Bitmap>(3);
        foreach (var state in new[] { "active", "paused", "stopped" })
        {
            using var stream = assembly.GetManifestResourceStream($"EasyClipboard.{prefix}{state}.ico");
            if (stream is null) continue;
            using var icon = new Icon(stream, new Size(48, 48));
            list.Add(icon.ToBitmap());
        }
        return list.Count > 0 ? [.. list] : [(Bitmap)brandImage.Clone()];
    }

    private void UpdateTrayIcon(string state)
    {
        if (_tray is null) return;
        var variant = UseLightIcon ? "light-" : "";
        var key = _trayIconStyle switch
        {
            "Vibrant" => $"tray-{variant}color-{state}",
            "Minimal" => $"tray-{variant}{state}",
            _ => $"tray-{variant}dot-{state}"
        };
        var small = _trayIcons.GetValueOrDefault(key) ?? Icon;
        var brandSmall = _trayIcons.GetValueOrDefault($"tray-{variant}active") ?? Icon;
        var brandBig = _windowIcons.GetValueOrDefault($"tray-{variant}active") ?? Icon;
        if (small is not null && !ReferenceEquals(_tray.Icon, small)) _tray.Icon = small;
        if (IsHandleCreated)
        {
            if (brandSmall is not null) SendMessage(Handle, 0x0080 /* WM_SETICON */, 0 /* ICON_SMALL */, brandSmall.Handle);
            if (brandBig is not null) SendMessage(Handle, 0x0080 /* WM_SETICON */, 1 /* ICON_BIG */, brandBig.Handle);
        }
        else if (brandBig is not null)
        {
            Icon = brandBig;
        }
        var label = state switch { "active" => "Active", "paused" => "Paused", _ => "Stopped" };
        _tray.Text = _wantTailscale && _server is null ? "EasyClipboard: Reconnecting" : $"EasyClipboard: {label}";
    }

    private async Task StopCoreAsync()
    {
        _allowFetch.Checked = false;
        try
        {
            if (_server is not null) await _server.DisposeAsync();
        }
        catch (Exception) { _status.Text = "Receiver didn't stop cleanly. Quit and check Windows networking."; }
        finally
        {
            _server = null;
            if (!_wantTailscale) _pause.Checked = false;
            _binding = null;
            try { await _hotspot.StopAsync(); }
            catch (Exception) { _status.Text = "Hotspot didn't stop cleanly. Check Windows networking."; }
            _connection.Text = "";
            ShowStoppedSetup();
            _status.Text = "Stopped. Your pairing is saved.";
        }
    }

    private void ShowPairing()
    {
        // Charcoal sections like Settings: the three values, then the QR code with the key notes.
        using var dialog = new Form { Text = "Set up your iPhone", StartPosition = FormStartPosition.CenterParent, AutoScaleMode = AutoScaleMode.Dpi, Font = Font, BackColor = Canvas, ForeColor = TextColor,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false };
        CloseOnEscape(dialog);
        var width = LogicalToDeviceUnits(700);
        var notes = new Label { AutoSize = true, MaximumSize = new Size(width - LogicalToDeviceUnits(240), 0), Margin = Padding.Empty, Anchor = AnchorStyles.Left };
        void Update()
        {
            var network = HomeMode ? "Connect your iPhone to the same house Wi-Fi / LAN as the PC."
                : $"Join Wi-Fi: {_identity.Ssid}\r\nWi-Fi password: {_identity.WifiPassword}";
            var trust = HomeHttp ? "Home HTTP mode needs no iPhone profile. Content and this key travel unencrypted on your network."
                : $"Root certificate SHA-256 (compare before trusting):\r\n{_identity.Fingerprint}\r\nRoot name: {_identity.Authority.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, false)}\r\nInstalling this root grants trust beyond EasyClipboard. See the Shortcut setup guide for verification and removal.";
            // Tailscale needs only the setup code; the Developer mode networks also need connection and certificate details.
            notes.Text = TailscaleMode
                ? "Scan this with \"First time Setup\" on your iPhone.\r\n\r\nAuth Key works like a password for your clipboard. Keep it private. If it leaks, replace it and run \"First time Setup\" again. Your old Shortcuts stop working until you do.\r\n\r\nTailscale encrypts the connection between your devices, so no certificate profile is needed."
                : $"Scan this with \"First time Setup\" on your iPhone.\r\n\r\n{network}\r\n\r\n{trust}\r\n\r\nAuth Key works like a password for your clipboard. Keep it private.";
        }
        Panel Section(string title, Control contents)
        {
            contents.BackColor = AppearanceSurface;
            return new RoundedPane(contents) { Caption = title, AccessibleName = title, AccessibleRole = AccessibleRole.Grouping, Padding = Pad(15, 24, 15, 12), Margin = Pad(0, 0, 0, 12) };
        }

        // The QR code, bottom left of the window.
        var qrSide = LogicalToDeviceUnits(150);
        var qr = new PictureBox { Size = new Size(qrSide, qrSide), SizeMode = PictureBoxSizeMode.CenterImage, BackColor = Color.White, Margin = Pad(0, 0, 16, 0), AccessibleName = "Setup code QR" };
        var mono = new Font("Consolas", Font.Size * 0.9f);
        var bold = new Font(Font, FontStyle.Bold);
        dialog.Disposed += (_, _) => { mono.Dispose(); bold.Dispose(); qr.Image?.Dispose(); };

        // 2. The three values, named like the Shortcut fields.
        var values = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
        values.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        values.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var valueLabels = new Label[3];
        string[] names = ["SendURL", "ReceiveURL", "Auth Key"];
        for (var index = 0; index < names.Length; index++)
        {
            values.Controls.Add(new Label { Text = names[index], Font = bold, AutoSize = true, Margin = Pad(0, 4, 16, 4) }, 0, index);
            values.Controls.Add(valueLabels[index] = new Label { Font = mono, AutoSize = true, Margin = Pad(0, 5, 0, 4) }, 1, index);
        }
        var valueStack = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty, Dock = DockStyle.Fill };

        // Replace pairing key sits under the values it changes.
        var revoke = Button("Replace pairing key");
        revoke.AutoSize = true;
        revoke.Margin = Pad(0, 10, 0, 0);
        PaintButton(revoke, Danger, Color.White); // red: it replaces the key, so every Shortcut needs "First time Setup" again
        valueStack.Controls.AddRange([values, revoke]);
        var keyRow = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Margin = Padding.Empty, Dock = DockStyle.Fill };
        keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        notes.Anchor = AnchorStyles.Left | AnchorStyles.Top;
        keyRow.ColumnStyles.Insert(0, new ColumnStyle(SizeType.AutoSize));
        keyRow.ColumnCount = 3;
        var keyText = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty, Anchor = AnchorStyles.Left | AnchorStyles.Top };
        keyText.Controls.Add(notes);
        keyRow.Controls.Add(qr, 0, 0); // QR bottom left
        keyRow.Controls.Add(keyText, 1, 0);

        void ShowSetupCode()
        {
            var code = SetupCode();
            qr.Image?.Dispose();
            qr.Image = code is null ? null : SetupQr(code, qrSide);
            qr.Visible = code is not null; // no blank white square before a network is picked
            if (qr.Image is { } image) qr.Size = image.Size + new Size(LogicalToDeviceUnits(6), LogicalToDeviceUnits(6)); // thin white border, no empty margin
            var parts = code?.Split('\n'); // header, SendURL, ReceiveURL, Auth Key
            for (var index = 0; index < 3; index++)
                valueLabels[index].Text = parts is null ? (index == 0 ? "Pick a network on the main window first." : "") : parts[index + 1];
        }
        revoke.Click += (_, _) =>
        {
            if (!Confirm("Replace the pairing key?", "Your iPhone stops sending and receiving until you scan the new code with \"First time Setup\". This can't be undone.",
                "Replace key", dialog)) return;
            Guard(Replace);
        };
        void Replace()
        {
            if (!_demo) _identity.RotateToken(); // the demo shows sample values only
            Update();
            ShowSetupCode(); // a new key means a new setup code; the old one stops working
        }
        Update();
        ShowSetupCode();

        var sections = new[] { Section("Setup values", valueStack), Section(TailscaleMode ? "Setup code" : "Setup code and connection", keyRow) };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = sections.Length, Padding = Pad(18, 14, 18, 6), BackColor = Canvas };
        var height = layout.Padding.Vertical;
        foreach (var section in sections)
        {
            // Fixed row heights from each section's contents (auto-sizing docked panes here can loop).
            var inner = section.Controls[0];
            var contentHeight = inner.GetPreferredSize(new Size(width - LogicalToDeviceUnits(66), 0)).Height;
            var rowHeight = contentHeight + section.Padding.Vertical + section.Margin.Vertical + LogicalToDeviceUnits(6);
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, rowHeight));
            layout.Controls.Add(section);
            height += rowHeight;
        }
        dialog.ClientSize = new Size(width, height);
        dialog.Controls.Add(layout);
        dialog.Shown += (_, _) => dialog.ActiveControl = null; // nothing focused, so a stray Enter can't replace the key
        dialog.ShowDialog(this);
    }

    // The receiver's base URL for the selected (or running) network, or null before one is picked.
    private string? ReceiverBaseUrl()
    {
        if (_demo) return DemoBaseUrl;
        var address = _binding?.Address ?? (_interfaces.SelectedItem as HotspotBinding)?.Address;
        return address is null ? null : HttpTransport
            ? $"http://{address}:{ReceiverServer.SetupPort}" : $"https://{address}:{ReceiverServer.TransferPort}";
    }

    // Header line (lets a Shortcut reject other codes), then SendURL, ReceiveURL, AuthKey in the order the Settings Shortcut reads them.
    private const string SetupCodeHeader = "EasyClipboard-1";
    private string? SetupCode() => ReceiverBaseUrl() is { } baseUrl
        ? $"{(_demo ? "EasyClipboard-demo" : SetupCodeHeader)}\n{baseUrl}{ReceiverServer.SendPath}\n{baseUrl}{ReceiverServer.ReceivePath}\n{PairingKey}"
        : null;

    // Demo mode shows made-up values in the real layout. The demo QR's header isn't "EasyClipboard-1", so First time Setup rejects it.
    private string DemoBaseUrl => $"http://100.x.y.z:{ReceiverServer.SetupPort}";
    private const string DemoKey = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";
    private string PairingKey => _demo ? DemoKey : _identity.Token;

    // Black on white, sized in whole pixels per module so it stays sharp. The caller adds a slim white border.
    private static Bitmap SetupQr(string code, int size)
    {
        using var generator = new QRCoder.QRCodeGenerator();
        using var data = generator.CreateQrCode(code, QRCoder.QRCodeGenerator.ECCLevel.M);
        var modules = data.ModuleMatrix.Count - 8; // the matrix includes a 4-module quiet zone on each side, left out below
        var png = new QRCoder.PngByteQRCode(data).GetGraphic(Math.Max(2, size / modules), drawQuietZones: false);
        using var stream = new MemoryStream(png);
        return new Bitmap(stream);
    }

    private async void RefreshHistory(bool updateCalendar = true)
    {
        if (!_bank.Ready.IsCompletedSuccessfully || _quitting) return;
        _searchRequest?.Cancel();
        var entries = _bank.ListEntries();
        if (updateCalendar) _calendar.SetEntries([.. entries]);
        var query = _search.Text.Trim();
        if (query.Length > 0)
        {
            using var request = new CancellationTokenSource();
            _searchRequest = request;
            _items.SetEntries([]);
            _text.Text = "Searching history...";
            try
            {
                await Task.Delay(150, request.Token);
                entries = await Task.Run(() => _bank.Search(query, request.Token), request.Token);
                if (request.IsCancellationRequested || _quitting || IsDisposed) return;
            }
            catch (OperationCanceledException) { return; }
            finally { if (_searchRequest == request) _searchRequest = null; }
        }
        if (_imagesOnly.Checked) entries.RemoveAll(entry => !entry.IsImage);
        if (_textOnly.Checked) entries.RemoveAll(entry => entry.IsImage);
        _refreshingHistory = true;
        try
        {
            _items.SetEntries(entries);
        }
        finally
        {
            _refreshingHistory = false;
        }
        Preview();
        if (_bank.UnreadableFiles > 0 || _bank.MaintenanceWarning) _status.Text = "Some history couldn't be read or cleaned up. " + FolderFix;
    }

    private void Preview()
    {
        if (_refreshingHistory || _closed) return;
        var entry = Visible && WindowState != FormWindowState.Minimized ? _items.SelectedItem as HistoryEntry : null;
        if (entry is not null && _previewedId == entry.Id) return;
        _previewedId = null;
        _image.Image?.Dispose();
        _image.Image = null;
        _image.Visible = false;
        _text.Visible = true;
        _text.Text = !_bank.Ready.IsCompletedSuccessfully ? "Loading saved clips..." :
            _items.EntryCount == 0 && _search.Text.Trim().Length > 0 ? "No matches. Try another search or press Esc to clear." :
            _items.EntryCount == 0 ? "No clips here yet. Try another filter or send a clip from your iPhone." :
            _closeToTray ? "Select a saved entry. Closing the window keeps the app in the tray." : "Select a saved entry.";
        _previewInfo.Visible = entry is not null;
        if (entry is null) return;
        var saved = entry.ReceivedAt.ToLocalTime();
        _previewWhen.ForeColor = _previewKind.ForeColor = DisabledText;
        _previewWhen.Text = $"{saved:dddd, MMMM d, yyyy} at {saved:t}";
        _previewKind.Text = entry.IsImage ? "Photo" : "Text";
        try
        {
            var item = _bank.Find(entry.Id);
            if (item?.Png is { } png)
            {
                using var stream = new MemoryStream(png);
                using var image = Image.FromStream(stream);
                // A copy sharp enough to zoom into, capped to bound memory. Copy Again reads the original PNG from disk.
                var scale = Math.Min(1.0, 4096.0 / Math.Max(image.Width, image.Height));
                var width = Math.Max(1, (int)Math.Round(image.Width * scale));
                var height = Math.Max(1, (int)Math.Round(image.Height * scale));
                _image.Image = new Bitmap(image, width, height);
                _image.Visible = true;
                _text.Visible = false;
            }
            else if (item?.Text is { } text) _text.Text = text.ReplaceLineEndings("\r\n"); // iPhone text uses LF; the TextBox only breaks lines on CRLF

            _previewedId = entry.Id;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
            System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException or
            System.Runtime.InteropServices.ExternalException or OutOfMemoryException)
        { _text.Text = "Could not load the saved preview. Try selecting the item again."; }
    }

    private void ConfigureStorage(IWin32Window? owner = null)
    {
        using var dialog = new Form
        {
            Text = "History limits", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, StartPosition = FormStartPosition.CenterParent, Font = Font, AutoScaleMode = AutoScaleMode.Dpi,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, BackColor = Canvas, ForeColor = TextColor
        };
        CloseOnEscape(dialog);
        var panel = new TableLayoutPanel { AutoSize = true, Padding = Pad(18), ColumnCount = 2 };
        panel.Controls.Add(new Label { Text = "History is a temporary shelf. When it reaches a limit, the oldest items are deleted first.",
            AutoSize = true, MaximumSize = Px(380, 0), Margin = Pad(0, 0, 0, 12) }, 0, 0);
        panel.SetColumnSpan(panel.GetControlFromPosition(0, 0)!, 2);
        var days = new NumericUpDown { Minimum = 1, Maximum = 3650, Value = _bank.Preferences.RetentionDays, Width = Px(100) };
        var count = new NumericUpDown { Minimum = 1, Maximum = 10000, Value = _bank.Preferences.MaxItems, Width = Px(100) };
        var mb = new NumericUpDown { Minimum = 32, Maximum = 4096, Value = _bank.Preferences.MaxMegabytes, Width = Px(100) };
        foreach (var (name, input) in new[] { ("Keep items for (days)", days), ("Keep at most (items)", count), ("Disk space limit (MB)", mb) })
        {
            panel.Controls.Add(new Label { Text = name, AutoSize = true, Anchor = AnchorStyles.Left, Margin = Pad(0, 4, 16, 4) });
            input.AccessibleName = name;
            input.BackColor = Surface;
            input.ForeColor = TextColor;
            panel.Controls.Add(input);
        }
        var save = SettingsButton("Save");
        save.Click += (_, _) =>
        {
            var limits = new Preferences((int)days.Value, (int)count.Value, (int)mb.Value);
            try
            {
                var lost = _bank.CountOverLimits(limits);
                if (lost > 0 && !Confirm(lost == 1 ? "Delete 1 older item?" : $"Delete {lost} older items?",
                    "Saving these limits deletes them now. This can't be undone.", "Save and delete", dialog)) return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } // can't count; saving still applies the limits
            Guard(() =>
            {
                _bank.Configure(limits);
                RefreshHistory();
                if (_server is not null) ShowReceivingSetup(); else if (_demo) ShowStoppedSetup(); // Home shows the limits
                dialog.Close();
            });
        };
        var cancel = SettingsButton("Cancel");
        cancel.Click += (_, _) => dialog.Close();
        var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, Margin = Pad(0, 12, 0, 0) };
        buttons.Controls.AddRange([save, cancel]);
        panel.Controls.Add(buttons);
        panel.SetColumnSpan(buttons, 2);
        dialog.AcceptButton = save;
        dialog.Controls.Add(panel);
        dialog.ShowDialog(owner ?? this);
    }

    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception) { _status.Text = "Couldn't save that change. " + FolderFix; }
    }
    private void RefreshInterfaces()
    {
        if (_demo)
        {
            _tailscaleStatus.Text = "Demo: network disabled";
            UpdateReceiverControls();
            return;
        }
        IReadOnlyList<HotspotBinding> bindings;
        try
        {
            bindings = _preview ? [] : TailscaleMode ? HotspotBinding.FindTailscaleInterfaces() : HotspotBinding.FindHomeInterfaces();
        }
        catch (System.Net.NetworkInformation.NetworkInformationException) { bindings = []; }
        if (!bindings.SequenceEqual(_interfaces.Items.Cast<HotspotBinding>()))
        {
            var selected = (_interfaces.SelectedItem as HotspotBinding)?.Address;
            _interfaces.Items.Clear();
            foreach (var binding in bindings) _interfaces.Items.Add(binding);
            var index = bindings.ToList().FindIndex(binding => binding.Address.Equals(selected));
            if (bindings.Count > 0) _interfaces.SelectedIndex = Math.Max(0, index);
        }
        _tailscaleStatus.Visible = TailscaleMode;
        if (TailscaleMode) ShowTailscaleStatus(bindings.Count > 0);
        UpdateReceiverControls();
    }

    private void ShowTailscaleStatus(bool ready)
    {
        if (ready)
        {
            _tailscaleStatus.Text = "Tailscale ready";
            return;
        }
        using var service = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tailscale");
        _tailscaleStatus.Text = service is null ? "Tailscale isn't installed" : "Tailscale is off. Open Tailscale to connect.";
    }

    // Label, tab, value: the values line up in one column.
    private string HistoryLines(string folder) =>
        $"Storage limit\tItems older than {_bank.Preferences.RetentionDays} days are deleted.\r\n" +
        $"\tUp to {_bank.Preferences.MaxItems} items. Past that, the oldest are deleted first.\r\n" +
        $"\tUp to {_bank.Preferences.MaxMegabytes} MB. Past that, the oldest are deleted first.\r\n" +
        "\tYou can change these limits in Settings.\r\n\r\n" + // a blank line sets the folder apart from the limits
        $"History folder\t{folder}";

    private void ShowReceivingSetup() => _setup.Text = $"{_receivingIntro}\r\n\r\n{HistoryLines(_bank.Root)}";

    private void ShowStoppedSetup()
    {
        if (_demo)
        {
            _setup.Text = $"Demo: nothing is sent or received. Explore the history, calendar and settings.\r\n\r\n{HistoryLines("%LOCALAPPDATA%\\EasyClipboard")}";
            _status.Text = _demoReceiving ? "Receiving (demo only)." : "Stopped (demo only).";
            _connection.Text = "Demo: nothing is received.";
            return;
        }
        _setup.Text = TailscaleMode
        ? "1. Connect Tailscale on this PC and your iPhone, signed in to the same account.\r\n2. Pick this PC's Tailscale address above, then choose Start receiving.\r\n3. First time? Open Set up iPhone, run \"First time Setup\" on your iPhone and scan the code.\r\n\r\nTailscale encrypts everything between your devices."
        : HomeMode
        ? $"1. Keep the iPhone and PC on the same house Wi-Fi / LAN.\r\n2. Select the PC's active address above, then Start receiving.\r\n3. Open Set up iPhone for the key, and follow the Shortcut setup guide.\r\n\r\n{(HomeHttp ? "HTTP mode needs no iPhone profile. Content and pairing key are unencrypted." : "HTTPS mode requires the verified local certificate profile.")}"
        : "1. Start the private hotspot.\r\n2. Open Set up iPhone for Wi-Fi credentials and certificate trust.\r\n3. Follow the Shortcut setup guide.";
        if (_closeToTray) _setup.Text += "\r\nClosing this window keeps receiving in the tray. Use Quit there to stop.";
        _status.Text = ""; // the header already says Stopped and the steps above say what to do
    }
    private static void StyleTextBox(TextBox box)
    {
        if (SystemInformation.HighContrast) return;
        box.BorderStyle = BorderStyle.None;
        box.BackColor = Surface;
        box.ForeColor = TextColor;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, int count, int[] stops);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    private const int WmSetRedraw = 0x000B;
    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr window, string appName, string? idList);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool HideCaret(IntPtr window);
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    // Tab row: paints itself and its tabs in one off-screen pass, so the sliding tabs show one clean frame at a time.
    private sealed class CompositedTable : TableLayoutPanel
    {
        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ExStyle |= 0x02000000; return p; } // WS_EX_COMPOSITED, this row only
        }
    }

    private sealed class RoundedPane : Panel
    {
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal string? Caption { get; init; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool SquareTopLeft { get; init; }

        public RoundedPane(params Control[] contents)
        {
            Dock = DockStyle.Fill;
            Padding = UiScale.Pad(8);
            DoubleBuffered = true;
            ResizeRedraw = true;
            Controls.AddRange(contents);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            using var brush = new SolidBrush(Caption is null ? Surface : AppearanceSurface);
            var bounds = ClientRectangle;
            if (Caption is not null)
            {
                bounds.Y = Font.Height / 2;
                bounds.Height -= bounds.Y + 1;
                bounds.Width--;
            }
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            if (SystemInformation.HighContrast)
            {
                e.Graphics.FillRectangle(brush, bounds);
            }
            else
            {
                using var outline = new System.Drawing.Drawing2D.GraphicsPath();
                var diameter = Math.Min(LogicalToDeviceUnits(20), Math.Min(bounds.Width, bounds.Height));
                outline.AddRoundedRectangle(bounds, new Size(diameter, diameter));
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                e.Graphics.FillPath(brush, outline);
                if (SquareTopLeft)
                {
                    var prev = e.Graphics.SmoothingMode;
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                    e.Graphics.FillRectangle(brush, bounds.X, bounds.Y, diameter, diameter);
                    e.Graphics.FillRectangle(brush, bounds.X, bounds.Y, Math.Max(0, bounds.Width - diameter), 2);
                    e.Graphics.SmoothingMode = prev;
                }
                if (Caption is not null)
                {
                    using var border = new Pen(Program.LightTheme ? Color.FromArgb(184, 184, 184) : Color.FromArgb(77, 77, 77));
                    e.Graphics.DrawPath(border, outline);
                }
            }
            if (Caption is null) return;
            using var bold = new Font(Font, FontStyle.Bold);
            var size = TextRenderer.MeasureText(e.Graphics, Caption, bold);
            // Break only the border line under the caption, so no canvas-colored block shows inside the pane.
            using (var gap = new SolidBrush(Canvas))
                e.Graphics.FillRectangle(gap, LogicalToDeviceUnits(12), bounds.Y - 1, size.Width + LogicalToDeviceUnits(8), 2);
            TextRenderer.DrawText(e.Graphics, Caption, bold, new Point(LogicalToDeviceUnits(16), 0), TextColor);
        }
    }

    private static Button Button(string text, bool receiverAction = false, bool iconOnly = false, bool floating = false)
    {
        var button = new ReadableButton { Text = text, AutoSize = true, Margin = UiScale.Pad(0, 3, 9, 8), Floating = floating, IconOnly = iconOnly, ReceiverAction = receiverAction };
        StyleButton(button);
        return button;
    }

    // Theme colours for a plain button; run again by the live theme switch.
    private static void StyleButton(ReadableButton button)
    {
        var receiverAction = button.ReceiverAction;
        if (SystemInformation.HighContrast) return;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        if (button.Floating)
        {
            button.UseVisualStyleBackColor = false;
            button.MinimumSize = button.LogicalToDeviceUnits(new Size(100, 34));
            if (!button.Rounded) { RoundButtonCorners(button); button.Rounded = true; }
            return;
        }
        if (Program.LightTheme)
        {
            if (!button.IconOnly) button.MinimumSize = button.LogicalToDeviceUnits(new Size(100, 34));
            button.Region?.Dispose();
            button.Region = null; // light buttons draw their own rounded shape
            button.BackColor = receiverAction ? Color.FromArgb(207, 207, 207) : Surface;
            button.ForeColor = TextColor;
            button.UseVisualStyleBackColor = false;
            button.FlatAppearance.MouseOverBackColor = receiverAction ? Color.FromArgb(195, 195, 195) : Color.FromArgb(232, 232, 232);
            button.FlatAppearance.MouseDownBackColor = receiverAction ? Color.FromArgb(185, 185, 185) : Color.FromArgb(222, 222, 222);
            return; // light buttons paint their own rounded shape; a clip region would shave the border
        }
        if (!button.Rounded) { RoundButtonCorners(button); button.Rounded = true; }
        else RoundRegion(button); // back from light: round it again now, not only on the next resize
        var fill = receiverAction ? Color.FromArgb(65, 65, 65) : SelectionColor;
        button.BackColor = fill;
        button.ForeColor = TextColor;
        button.FlatAppearance.BorderColor = receiverAction ? Color.Silver : ControlPaint.Light(fill, 0.25f);
        button.UseVisualStyleBackColor = false;
        button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(fill, 0.12f);
        button.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(fill, 0.12f);
    }

    // Button colours by purpose. Blue sets something up, red replaces or destroys, inverted jumps somewhere;
    // everything else stays plain grey. Blue and red are dark enough for white text (above 4.5:1 contrast).
    private static Color Accent => Program.LightTheme ? Color.FromArgb(0, 95, 184) : Color.FromArgb(30, 58, 110); // blue; navy in dark mode
    private static Color Danger => Color.FromArgb(196, 43, 28);
    private static Color Inverted => Program.LightTheme ? Color.FromArgb(28, 28, 30) : Color.FromArgb(242, 242, 242);

    private static void PaintButton(Button button, Color fill, Color text)
    {
        if (SystemInformation.HighContrast) return; // keep the system colours
        button.BackColor = button.FlatAppearance.BorderColor = fill;
        button.ForeColor = text;
        var dark = fill.GetBrightness() < 0.5f;
        button.FlatAppearance.MouseOverBackColor = dark ? ControlPaint.Light(fill, 0.15f) : ControlPaint.Dark(fill, 0.06f);
        button.FlatAppearance.MouseDownBackColor = dark ? ControlPaint.Dark(fill, 0.1f) : ControlPaint.Dark(fill, 0.12f);
    }

    private static Button SettingsButton(string text, bool primary = false)
    {
        var button = Button(text);
        button.MinimumSize = button.LogicalToDeviceUnits(new Size(100, 34));
        if (SystemInformation.HighContrast || Program.LightTheme) return button;

        var fill = primary ? Color.FromArgb(63, 63, 63) : SelectionColor;
        button.BackColor = fill;
        button.ForeColor = primary ? Color.FromArgb(245, 245, 245) : TextColor;
        button.FlatAppearance.BorderColor = fill;
        button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(fill, 0.1f);
        button.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(fill, 0.08f);
        return button;
    }

    private static void RoundButtonCorners(Control button)
    {
        button.SizeChanged += (_, _) => RoundRegion(button);
        RoundRegion(button);
    }

    // Clip a dark-theme button to rounded corners; light buttons draw their own shape.
    private static void RoundRegion(Control button)
    {
        if (button.Width < 10 || button.Height < 10 || (Program.LightTheme && button is not ReadableButton { Floating: true })) return;
        using var outline = new System.Drawing.Drawing2D.GraphicsPath();
        outline.AddRoundedRectangle(button.ClientRectangle, button.LogicalToDeviceUnits(new Size(10, 10)));
        button.Region?.Dispose();
        button.Region = new Region(outline);
    }

    private static Color DisabledText => Program.LightTheme ? Color.FromArgb(96, 96, 96) : Color.FromArgb(155, 155, 155);
    private static Color DisabledBorder => Program.LightTheme ? Color.FromArgb(162, 162, 162) : Color.FromArgb(87, 87, 87);

    // The native text box bypasses the normal WinForms Paint event.
    private sealed class PreviewTextBox : TextBox
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetUpdateRect(IntPtr window, out System.Drawing.Rectangle rect, bool erase);

        protected override void WndProc(ref Message m)
        {
            const int paint = 0x000F, printClient = 0x0318;
            if (m.Msg == paint && GetUpdateRect(Handle, out var dirty, false))
            {
                base.WndProc(ref m);
                using var g = CreateGraphics();
                var clip = Rectangle.FromLTRB(dirty.X, dirty.Y, dirty.Width, dirty.Height);
                g.SetClip(clip);
                OnPaint(new PaintEventArgs(g, clip));
                return;
            }
            base.WndProc(ref m);
            if (m.Msg == printClient && m.WParam != IntPtr.Zero)
            {
                using var g = Graphics.FromHdc(m.WParam);
                OnPaint(new PaintEventArgs(g, ClientRectangle));
            }
        }
    }

    private sealed class ReadableButton : Button
    {
        // Icon-only buttons (the settings gear) show no box until hovered.
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool IconOnly { get; init; }
        internal bool Floating;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool ReceiverAction { get; init; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool Rounded { get; set; }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (SystemInformation.HighContrast)
            {
                base.OnPaint(e);
                return;
            }

            if (Floating)
            {
                var hover = ClientRectangle.Contains(PointToClient(Cursor.Position));
                var fill = !Enabled ? SelectionColor : !hover ? BackColor :
                    Capture && MouseButtons == MouseButtons.Left ? FlatAppearance.MouseDownBackColor : FlatAppearance.MouseOverBackColor;
                e.Graphics.Clear(fill);
                TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? ForeColor : DisabledText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                if (Focused && ShowFocusCues)
                    ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4), ForeColor, fill);
                return;
            }
            if (Program.LightTheme || IconOnly)
            {
                PaintLightButton(e.Graphics);
                return;
            }

            if (Enabled)
                base.OnPaint(e);
            else
            {
                e.Graphics.Clear(Canvas);
                TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, DisabledText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            if (Width < 10 || Height < 10) return;
            using var outline = new System.Drawing.Drawing2D.GraphicsPath();
            outline.AddRoundedRectangle(Rectangle.Inflate(ClientRectangle, -1, -1), LogicalToDeviceUnits(new Size(8, 8)));
            using var border = new Pen(Enabled ? FlatAppearance.BorderColor : DisabledBorder);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.DrawPath(border, outline);
        }

        private void PaintLightButton(Graphics graphics)
        {
            graphics.Clear(Parent?.BackColor ?? Canvas);
            var hovering = Enabled && ClientRectangle.Contains(PointToClient(Cursor.Position));
            var fill = IconOnly && (!Enabled || !hovering) ? Parent?.BackColor ?? Canvas
                : !Enabled ? Color.FromArgb(235, 235, 235) : !hovering ? BackColor
                : Capture && MouseButtons == MouseButtons.Left ? FlatAppearance.MouseDownBackColor
                : FlatAppearance.MouseOverBackColor;
            using var shape = new System.Drawing.Drawing2D.GraphicsPath();
            var diameter = Math.Min(LogicalToDeviceUnits(10), Math.Min(Width, Height));
            if (diameter <= 0) return;
            shape.AddRoundedRectangle(new Rectangle(0, 0, Width - 1, Height - 1), new Size(diameter, diameter));
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(fill);
            graphics.FillPath(brush, shape);
            if (Enabled && !IconOnly)
            {
                using var border = new Pen(Color.FromArgb(190, 190, 190));
                graphics.DrawPath(border, shape);
            }

            if (Image is { } icon)
                graphics.DrawImageUnscaled(icon, (Width - icon.Width) / 2, (Height - icon.Height) / 2);
            else
                TextRenderer.DrawText(graphics, Text, Font, ClientRectangle, Enabled ? ForeColor : DisabledText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            if (Focused && ShowFocusCues && Width > 10 && Height > 10)
                ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(ClientRectangle, -4, -4), ForeColor, fill);
        }
    }

    // iPhone-style on/off switch: the knob slides across and the track turns green when on.
    private sealed class PillSwitch : Control
    {
        private bool _checked;
        private float _position; // 0 = off, 1 = on; animates toward Checked
        private readonly System.Windows.Forms.Timer _slide = new() { Interval = 15 };
        public event EventHandler? CheckedChanged;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Checked
        {
            get => _checked;
            set
            {
                if (_checked == value) return;
                _checked = value;
                if (IsHandleCreated && Visible && SystemInformation.UIEffectsEnabled) _slide.Start(); else { _position = value ? 1 : 0; Invalidate(); }
                AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public PillSwitch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            Size = LogicalToDeviceUnits(new Size(52, 30));
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.CheckButton;
            _slide.Tick += (_, _) =>
            {
                var target = _checked ? 1f : 0f;
                _position += Math.Sign(target - _position) * 0.12f;
                if (Math.Abs(target - _position) < 0.12f) { _position = target; _slide.Stop(); }
                Invalidate();
            };
        }

        protected override void OnHandleCreated(EventArgs e) { _position = _checked ? 1 : 0; base.OnHandleCreated(e); }
        protected override void OnClick(EventArgs e) { if (Enabled) Checked = !Checked; base.OnClick(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode is Keys.Space or Keys.Enter) { Checked = !Checked; e.Handled = true; }
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override AccessibleObject CreateAccessibilityInstance() => new SwitchAccessibility(this);

        private sealed class SwitchAccessibility(PillSwitch owner) : ControlAccessibleObject(owner)
        {
            public override AccessibleStates State => base.State | (owner.Checked ? AccessibleStates.Checked : AccessibleStates.None);
            public override string? Value { get => owner.Checked ? "On" : "Off"; set { } }
            public override string DefaultAction => "Toggle";
            public override void DoDefaultAction() => owner.Checked = !owner.Checked;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(Parent?.BackColor ?? Canvas);
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var track = new RectangleF(1, 1, Width - 3, Height - 3);
            var off = Program.LightTheme ? Color.FromArgb(200, 200, 204) : Color.FromArgb(72, 72, 76);
            var on = Program.LightTheme ? Color.FromArgb(38, 120, 62) : Color.FromArgb(44, 122, 72); // forest green, dimmer than iPhone green to sit with the app's muted colours
            if (SystemInformation.HighContrast) { off = SystemColors.ControlDark; on = SystemColors.Highlight; }
            Color Mix(Color a, Color b, float t) => Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
            var fill = Mix(off, on, _position);
            if (!Enabled) fill = Mix(fill, Parent?.BackColor ?? Canvas, 0.55f);
            using (var path = new System.Drawing.Drawing2D.GraphicsPath())
            {
                path.AddArc(track.X, track.Y, track.Height, track.Height, 90, 180);
                path.AddArc(track.Right - track.Height, track.Y, track.Height, track.Height, 270, 180);
                path.CloseFigure();
                using var brush = new SolidBrush(fill);
                graphics.FillPath(brush, path);
                // Outline the off track so it stands out from the section (3:1); it fades out as the switch turns on.
                var edge = Program.LightTheme ? Color.FromArgb(143, 143, 147) : Color.FromArgb(113, 113, 117);
                using var outline = new Pen(Mix(edge, fill, _position));
                if (!SystemInformation.HighContrast) graphics.DrawPath(outline, path);
            }
            var inset = 3f;
            var knob = track.Height - inset * 2;
            var x = track.X + inset + (track.Width - knob - inset * 2) * _position;
            using (var shadow = new SolidBrush(Color.FromArgb(50, 0, 0, 0))) graphics.FillEllipse(shadow, x, track.Y + inset + 1, knob, knob);
            using (var white = new SolidBrush(Enabled ? Color.White : Color.FromArgb(225, 225, 225))) graphics.FillEllipse(white, x, track.Y + inset, knob, knob);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(graphics, ClientRectangle);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _slide.Dispose();
            base.Dispose(disposing);
        }
    }

    private sealed class ReadableCheckBox : CheckBox
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled || SystemInformation.HighContrast)
            {
                base.OnPaint(e);
                return;
            }

            e.Graphics.Clear(BackColor);
            var state = Checked ? System.Windows.Forms.VisualStyles.CheckBoxState.CheckedDisabled
                : System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedDisabled;
            var glyph = CheckBoxRenderer.GetGlyphSize(e.Graphics, state);
            var position = new Point(Padding.Left, (Height - glyph.Height) / 2);
            var box = new Rectangle(position, glyph);
            ControlPaint.DrawBorder(e.Graphics, box, DisabledBorder, ButtonBorderStyle.Solid);
            if (Checked)
                TextRenderer.DrawText(e.Graphics, "✓", Font, box, DisabledText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            var textLeft = position.X + glyph.Width + 3;
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(textLeft, 0, Width - textLeft, Height), DisabledText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    private void Ui(Action action)
    {
        if (!IsHandleCreated || IsDisposed) return;
        try { BeginInvoke(action); } catch (InvalidOperationException) { }
    }
}
