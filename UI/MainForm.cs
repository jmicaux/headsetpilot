using System.Runtime.InteropServices;
using HeadsetPilot.Bluetooth;
using HeadsetPilot.Bmap;
using HeadsetPilot.Core;

namespace HeadsetPilot.UI;

/// <summary>Fenêtre principale + icône dans la zone de notification.</summary>
public sealed class MainForm : Form
{
    private readonly AppSettings _settings;
    private readonly HeadsetConnection _conn;
    private bool _reallyClose;
    private bool _updating;
    private bool _updateQueued;
    private bool _busy;
    private bool _pairing;
    private bool _trayHintShown;
    private string? _actionError;
    private readonly HashSet<string> _seenNames = new(); // noms à masquer, même après déconnexion

    // Zone de notification
    private readonly NotifyIcon _tray = new();
    private readonly ContextMenuStrip _trayMenu = new();
    private IntPtr _iconHandle = IntPtr.Zero;

    // Onglet Casque
    private readonly ComboBox _deviceCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    private readonly Button _refreshDevices = new() { Text = Loc.T("Actualiser", "Refresh"), AutoSize = true };
    private readonly Button _connectBtn = new() { Text = Loc.T("Connecter", "Connect"), AutoSize = true };
    private readonly Label _statusLabel = new() { AutoSize = true };
    private readonly Label _batteryLabel = new() { AutoSize = true, Font = new Font(SystemFonts.DefaultFont.FontFamily, 14f) };
    private readonly Label _firmwareLabel = new() { AutoSize = true, ForeColor = SystemColors.GrayText };
    private readonly Label _problemLabel = new() { AutoSize = true, MaximumSize = new Size(560, 0), ForeColor = Color.FromArgb(164, 38, 44), AccessibleRole = AccessibleRole.Alert };
    private readonly Label _hintLabel = new() { AutoSize = true, MaximumSize = new Size(560, 0) };
    private readonly GroupBox _ncGroup = new() { Text = Loc.T("Réduction de bruit", "Noise cancelling"), AutoSize = true, Dock = DockStyle.Top };
    private readonly RadioButton _anrOff = new() { Text = Loc.T("Désactivée", "Off"), AutoSize = true };
    private readonly RadioButton _anrLow = new() { Text = Loc.T("Faible", "Low"), AutoSize = true };
    private readonly RadioButton _anrHigh = new() { Text = Loc.T("Élevée", "High"), AutoSize = true };
    private readonly FlowLayoutPanel _anrPanel = new() { AutoSize = true, Dock = DockStyle.Top };
    private readonly TrackBar _cncBar = new() { Minimum = 0, Maximum = 10, TickFrequency = 1, Width = 300 };
    private readonly Label _cncValue = new() { AutoSize = true };
    private readonly FlowLayoutPanel _cncPanel = new() { AutoSize = true, Dock = DockStyle.Top };
    private readonly RadioButton _modeQuiet = new() { Text = Loc.T("Calme (Quiet)", "Quiet"), AutoSize = true, AutoCheck = false };
    private readonly RadioButton _modeAware = new() { Text = Loc.T("Transparence (Aware)", "Aware"), AutoSize = true, AutoCheck = false };
    private readonly FlowLayoutPanel _modePanel = new() { AutoSize = true, Dock = DockStyle.Top };
    private readonly Button _pullBtn = new() { Text = Loc.T("Récupérer le son sur ce PC", "Bring audio to this PC"), AutoSize = true };

    // Onglet Appareils
    private readonly ListView _sources = new() { View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill, MultiSelect = false };
    private readonly Button _srcConnect = new() { Text = Loc.T("Connecter l'audio", "Connect audio"), AutoSize = true };
    private readonly Button _srcDisconnect = new() { Text = Loc.T("Couper cet appareil", "Disconnect this device"), AutoSize = true };
    private readonly Button _srcRefresh = new() { Text = Loc.T("Actualiser", "Refresh"), AutoSize = true };
    private readonly Button _pairingBtn = new() { Text = Loc.T("Mode appairage", "Pairing mode"), AutoSize = true };

    private Label? _srcHelp;
    private static string SourcesHelp => Loc.T("Appareils mémorisés. « Connecter l'audio » demande de passer sur l'appareil choisi (un autre ordinateur par exemple) sans toucher à celui-ci.", "Remembered devices. 'Connect audio' switches to the selected one (another computer, for instance) without touching it.");

    // Onglet Réglages
    private readonly TextBox _nameBox = new() { Width = 220, MaxLength = 31 };
    private readonly Button _renameBtn = new() { Text = Loc.T("Renommer", "Rename"), AutoSize = true };
    private readonly ComboBox _autoOffCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly CheckBox _promptsCheck = new() { Text = Loc.T("Annonces vocales", "Voice prompts"), AutoSize = true };
    private readonly ComboBox _langCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly CheckBox _multipointCheck = new() { Text = Loc.T("Multipoint (2 appareils à la fois)", "Multipoint (2 devices at once)"), AutoSize = true };
    private readonly GroupBox _eqGroup = new() { Text = Loc.T("Égaliseur", "Equalizer"), AutoSize = true };
    private readonly TrackBar[] _eqBars = new TrackBar[3];
    private readonly Label[] _eqLabels = new Label[3];

    // Onglet Options
    private readonly CheckBox _autoReconnect = new() { Text = Loc.T("Reconnexion automatique quand l'appareil revient à portée", "Reconnect automatically when the device is back in range"), AutoSize = true };
    private readonly NumericUpDown _interval = new() { Minimum = 3, Maximum = 60, Width = 60 };
    private readonly NumericUpDown _window = new() { Minimum = 1, Maximum = 240, Width = 60 };
    private readonly CheckBox _forceAudio = new() { Text = Loc.T("Après une reconnexion, ramener le son sur ce PC", "After reconnecting, bring audio back to this PC"), AutoSize = true };
    private readonly CheckBox _startWithWindows = new() { Text = Loc.T("Lancer au démarrage de Windows (dans la zone de notification)", "Start with Windows (in the notification area)"), AutoSize = true };
    private readonly CheckBox _verbose = new() { Text = Loc.T("Journal détaillé (messages échangés avec l'appareil)", "Detailed log (messages exchanged with the device)"), AutoSize = true };

    private readonly ComboBox _uiLanguage = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140, AccessibleName = Loc.T("Langue de l'interface", "Interface language") };

    // Onglet Journal
    private readonly TextBox _log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = new Font(FontFamily.GenericMonospace, 9f) };
    private readonly Button _diagBtn = new() { Text = Loc.T("Lancer le diagnostic", "Run diagnostics"), AutoSize = true };
    private readonly Button _copyLogBtn = new() { Text = Loc.T("Copier le journal (adresses et noms masqués)", "Copy log (addresses and names hidden)"), AutoSize = true };

    private readonly System.Windows.Forms.Timer _batteryTimer = new() { Interval = 5 * 60 * 1000 };

    public MainForm(AppSettings settings, bool startHidden)
    {
        _settings = settings;
        _conn = new HeadsetConnection(settings);
        _conn.Log += msg => OnUi(() => AppendLog(msg));
        _conn.StateChanged += () => OnUi(QueueUpdate);

        Text = "HeadsetPilot";
        Width = 620;
        Height = 560;
        StartPosition = FormStartPosition.CenterScreen;
        Icon = MakeIcon(null);

        BuildLayout();
        BuildTray();
        WireEvents();
        LoadOptions();

        if (startHidden)
        {
            ShowInTaskbar = false;
            WindowState = FormWindowState.Minimized;
        }

        Load += async (_, _) =>
        {
            if (startHidden) { BeginInvoke(() => { Hide(); ShowInTaskbar = true; WindowState = FormWindowState.Normal; }); }
            await RefreshDeviceListAsync();
        };
        _batteryTimer.Tick += async (_, _) => { if (_conn.Headset != null) await SafeAsync(_conn.Headset.RefreshBatteryAsync); };
        _batteryTimer.Start();
        UpdateUi();
    }

    // ------------------------------------------------------------------ Mise en page

    private void BuildLayout()
    {
        var tabs = new TabControl { Dock = DockStyle.Fill };

        // Casque
        var casque = new TabPage(Loc.T("Casque", "Headset")) { Padding = new Padding(10) };
        var top = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true };
        top.Controls.AddRange(new Control[] { _deviceCombo, _connectBtn, _refreshDevices });
        var info = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, Padding = new Padding(0, 8, 0, 8) };
        info.Controls.AddRange(new Control[] { _statusLabel, _problemLabel, _batteryLabel, _firmwareLabel, _hintLabel });
        _deviceCombo.AccessibleName = Loc.T("Appareil Bluetooth", "Bluetooth device");
        _cncBar.AccessibleName = Loc.T("Niveau de réduction de bruit", "Noise cancelling level");
        _sources.AccessibleName = Loc.T("Appareils mémorisés", "Remembered devices");
        _nameBox.AccessibleName = Loc.T("Nom de l'appareil", "Device name");
        _autoOffCombo.AccessibleName = Loc.T("Arrêt automatique", "Auto-off");
        _langCombo.AccessibleName = Loc.T("Langue des annonces vocales", "Voice prompt language");
        _interval.AccessibleName = Loc.T("Secondes entre deux essais", "Seconds between attempts");
        _window.AccessibleName = Loc.T("Durée des essais en minutes", "How long to retry, in minutes");
        _log.AccessibleName = Loc.T("Journal", "Log");

        _anrPanel.Controls.AddRange(new Control[] { _anrOff, _anrLow, _anrHigh });
        _cncPanel.Controls.AddRange(new Control[] { new Label { Text = Loc.T("Niveau :", "Level:"), AutoSize = true, Padding = new Padding(0, 6, 0, 0) }, _cncBar, _cncValue });
        _modePanel.Controls.AddRange(new Control[] { _modeQuiet, _modeAware });
        var ncInner = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown };
        ncInner.Controls.AddRange(new Control[] { _anrPanel, _cncPanel, _modePanel });
        _ncGroup.Controls.Add(ncInner);

        var pullPanel = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(0, 10, 0, 0) };
        pullPanel.Controls.Add(_pullBtn);

        casque.Controls.Add(pullPanel);
        casque.Controls.Add(_ncGroup);
        casque.Controls.Add(info);
        casque.Controls.Add(top);

        // Appareils
        var appareils = new TabPage(Loc.T("Appareils", "Devices")) { Padding = new Padding(10) };
        _sources.Columns.Add(Loc.T("Appareil", "Device"), 230);
        _sources.Columns.Add(Loc.T("Adresse", "Address"), 150);
        _sources.Columns.Add(Loc.T("État", "Status"), 150);
        var srcButtons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Bottom };
        srcButtons.Controls.AddRange(new Control[] { _srcConnect, _srcDisconnect, _srcRefresh, _pairingBtn });
        var srcHelp = _srcHelp = new Label
        {
            Dock = DockStyle.Top, AutoSize = false, Height = 48,
            Text = SourcesHelp,
        };
        appareils.Controls.Add(_sources);
        appareils.Controls.Add(srcHelp);
        appareils.Controls.Add(srcButtons);

        // Réglages
        var reglages = new TabPage(Loc.T("Réglages", "Settings")) { Padding = new Padding(10), AutoScroll = true };
        var grid = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 3 };
        grid.Controls.Add(new Label { Text = Loc.T("Nom de l'appareil", "Device name"), AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        grid.Controls.Add(_nameBox, 1, 0);
        grid.Controls.Add(_renameBtn, 2, 0);
        grid.Controls.Add(new Label { Text = Loc.T("Arrêt automatique", "Auto-off"), AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        grid.Controls.Add(_autoOffCombo, 1, 1);
        grid.Controls.Add(_promptsCheck, 0, 2);
        grid.Controls.Add(_langCombo, 1, 2);
        grid.Controls.Add(_multipointCheck, 0, 3);
        grid.SetColumnSpan(_multipointCheck, 3);
        foreach (var m in BoseHeadset.AutoOffChoices)
            _autoOffCombo.Items.Add(m == 0 ? Loc.T("Jamais", "Never") : m >= 60 ? $"{m / 60} h" : $"{m} min");
        foreach (var kv in BoseHeadset.VoiceLanguages) _langCombo.Items.Add(kv.Value);

        var eqInner = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Dock = DockStyle.Fill };
        string[] bandNames = { Loc.T("Graves", "Bass"), Loc.T("Médiums", "Mid"), Loc.T("Aigus", "Treble") };
        for (int i = 0; i < 3; i++)
        {
            _eqBars[i] = new TrackBar { Minimum = -10, Maximum = 10, TickFrequency = 2, Width = 260, Tag = i };
            _eqLabels[i] = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
            _eqBars[i].AccessibleName = Loc.T($"Égaliseur, {bandNames[i]}", $"Equalizer, {bandNames[i]}");
            eqInner.Controls.Add(new Label { Text = bandNames[i], AutoSize = true, Anchor = AnchorStyles.Left }, 0, i);
            eqInner.Controls.Add(_eqBars[i], 1, i);
            eqInner.Controls.Add(_eqLabels[i], 2, i);
        }
        _eqGroup.Controls.Add(eqInner);
        _eqGroup.Dock = DockStyle.Top;
        reglages.Controls.Add(_eqGroup);
        reglages.Controls.Add(grid);

        // Options
        var options = new TabPage("Options") { Padding = new Padding(10) };
        var opt = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        var intervalRow = new FlowLayoutPanel { AutoSize = true };
        intervalRow.Controls.AddRange(new Control[]
        {
            new Label { Text = Loc.T("Un essai toutes les", "One attempt every"), AutoSize = true, Padding = new Padding(20, 6, 0, 0) }, _interval,
            new Label { Text = Loc.T("secondes, pendant", "seconds, for"), AutoSize = true, Padding = new Padding(0, 6, 0, 0) }, _window,
            new Label { Text = Loc.T("minutes après la coupure", "minutes after the drop"), AutoSize = true, Padding = new Padding(0, 6, 0, 0) },
        });
        var languageRow = new FlowLayoutPanel { AutoSize = true };
        _uiLanguage.Items.AddRange(new object[] { "Français", "English" });
        languageRow.Controls.AddRange(new Control[] { new Label { Text = "Langue / Language", AutoSize = true, Padding = new Padding(0, 6, 0, 0) }, _uiLanguage });
        opt.Controls.AddRange(new Control[] { _autoReconnect, intervalRow, _forceAudio, _startWithWindows, _verbose, languageRow });
        options.Controls.Add(opt);

        // Journal
        var journal = new TabPage(Loc.T("Journal", "Log")) { Padding = new Padding(10) };
        var logButtons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Bottom };
        logButtons.Controls.AddRange(new Control[] { _diagBtn, _copyLogBtn });
        journal.Controls.Add(_log);
        journal.Controls.Add(logButtons);

        tabs.TabPages.AddRange(new[] { casque, appareils, reglages, options, journal });
        Controls.Add(tabs);
    }

    private void BuildTray()
    {
        _tray.Text = "HeadsetPilot";
        _tray.Icon = MakeIcon(null, out _iconHandle);
        _tray.Visible = true;
        _tray.ContextMenuStrip = _trayMenu;
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowWindow(); };
        _trayMenu.Opening += (_, e) =>
        {
            BuildTrayMenu();
            // Vide au premier clic, le menu arrive avec Cancel déjà à vrai : sans ceci il ne s'ouvre qu'au second.
            e.Cancel = false;
        };
    }

    private void BuildTrayMenu()
    {
        _trayMenu.Items.Clear();
        var h = _conn.Headset;
        _trayMenu.Items.Add(new ToolStripMenuItem(h != null
            ? $"{h.Name ?? _conn.DeviceName} : {BatteryText(h)}"
            : $"{_conn.DeviceName ?? Loc.T("Aucun appareil", "No device")} : {Loc.T("non relié", "not connected")}") { Enabled = false });
        _trayMenu.Items.Add(new ToolStripSeparator());

        if (h is { HasAnr: true })
        {
            foreach (var (label, level) in new[] { (Loc.T("Réduction de bruit élevée", "Noise cancelling high"), AnrLevel.High), (Loc.T("Réduction de bruit faible", "Noise cancelling low"), AnrLevel.Low), (Loc.T("Réduction de bruit désactivée", "Noise cancelling off"), AnrLevel.Off) })
            {
                var item = new ToolStripMenuItem(label) { Checked = h.Anr == level };
                item.Click += async (_, _) => await SafeAsync(() => h.SetAnrAsync(level));
                _trayMenu.Items.Add(item);
            }
            _trayMenu.Items.Add(new ToolStripSeparator());
        }
        else if (h is { HasModes: true })
        {
            var q = new ToolStripMenuItem(Loc.T("Mode Calme (Quiet)", "Quiet mode")) { Checked = h.CurrentMode == 0 };
            q.Click += async (_, _) => await SafeAsync(() => h.SetModeAsync(0));
            var a = new ToolStripMenuItem(Loc.T("Mode Transparence (Aware)", "Aware mode")) { Checked = h.CurrentMode == 1 };
            a.Click += async (_, _) => await SafeAsync(() => h.SetModeAsync(1));
            _trayMenu.Items.AddRange(new ToolStripItem[] { q, a, new ToolStripSeparator() });
        }

        var pull = new ToolStripMenuItem(Loc.T("Récupérer le son sur ce PC", "Bring audio to this PC"));
        pull.Click += async (_, _) => await SafeAsync(() => _conn.PullAudioHereAsync());
        _trayMenu.Items.Add(pull);

        if (h is { HasSources: true })
        {
            var send = new ToolStripMenuItem(Loc.T("Basculer l'audio vers", "Switch audio to"));
            var me = h.FindSource(_conn.LocalAdapterAddress);
            foreach (var s in h.Sources.Where(s => me == null || !s.Mac.SequenceEqual(me.Mac)))
            {
                var src = s;
                var it = new ToolStripMenuItem(src.Name) { Checked = src.IsConnected };
                it.Click += async (_, _) => await SwitchAudioAsync(src);
                send.DropDownItems.Add(it);
            }
            if (send.DropDownItems.Count > 0) _trayMenu.Items.Add(send);
        }

        var pause = new ToolStripMenuItem(Loc.T("Suspendre la reconnexion auto", "Pause auto-reconnect")) { Checked = _conn.ReconnectPaused, CheckOnClick = true };
        pause.CheckedChanged += (_, _) => { _conn.ReconnectPaused = pause.Checked; _conn.ApplyReconnectSettings(); };
        _trayMenu.Items.Add(pause);

        _trayMenu.Items.Add(new ToolStripSeparator());
        var open = new ToolStripMenuItem(Loc.T("Ouvrir HeadsetPilot", "Open HeadsetPilot"));
        open.Click += (_, _) => ShowWindow();
        var quit = new ToolStripMenuItem(Loc.T("Quitter", "Quit"));
        quit.Click += (_, _) => { _reallyClose = true; Close(); };
        _trayMenu.Items.AddRange(new ToolStripItem[] { open, quit });
    }

    // ------------------------------------------------------------------ Événements

    private void WireEvents()
    {
        _refreshDevices.Click += async (_, _) => await RefreshDeviceListAsync();
        _connectBtn.Click += async (_, _) =>
        {
            if (_deviceCombo.SelectedItem is not PairedDeviceInfo d) return;
            bool disconnect = _conn.IsLinked && d.Id == _settings.DeviceId;
            await BusyAsync(disconnect ? _conn.DisconnectThisPcAsync : () => _conn.SelectDeviceAsync(d.Id));
        };
        _deviceCombo.SelectedIndexChanged += (_, _) => QueueUpdate();
        _sources.SelectedIndexChanged += (_, _) => UpdateSourceButtons();

        _anrOff.CheckedChanged += async (_, _) => { if (!_updating && _anrOff.Checked) await SafeAsync(() => _conn.Headset!.SetAnrAsync(AnrLevel.Off)); };
        _anrLow.CheckedChanged += async (_, _) => { if (!_updating && _anrLow.Checked) await SafeAsync(() => _conn.Headset!.SetAnrAsync(AnrLevel.Low)); };
        _anrHigh.CheckedChanged += async (_, _) => { if (!_updating && _anrHigh.Checked) await SafeAsync(() => _conn.Headset!.SetAnrAsync(AnrLevel.High)); };

        _cncBar.Scroll += (_, _) => _cncValue.Text = _cncBar.Value.ToString();
        _cncBar.MouseUp += async (_, _) => { if (!_updating) await SafeAsync(() => _conn.Headset!.SetCncDisplayLevelAsync(_cncBar.Value)); };
        _cncBar.KeyUp += async (_, e) => { if (!_updating && ChangesSlider(e.KeyCode)) await SafeAsync(() => _conn.Headset!.SetCncDisplayLevelAsync(_cncBar.Value)); };
        _modeQuiet.Click += async (_, _) => await SafeAsync(() => _conn.Headset!.SetModeAsync(0));
        _modeAware.Click += async (_, _) => await SafeAsync(() => _conn.Headset!.SetModeAsync(1));
        _pullBtn.Click += async (_, _) => await BusyAsync(async () =>
        {
            await _conn.PullAudioHereAsync();
            _hintLabel.Text = Loc.T("Si un lecteur web reste muet, change d'onglet puis reviens, ou recharge la page. Toujours pas de son : dans les paramètres Bluetooth de Windows, déconnecte puis reconnecte l'appareil.", "If a web player stays silent, switch tabs and come back, or reload the page. Still no sound: in Windows Bluetooth settings, disconnect then reconnect the device.");
        });

        _srcRefresh.Click += async (_, _) => { if (_conn.Headset != null) { await SafeAsync(_conn.Headset.RefreshSourcesAsync); UpdateUi(); } };
        _srcConnect.Click += async (_, _) => { if (SelectedSource() is { } s) await SwitchAudioAsync(s); };
        _srcDisconnect.Click += async (_, _) =>
        {
            if (SelectedSource() is not { } s || _conn.Headset is not { } h) return;
            // Couper ce PC passe par la même voie que le bouton principal, pour ne pas être reconnecté aussitôt.
            bool isMe = h.FindSource(_conn.LocalAdapterAddress)?.Mac.SequenceEqual(s.Mac) == true;
            await SafeAsync(isMe ? _conn.DisconnectThisPcAsync : () => h.DisconnectSourceAsync(s.Mac));
        };
        _pairingBtn.Click += async (_, _) =>
        {
            if (_conn.Headset is not { } h) return;
            bool on = !_pairing;
            if (on && MessageBox.Show(this,
                    Loc.T("L'appareil deviendra visible : toute personne à proximité pourra tenter de s'y connecter. Continuer ?", "The device will become discoverable: anyone nearby can try to connect to it. Continue?"),
                    Loc.T("Mode appairage", "Pairing mode"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            await SafeAsync(async () =>
            {
                await h.SetPairingModeAsync(on);
                _pairing = on;
                AppendLog(on ? Loc.T("Mode appairage activé.", "Pairing mode on.") : Loc.T("Mode appairage arrêté.", "Pairing mode off."));
            });
        };

        _renameBtn.Click += async (_, _) => await SafeAsync(() => _conn.Headset!.SetNameAsync(_nameBox.Text));
        _autoOffCombo.SelectedIndexChanged += async (_, _) =>
        {
            if (_updating || _autoOffCombo.SelectedIndex < 0) return;
            await SafeAsync(() => _conn.Headset!.SetAutoOffAsync(BoseHeadset.AutoOffChoices[_autoOffCombo.SelectedIndex]));
        };
        _promptsCheck.CheckedChanged += async (_, _) => { if (!_updating) await SafeAsync(SendPromptsAsync); };
        _langCombo.SelectedIndexChanged += async (_, _) => { if (!_updating) await SafeAsync(SendPromptsAsync); };
        _multipointCheck.CheckedChanged += async (_, _) => { if (!_updating) await SafeAsync(() => _conn.Headset!.SetMultipointAsync(_multipointCheck.Checked)); };
        for (int i = 0; i < 3; i++)
        {
            int band = i;
            _eqBars[i].Scroll += (_, _) => _eqLabels[band].Text = _eqBars[band].Value.ToString("+0;-0;0");
            _eqBars[i].MouseUp += async (_, _) => { if (!_updating) await SafeAsync(() => _conn.Headset!.SetEqBandAsync(band, _eqBars[band].Value)); };
            _eqBars[i].KeyUp += async (_, e) => { if (!_updating && ChangesSlider(e.KeyCode)) await SafeAsync(() => _conn.Headset!.SetEqBandAsync(band, _eqBars[band].Value)); };
        }

        _uiLanguage.SelectedIndexChanged += (_, _) => ChangeLanguage();
        _autoReconnect.CheckedChanged += (_, _) => { SaveOptions(); _conn.ApplyReconnectSettings(); };
        _interval.ValueChanged += (_, _) => SaveOptions();
        _window.ValueChanged += (_, _) => SaveOptions();
        _forceAudio.CheckedChanged += (_, _) => SaveOptions();
        _verbose.CheckedChanged += (_, _) => SaveOptions();
        _startWithWindows.CheckedChanged += (_, _) => { SaveOptions(); _settings.ApplyStartWithWindows(); };

        _diagBtn.Click += async (_, _) =>
        {
            _diagBtn.Enabled = false;
            AppendLog(Loc.T("Diagnostic en cours...", "Running diagnostics..."));
            try { AppendLog(await _conn.RunDiagnosticAsync()); }
            catch (Exception ex) { AppendLog(Loc.T("Diagnostic : ", "Diagnostics: ") + ex.Message); }
            finally { _diagBtn.Enabled = true; }
        };
        _copyLogBtn.Click += (_, _) =>
        {
            if (_log.TextLength == 0) return;
            var names = _deviceCombo.Items.OfType<PairedDeviceInfo>().Select(d => (string?)d.Name)
                .Concat(_seenNames).Append(Environment.MachineName);
            Clipboard.SetText(LogMask.Mask(_log.Text, names));
        };

        FormClosing += (_, e) =>
        {
            if (!_reallyClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                if (!_trayHintShown)
                {
                    _trayHintShown = true;
                    _tray.ShowBalloonTip(5000, Loc.T("HeadsetPilot reste actif", "HeadsetPilot is still running"), Loc.T("Pour le fermer : clic droit sur son icône, puis Quitter.", "To close it: right-click its icon, then Quit."), ToolTipIcon.Info);
                }
                return;
            }
            _tray.Visible = false;
            _conn.Dispose();
        };
    }

    private async Task SwitchAudioAsync(PairedSource target)
    {
        if (_conn.Headset is { } h)
        {
            await SafeAsync(h.RefreshSourcesAsync);
            var me = h.FindSource(_conn.LocalAdapterAddress);
            bool toThisPc = me != null && me.Mac.SequenceEqual(target.Mac);
            bool connected = h.Sources.FirstOrDefault(s => s.Mac.SequenceEqual(target.Mac))?.IsConnected == true;
            if (!toThisPc && AudioHandover.MayDropADevice(h.Sources.Count(s => s.IsConnected), connected)
                && MessageBox.Show(
                    Loc.T($"L'appareil est déjà relié à deux appareils. En connectant {target.Name}, il peut lâcher ce PC. Continuer ?", $"The device is already linked to two devices. Connecting {target.Name} may make it drop this PC. Continue?"),
                    "HeadsetPilot", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        }
        await SafeAsync(() => _conn.SendAudioToAsync(target));
        // L'erreur s'affiche sur l'onglet Casque : on la montre aussi là où l'action a été lancée.
        if (_actionError != null) MessageBox.Show(_actionError, "HeadsetPilot", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private Task SendPromptsAsync()
    {
        var h = _conn.Headset;
        if (h == null) return Task.CompletedTask;
        int lang = _langCombo.SelectedIndex >= 0 ? BoseHeadset.VoiceLanguages.Keys.ElementAt(_langCombo.SelectedIndex) : h.VoicePromptLanguage;
        return h.SetVoicePromptsAsync(_promptsCheck.Checked, lang);
    }

    private PairedSource? SelectedSource() =>
        _sources.SelectedItems.Count > 0 ? _sources.SelectedItems[0].Tag as PairedSource : null;

    private async Task RefreshDeviceListAsync()
    {
        try
        {
            var list = await HeadsetConnection.ListPairedDevicesAsync();
            _deviceCombo.Items.Clear();
            foreach (var d in list) _deviceCombo.Items.Add(d);
            var saved = list.FirstOrDefault(d => d.Id == _settings.DeviceId);
            if (saved != null)
            {
                _deviceCombo.SelectedItem = saved;
                if (!_conn.IsLinked && _conn.DeviceName == null) await BusyAsync(() => _conn.SelectDeviceAsync(saved.Id));
            }
            else if (list.Count > 0) _deviceCombo.SelectedIndex = 0;
            if (list.Count == 0) AppendLog(Loc.T("Aucun appareil Bluetooth appairé. Appaire d'abord ton appareil dans Paramètres > Bluetooth et appareils.", "No paired Bluetooth device. Pair yours first in Settings > Bluetooth & devices."));
        }
        catch (Exception ex) { AppendLog(Loc.T("Liste Bluetooth : ", "Bluetooth list: ") + ex.Message); }
    }

    // ------------------------------------------------------------------ Affichage

    private void UpdateUi()
    {
        _updating = true;
        try
        {
            var h = _conn.Headset;
            bool linked = h != null;
            if (h != null)
            {
                foreach (var s in h.Sources) _seenNames.Add(s.Name);
                if (h.Name != null) _seenNames.Add(h.Name);
            }
            bool selectedIsCurrent = _deviceCombo.SelectedItem is PairedDeviceInfo sel && sel.Id == _settings.DeviceId;
            _connectBtn.Text = linked && selectedIsCurrent ? Loc.T("Déconnecter ce PC", "Disconnect this PC") : Loc.T("Connecter", "Connect");
            bool working = _busy || (_conn.IsConnecting && !_conn.IsCalling);
            _connectBtn.Enabled = _deviceCombo.Enabled = !_busy;
            var problem = _actionError ?? _conn.LastProblem;
            _problemLabel.Text = problem ?? "";
            _problemLabel.Visible = problem != null;
            if (!linked) { _pairing = false; _hintLabel.Text = ""; }
            _hintLabel.Visible = _hintLabel.Text.Length > 0;
            _pairingBtn.Text = _pairing ? Loc.T("Arrêter l'appairage", "Stop pairing") : Loc.T("Mode appairage", "Pairing mode");
            _statusLabel.Text = working ? Loc.T("Connexion en cours...", "Connecting...") : linked
                ? Loc.T($"Relié à {h!.Name ?? _conn.DeviceName}", $"Connected to {h!.Name ?? _conn.DeviceName}") + (_conn.SentAway ? Loc.T(" (audio envoyé vers un autre appareil)", " (audio sent to another device)") : "")
                : _conn.DeviceName != null ? $"{_conn.DeviceName} : {_conn.DescribeUnlinked()}" : Loc.T("Choisis ton appareil puis Connecter.", "Choose your device, then Connect.");
            _batteryLabel.Text = linked ? Loc.T("Batterie : ", "Battery: ") + BatteryText(h!) : "";
            _firmwareLabel.Text = linked ? ModelText(h!) + (h!.Firmware != null ? $", firmware {h.Firmware}" : "") : "";

            _ncGroup.Visible = linked && (h!.HasAnr || h.HasCnc || h.HasModes);
            _anrPanel.Visible = linked && h!.HasAnr;
            _cncPanel.Visible = linked && h!.HasCnc;
            _modePanel.Visible = linked && h!.HasModes;
            if (linked)
            {
                _anrOff.Checked = h!.Anr == AnrLevel.Off;
                _anrLow.Checked = h.Anr == AnrLevel.Low;
                _anrHigh.Checked = h.Anr is AnrLevel.High or AnrLevel.Wind;
                if (h.HasCnc && !_cncBar.Capture && h.CncDisplayLevel is int lvl)
                {
                    _cncBar.Maximum = Math.Max(1, h.CncDisplayMax);
                    _cncBar.Value = Math.Clamp(lvl, 0, _cncBar.Maximum);
                    _cncValue.Text = _cncBar.Value.ToString();
                }
                _modeQuiet.Checked = h.CurrentMode == 0;
                _modeAware.Checked = h.CurrentMode == 1;
            }
            _pullBtn.Enabled = _conn.DeviceName != null && !_busy;

            // Appareils
            if (_srcHelp != null) _srcHelp.Text = linked ? SourcesHelp : Loc.T("Liste indisponible : HeadsetPilot n'est pas relié à l'appareil. Clique sur Connecter dans l'onglet Casque.", "List unavailable: HeadsetPilot is not connected to the device. Click Connect on the Headset tab.");
            var selectedMac = SelectedSource()?.MacText;
            _sources.BeginUpdate();
            _sources.Items.Clear();
            if (linked)
            {
                var me = h!.FindSource(_conn.LocalAdapterAddress);
                foreach (var s in h.Sources)
                {
                    bool isMe = me != null && s.Mac.SequenceEqual(me.Mac);
                    var state = s.Status switch
                    {
                        SourceStatus.ThisLink => Loc.T("Connecté (ce PC)", "Connected (this PC)"),
                        SourceStatus.Connected => Loc.T("Connecté", "Connected"),
                        _ => Loc.T("Déconnecté", "Disconnected"),
                    };
                    var item = new ListViewItem(isMe ? Loc.T($"{s.Name} (ce PC)", $"{s.Name} (this PC)") : s.Name) { Tag = s };
                    item.SubItems.Add(s.MacText);
                    item.SubItems.Add(state);
                    _sources.Items.Add(item);
                    if (s.MacText == selectedMac) item.Selected = true;
                }
            }
            _sources.EndUpdate();
            _srcRefresh.Enabled = _pairingBtn.Enabled = linked;
            UpdateSourceButtons();

            // Réglages
            _nameBox.Enabled = _renameBtn.Enabled = linked && h!.Name != null;
            if (linked && !_nameBox.Focused) _nameBox.Text = h!.Name ?? "";
            _autoOffCombo.Enabled = linked && h!.AutoOffMinutes.HasValue;
            if (linked && h!.AutoOffMinutes is int ao)
                _autoOffCombo.SelectedIndex = Array.IndexOf(BoseHeadset.AutoOffChoices, ao);
            _promptsCheck.Enabled = _langCombo.Enabled = linked && h!.VoicePromptsEnabled.HasValue;
            if (linked && h!.VoicePromptsEnabled.HasValue)
            {
                _promptsCheck.Checked = h.VoicePromptsEnabled.Value;
                var keys = BoseHeadset.VoiceLanguages.Keys.ToList();
                _langCombo.SelectedIndex = keys.IndexOf(h.VoicePromptLanguage);
            }
            _multipointCheck.Visible = linked && h!.Multipoint.HasValue;
            if (linked && h!.Multipoint.HasValue) _multipointCheck.Checked = h.Multipoint.Value;
            _eqGroup.Visible = linked && h!.Eq != null;
            if (linked && h!.Eq != null)
            {
                for (int i = 0; i < 3 && i < h.Eq.Length && !_eqBars[i].Capture; i++)
                {
                    var (min, max, val) = h.Eq[i];
                    _eqBars[i].Minimum = min;
                    _eqBars[i].Maximum = max;
                    _eqBars[i].Value = Math.Clamp((int)val, min, max);
                    _eqLabels[i].Text = val.ToString("+0;-0;0");
                }
            }

            // Zone de notification
            int? battery = h?.Battery;
            var oldHandle = _iconHandle;
            _tray.Icon = MakeIcon(battery, out _iconHandle);
            if (oldHandle != IntPtr.Zero) DestroyIcon(oldHandle);
            var tip = linked ? $"{h!.Name ?? _conn.DeviceName} : {BatteryText(h)}" : Loc.T("HeadsetPilot : appareil non relié", "HeadsetPilot: device not connected");
            _tray.Text = tip.Length > 63 ? tip[..63] : tip;
        }
        finally { _updating = false; }
    }

    private static string ModelText(BoseHeadset h) => h.ProductId is int pid
        ? $"{Loc.T("Modèle : ", "Model: ")}{h.ModelName ?? Loc.T($"non répertorié (0x{pid:X4})", $"unlisted (0x{pid:X4})")}"
        : Loc.T("Modèle : non communiqué par le casque", "Model: not reported by the device");

    private static string BatteryText(BoseHeadset h)
    {
        if (h.BatteryParts.Count > 0) return string.Join(", ", h.BatteryParts.Select(p => $"{p.Label} {p.Level} %"));
        return h.Battery.HasValue ? $"{h.Battery} %" : Loc.T("inconnue", "unknown");
    }

    private void AppendLog(string msg)
    {
        if (_log.TextLength > 200_000) _log.Clear();
        _log.AppendText(msg.Replace("\n", Environment.NewLine) + Environment.NewLine);
    }

    private void ShowWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void LoadOptions()
    {
        _updating = true;
        _autoReconnect.Checked = _settings.AutoReconnect;
        _interval.Value = Math.Clamp(_settings.ReconnectIntervalSeconds, 3, 60);
        _window.Value = Math.Clamp(_settings.ReconnectWindowMinutes, 1, 240);
        _forceAudio.Checked = _settings.ForceAudioOnReconnect;
        _startWithWindows.Checked = _settings.StartWithWindows;
        _verbose.Checked = _settings.VerboseLog;
        _uiLanguage.SelectedIndex = Loc.Language == "en" ? 1 : 0;
        _updating = false;
    }

    private void SaveOptions()
    {
        if (_updating) return;
        _settings.AutoReconnect = _autoReconnect.Checked;
        _settings.ReconnectIntervalSeconds = (int)_interval.Value;
        _settings.ReconnectWindowMinutes = (int)_window.Value;
        _settings.ForceAudioOnReconnect = _forceAudio.Checked;
        _settings.StartWithWindows = _startWithWindows.Checked;
        _settings.VerboseLog = _verbose.Checked;
        _settings.Save();
    }

    /// <summary>Redémarrage demandé pour appliquer la nouvelle langue.</summary>
    public bool RestartRequested { get; private set; }

    private void ChangeLanguage()
    {
        if (_updating) return;
        var chosen = _uiLanguage.SelectedIndex == 1 ? "en" : "fr";
        _settings.Language = chosen;
        _settings.Save();
        if (chosen == Loc.Language) return;
        var question = chosen == "en"
            ? "Restart HeadsetPilot now to switch to English?"
            : "Redémarrer HeadsetPilot maintenant pour passer en français ?";
        if (MessageBox.Show(this, question, "HeadsetPilot", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        RestartRequested = true;
        _reallyClose = true;
        Close();
    }

    private async Task SafeAsync(Func<Task> action)
    {
        _actionError = null;
        try { await action(); }
        catch (Exception ex)
        {
            AppendLog(Loc.T($"{DateTime.Now:HH:mm:ss} Erreur : {ex.Message}", $"{DateTime.Now:HH:mm:ss} Error: {ex.Message}"));
            _actionError = Loc.T($"Action impossible : {ex.Message}", $"Action failed: {ex.Message}");
        }
        UpdateUi();
    }

    /// <summary>Action longue : boutons neutralisés et « Connexion en cours » affiché.</summary>
    private async Task BusyAsync(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        UpdateUi();
        await SafeAsync(async () =>
        {
            try { await action(); }
            finally { _busy = false; }
        });
    }

    /// <summary>Regroupe les rafales de notifications en un seul rafraîchissement.</summary>
    private void QueueUpdate()
    {
        if (_updateQueued || _updating || !IsHandleCreated) return;
        _updateQueued = true;
        BeginInvoke(() => { _updateQueued = false; UpdateUi(); });
    }

    private void UpdateSourceButtons() =>
        _srcConnect.Enabled = _srcDisconnect.Enabled = _conn.Headset != null && SelectedSource() != null;

    private static bool ChangesSlider(Keys key) =>
        key is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown;

    private void OnUi(Action a)
    {
        if (IsDisposed) return;
        if (InvokeRequired) { try { BeginInvoke(a); } catch (InvalidOperationException) { } }
        else a();
    }

    // ------------------------------------------------------------------ Icône

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    /// <summary>Icône 32 px : un arceau de casque, avec le pourcentage de batterie quand il est connu.</summary>
    private static Icon MakeIcon(int? battery) { var i = MakeIcon(battery, out _); return i; }

    private static Icon MakeIcon(int? battery, out IntPtr handle)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);
            var color = battery is null ? Color.Gray : battery <= 15 ? Color.FromArgb(196, 43, 28) : Color.FromArgb(0, 95, 184);
            if (battery is int b)
            {
                using var brush = new SolidBrush(color);
                g.FillEllipse(brush, 0, 0, 31, 31);
                using var font = new Font("Segoe UI", b >= 100 ? 11f : 14f, FontStyle.Regular, GraphicsUnit.Pixel);
                var text = b.ToString();
                var size = g.MeasureString(text, font);
                g.DrawString(text, font, Brushes.White, (32 - size.Width) / 2, (32 - size.Height) / 2);
            }
            else
            {
                using var pen = new Pen(color, 3f);
                g.DrawArc(pen, 5, 4, 22, 22, 180, 180);
                using var brush = new SolidBrush(color);
                g.FillRectangle(brush, 3, 15, 6, 11);
                g.FillRectangle(brush, 23, 15, 6, 11);
            }
        }
        handle = bmp.GetHicon();
        return Icon.FromHandle(handle); // le handle est libéré au remplacement suivant

    }
}
