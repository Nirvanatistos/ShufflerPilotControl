using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ShufflerPilotControl.Models;
using ShufflerPilotControl.Services;
using Microsoft.Win32;
using I18n = ShufflerPilotControl.Services.Localization;

namespace ShufflerPilotControl;

public partial class MainWindow : Window
{
    private readonly ConfigStore _store = new();
    private readonly BizHawkService _bizhawk;
    private readonly TikTokBridgeService _tiktok;
    private readonly GitHubUpdaterService _updater;

    private AppConfig _cfg = new();
    private GamesCatalog _gamesCatalog = new();
    private TikTokGiftsCatalog _giftsCatalog = new();
    private List<RomScanItem> _scannedRoms = new();
    private List<GitHubReleaseInfo> _releases = new();
    private GitHubReleaseInfo? _latestAvailableRelease;

    private readonly ObservableCollection<ChatFeedEntry> _chatFeed = new();
    private readonly ObservableCollection<GiftRuleViewModel> _ruleViewModels = new();
    private readonly Dictionary<string, DateTime> _ruleCooldowns = new();
    private readonly Dictionary<string, CheckBox> _pluginCheckboxes = new(StringComparer.OrdinalIgnoreCase);

    private readonly DispatcherTimer _statusTimer;
    private bool _isInitializing = true;
    private bool _tikTokConnected;
    private bool _embeddedSession;
    private bool _updateInProgress;
    private bool _sessionStarted;
    private DateTime _launchTime;
    private int? _lastEffectCommand;
    private string _lastEffectName = "";

    public string CurrentVersion { get; } =
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";

    public MainWindow()
    {
        InitializeComponent();

        _bizhawk = new BizHawkService(_store);
        _tiktok = new TikTokBridgeService(_store);
        _updater = new GitHubUpdaterService(_store);

        ListChatFeed.ItemsSource = _chatFeed;
        ListGiftRules.ItemsSource = _ruleViewModels;

        _tiktok.OnEvent += OnTikTokBridgeEvent;

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _statusTimer.Tick += StatusTimer_Tick;

        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
        SizeChanged += (_, _) => { if (!_isInitializing) UpdatePanelVisibility(); };
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _cfg = _store.LoadConfig();
        _gamesCatalog = _store.LoadGamesCatalog();
        _giftsCatalog = _store.LoadGiftsCatalog();

        LoadLogoImage();
        TxtVersionBadge.Text = $"v{CurrentVersion}";
        ApplyConfigToUi();
        PopulatePluginsAndGifts();
        ScanRoms();
        ApplyLocalization();

        _isInitializing = false;
        _statusTimer.Start();

        var updateMarker = Path.Combine(_store.ConfigDir, "update-from.txt");
        var previousVersion = _cfg.LastSeenVersion;
        var showNotes = App.ShowChangelogOnStart;
        try
        {
            if (File.Exists(updateMarker))
            {
                previousVersion = File.ReadAllText(updateMarker).Trim();
                File.Delete(updateMarker);
                showNotes = true;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        if (_cfg.LastSeenVersion != CurrentVersion)
        {
            _cfg.LastSeenVersion = CurrentVersion;
            _store.SaveConfig(_cfg);
        }
        if (showNotes)
        {
            ShowPostUpdateChangelog(previousVersion);
        }
        else if (_cfg.AutoCheckUpdates)
        {
            ContentRendered += CheckUpdatesOnStartup;
        }
    }

    private async void CheckUpdatesOnStartup(object? sender, EventArgs e)
    {
        ContentRendered -= CheckUpdatesOnStartup;
        await CheckUpdatesAsync(silent: true);
    }

    private async void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_updateInProgress || _finishingSession)
        {
            e.Cancel = true;
            return;
        }
        if (!_closeApproved && _workingSession != null)
        {
            e.Cancel = true;
            var answer = MessageBoxResult.No;
            if (!_configuringControls && HasActiveGame())
            {
                answer = MessageBox.Show(this, "Hay una partida en curso. ¿Quieres guardarla antes de salir?",
                    "Cerrar ShufflerPilotControl", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes);
            }
            if (answer == MessageBoxResult.Cancel) return;
            // Let the first Closing event finish before closing again.
            await Dispatcher.Yield();
            if (!await FinishSessionAsync(answer == MessageBoxResult.Yes)) return;
            _closeApproved = true;
            Close();
            return;
        }
        _statusTimer.Stop();
        SaveUiToConfig();
        _tiktok.Dispose();
        _bizhawk.Dispose();
    }

    private void LoadLogoImage()
    {
        try
        {
            var icoPath = Path.Combine(_store.AppRoot, "assets", "icon.png");
            if (!File.Exists(icoPath))
                icoPath = Path.GetFullPath(Path.Combine(_store.AppRoot, "..", "src", "assets", "icon.png"));
            if (File.Exists(icoPath))
            {
                var bmp = new BitmapImage(new Uri(icoPath, UriKind.Absolute));
                ImgLogo.Source = bmp;
                Icon = bmp;
            }
        }
        catch { }
    }

    private void ApplyConfigToUi()
    {
        TxtTikTokUser.Text = _cfg.TikTokUsername;
        ChkOsdAlerts.IsChecked = _cfg.ShowOsdAlerts;
        ChkAutoTestEffects.IsChecked = _cfg.AutoTestEffects;

        TxtMinSwap.Text = _cfg.Shuffler.MinSwapSeconds.ToString();
        TxtMaxSwap.Text = _cfg.Shuffler.MaxSwapSeconds.ToString();
        CmbSwapOrder.SelectedIndex = _cfg.Shuffler.RandomOrder ? 0 : 1;
        ChkAutoShuffle.IsChecked = _cfg.Shuffler.AutoShuffle;
        ChkSoundCountdown.IsChecked = _cfg.Shuffler.SoundCountdown;

        ChkCountdown.IsChecked = _cfg.Shuffler.ShowCountdown;
        CmbCompleteHotkey.Text = _cfg.Shuffler.CompleteHotkey;
        CmbObsOutput.SelectedIndex = Math.Clamp(_cfg.Shuffler.OutputFilesMode, 0, 2);


        CmbLanguage.SelectedIndex = _cfg.Language == "en" ? 1 : 0;
        LoadSetupOptions();
        LoadSessionOptions();
        UpdatePanelVisibility();
        RefreshRulesList();
    }

    private void SaveUiToConfig()
    {
        if (_isInitializing) return;
        _cfg.TikTokUsername = TxtTikTokUser.Text.Trim().TrimStart('@');
        _cfg.ShowOsdAlerts = ChkOsdAlerts.IsChecked == true;

        if (int.TryParse(TxtMinSwap.Text, out int minS)) _cfg.Shuffler.MinSwapSeconds = Math.Max(1, minS);
        if (int.TryParse(TxtMaxSwap.Text, out int maxS)) _cfg.Shuffler.MaxSwapSeconds = Math.Max(1, maxS);

        _cfg.Shuffler.RandomOrder = CmbSwapOrder.SelectedIndex == 0;
        _cfg.Shuffler.AutoShuffle = ChkAutoShuffle.IsChecked == true;
        _cfg.Shuffler.SoundCountdown = ChkSoundCountdown.IsChecked == true;
        _cfg.Shuffler.CompleteHotkey = string.IsNullOrWhiteSpace(CmbCompleteHotkey.Text) ? "Ctrl+Shift+End" : CmbCompleteHotkey.Text.Trim();
        _cfg.Shuffler.ShowCountdown = ChkCountdown.IsChecked == true;
        _cfg.Shuffler.OutputFilesMode = Math.Clamp(CmbObsOutput.SelectedIndex, 0, 2);

        if (_pluginCheckboxes.Count > 0)
        {
            _cfg.Shuffler.EnabledPlugins = _pluginCheckboxes
                .Where(kv => kv.Value.IsChecked == true)
                .Select(kv => kv.Key)
                .ToList();
            if (!_cfg.Shuffler.EnabledPlugins.Contains("shufflerpilotcontrol", StringComparer.OrdinalIgnoreCase))
                _cfg.Shuffler.EnabledPlugins.Add("shufflerpilotcontrol");
        }


        _store.SaveConfig(_cfg);
    }

    private void ApplyLocalization()
    {
        var l = _cfg.Language;
        TabLiveItem.Header = l == "en" ? "Home" : "Inicio";
        TabShufflerItem.Header = l == "en" ? "Games" : "Juegos";
        TabGiftsItem.Header = I18n.T("TabGifts", l);
        TabSimulatorItem.Header = I18n.T("TabSimulator", l);
        TabSettingsItem.Header = I18n.T("TabSettings", l);

        BtnStopBizHawk.Content = I18n.T("BtnStopBizHawk", l);
        UpdateContinueButton();
        BtnStopGame.Content = l == "en" ? "⏹ Stop" : "⏹ Detener";
        BtnToggleChat.Content = I18n.T("BtnToggleChat", l);
        BtnToggleConfig.Content = I18n.T("BtnToggleConfig", l);
        BtnConnectTikTok.Content = _tikTokConnected
            ? I18n.T("BtnDisconnectTikTok", l)
            : I18n.T("BtnConnectTikTok", l);

        LblCurrentGameTitle.Text = I18n.T("LblCurrentGame", l);
        LblNextSwapTitle.Text = I18n.T("LblNextSwap", l);
        LblTotalSwapsTitle.Text = I18n.T("LblTotalSwaps", l);
        LblSpeedTitle.Text = I18n.T("LblSpeed", l);
        BtnForceSwap.Content = I18n.T("BtnForceSwap", l);
        BtnPause.Content = I18n.T("BtnPause", l);
        BtnResetSpeed.Content = I18n.T("BtnResetSpeed", l);
        BtnMarkComplete.Content = I18n.T("BtnMarkComplete", l);

        BtnAddRoms.Content = I18n.T("BtnAddRoms", l);
        BtnOpenRoms.Content = I18n.T("BtnOpenRoms", l);
        BtnRefreshRoms.Content = I18n.T("BtnRefreshRoms", l);
        BtnApplyLive.Content = I18n.T("BtnApplyLive", l);
        BtnResetStates.Content = I18n.T("BtnResetStates", l);

        LblGiftsHeader.Text = I18n.T("LblGiftsHeader", l);
        BtnLoadPresets.Content = I18n.T("BtnLoadPresets", l);
        LblSimHeader.Text = I18n.T("LblSimHeader", l);
        BtnSendSimGift.Content = I18n.T("BtnSendSimGift", l);
        BtnSendSimChat.Content = I18n.T("BtnSendSimChat", l);
        LblLanguage.Text = I18n.T("LblLanguage", l);
        LblUpdates.Text = I18n.T("LblUpdates", l);
        BtnCheckUpdates.Content = I18n.T("BtnCheckUpdates", l);
        LblChatHeader.Text = I18n.T("LblChatHeader", l);

        PopulateGiftPickers();
        PopulateSimEffectCards();
        RefreshRulesList();
    }

    private void PopulatePluginsAndGifts()
    {
        // Plugins from authorblues/bizhawk-shuffler-2
        PanelShufflerPlugins.Children.Clear();
        _pluginCheckboxes.Clear();
        foreach (var pluginName in _bizhawk.GetAvailablePlugins())
        {
            var chk = new CheckBox
            {
                Content = pluginName,
                Margin = new Thickness(0, 0, 14, 6),
                ToolTip = pluginName == "shufflerpilotcontrol" ? "Conecta la aplicación con el emulador." : "Activa este complemento del shuffler para la próxima partida.",
                IsChecked = _cfg.Shuffler.EnabledPlugins.Contains(pluginName, StringComparer.OrdinalIgnoreCase),
                IsEnabled = !pluginName.Equals("shufflerpilotcontrol", StringComparison.OrdinalIgnoreCase)
            };
            if (pluginName.Equals("shufflerpilotcontrol", StringComparison.OrdinalIgnoreCase))
                chk.IsChecked = true;
            _pluginCheckboxes[pluginName] = chk;
            PanelShufflerPlugins.Children.Add(chk);
        }

        PopulateGiftPickers();
    }

    private void PopulateGiftPickers()
    {
        RefreshGiftPickerOptions();
        RefreshRuleEffectOptions();

        CmbSimGift.Items.Clear();
        foreach (var name in GiftNames()) CmbSimGift.Items.Add(name);
        if (CmbSimGift.Items.Count > 0) CmbSimGift.SelectedIndex = 0;
    }

    private void RefreshGiftPickerOptions()
    {
        var lang = _cfg.Language;
        var mode = (CmbRuleMatchType.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ExactGift";
        CmbRuleGiftPicker.IsTextSearchEnabled = mode != "ExactGift";
        _giftSearchPrefix = "";
        CmbRuleGiftPicker.Items.Filter = null;
        CmbRuleGiftPicker.Items.Clear();

        if (mode == "ExactGift")
        {
            foreach (var name in GiftNames()) CmbRuleGiftPicker.Items.Add(name);
            if (CmbRuleGiftPicker.Items.Count > 0) CmbRuleGiftPicker.SelectedIndex = 0;
        }
        else if (mode == "CoinTier")
        {
            foreach (var tier in _giftsCatalog.CoinTiers)
            {
                CmbRuleGiftPicker.Items.Add(new ComboBoxItem
                {
                    Content = lang == "en" ? tier.LabelEn : tier.LabelEs,
                    Tag = tier
                });
            }
            if (CmbRuleGiftPicker.Items.Count > 0) CmbRuleGiftPicker.SelectedIndex = 0;
        }
        else if (mode == "AnyGift")
        {
            CmbRuleGiftPicker.Text = lang == "en" ? "Any Gift" : "Cualquier Regalo";
        }
        else if (mode == "ChatCommand")
        {
            CmbRuleGiftPicker.Items.Add("!swap");
            CmbRuleGiftPicker.Items.Add("!turbo");
            CmbRuleGiftPicker.Text = "!swap";
        }
    }

    private void RefreshRuleEffectOptions()
    {
        CmbRuleEffectPicker.Items.Clear();
        foreach (var eff in _gamesCatalog.UniversalEffects)
        {
            CmbRuleEffectPicker.Items.Add(new ComboBoxItem
            {
                Content = $"{eff.Icon} {eff.GetName(_cfg.Language)}",
                Tag = eff.Id
            });
        }
        if (CmbRuleEffectPicker.Items.Count > 0) CmbRuleEffectPicker.SelectedIndex = 0;
    }

    private EffectDefinition? FindEffect(string effectId) =>
        _gamesCatalog.UniversalEffects.FirstOrDefault(effect => effect.Id == effectId);

    private void PopulateSimEffectCards()
    {
        PanelSimEffectCards.Children.Clear();
        foreach (var eff in _gamesCatalog.UniversalEffects)
        {
            var btn = new Button
            {
                Content = $"{eff.Icon} {eff.GetName(_cfg.Language)}",
                Style = (Style)FindResource("ModernButton"),
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(10, 7, 10, 7),
                ToolTip = eff.GetDesc(_cfg.Language)
            };
            btn.Click += (_, _) => TestEffect(eff, "Simulador");
            PanelSimEffectCards.Children.Add(btn);
        }
    }

    private void ScanRoms()
    {
        var selected = (ListRoms.SelectedItem as RomScanItem)?.FileName;
        TxtRomsPath.Text = _store.GamesDir;
        _scannedRoms = RomValidator.ScanDirectory(_store.GamesDir, _gamesCatalog, _cfg.Language, Path.Combine(_store.BizHawkDir, "gamedb"));
        ApplyGameVerification();
        ListRoms.ItemsSource = null;
        ListRoms.ItemsSource = _scannedRoms;
        ListRoms.SelectedItem = _scannedRoms.FirstOrDefault(game =>
            game.FileName.Equals(selected, StringComparison.OrdinalIgnoreCase));
        UpdateRotationButton();
        UpdateSetupStatus();
    }

    private void RefreshRulesList()
    {
        _ruleViewModels.Clear();
        foreach (var r in _cfg.GiftRules)
        {
            var eff = FindEffect(r.EffectId);
            var effName = eff != null ? $"{eff.Icon} {ConfiguredEffectName(eff, r)}" : r.EffectId;

            string trigger = r.MatchType switch
            {
                RuleMatchType.ExactGift => $"🎁 {r.GiftName}",
                RuleMatchType.CoinTier => $"🪙 {r.MinCoins}-{r.MaxCoins}",
                RuleMatchType.AnyGift => "✨ Cualquier Regalo",
                RuleMatchType.ChatCommand => $"💬 {r.ChatCommand}",
                _ => r.GiftName
            };

            _ruleViewModels.Add(new GiftRuleViewModel
            {
                Id = r.Id,
                Enabled = r.Enabled,
                Rule = r,
                CanAdjustEffect = EffectValue(eff, "durationSeconds") != null,
                TriggerSummary = trigger,
                EffectSummary = r.MatchType != RuleMatchType.ChatCommand && EffectValue(eff, "durationSeconds") != null
                    ? $"{effName} · Acumula" : $"{effName} ({r.CooldownSeconds}s CD)"
            });
        }
    }

    private async void StatusTimer_Tick(object? sender, EventArgs e)
    {
        if (_finishingSession) return;
        var l = _cfg.Language;
        bool emuOn = _bizhawk.IsRunning;
        UpdateRotationButton();
        UpdateSetupButtons();
        BtnStopBizHawk.IsEnabled = emuOn;
        BtnPlay.Visibility = emuOn ? Visibility.Collapsed : Visibility.Visible;
        BtnStopGame.Visibility = emuOn ? Visibility.Visible : Visibility.Collapsed;
        SessionControls.IsEnabled = !emuOn;
        BtnSessionPause.Visibility = emuOn && _probeGames == null && !_configuringControls ? Visibility.Visible : Visibility.Collapsed;
        if (_embeddedSession && !emuOn)
        {
            if (_workingSession != null && !await FinishSessionAsync(save: _sessionStarted && !_configuringControls))
                return;
            ResetGameLayout();
        }
        else if (_embeddedSession)
        {
            if (!_bizhawk.AttachTo(GameHost) && DateTime.UtcNow - _launchTime > TimeSpan.FromSeconds(15))
            {
                BtnStopBizHawk_Click(this, new RoutedEventArgs());
                MessageBox.Show(l == "en" ? "The game window could not be attached." : "No se pudo integrar la ventana del juego.");
                return;
            }
        }

        TxtBizHawkStatus.Text = I18n.T(emuOn ? "StatusBizHawkOn" : "StatusBizHawkOff", l);
        PillBizHawk.Background = new SolidColorBrush(emuOn ? Color.FromRgb(20, 83, 45) : Color.FromRgb(63, 29, 43));
        TxtBizHawkStatus.Foreground = new SolidColorBrush(emuOn ? Color.FromRgb(134, 239, 172) : Color.FromRgb(253, 164, 175));

        if (_probeGames != null) { BtnMarkComplete.Visibility = Visibility.Collapsed; PollGameProbe(); return; }
        BtnForceSwap.IsEnabled = emuOn && _cfg.EnableShuffler;
        var st = _bizhawk.ReadStatus();
        BtnMarkComplete.Visibility = emuOn && _cfg.EnableShuffler && !_configuringControls ? Visibility.Visible : Visibility.Collapsed;
        BtnMarkComplete.IsEnabled = emuOn && st is { Running: true, Paused: false, SessionPaused: false } && !_sessionPauseRequested;
        if (st is { Running: true, SystemId: not "NULL" }) _sessionStarted = true;
        if (_embeddedSession && (File.Exists(_bizhawk.StartupErrorFile) ||
            (!_sessionStarted && DateTime.UtcNow - _launchTime > TimeSpan.FromSeconds(20))))
        {
            string message = File.Exists(_bizhawk.StartupErrorFile)
                ? File.ReadAllText(_bizhawk.StartupErrorFile)
                : l == "en" ? "The shuffler did not start a game." : "El shuffler no pudo iniciar un juego.";
            BtnStopBizHawk_Click(this, new RoutedEventArgs());
            MessageBox.Show(message, "ShufflerPilotControl", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        if (st != null && emuOn)
        {
            if (_lastEffectCommand is int id && st.LastCommandId >= id)
            {
                _lastEffectCommand = null;
                if (st.LastCommandId == id)
                {
                    TxtSimResult.Text = st.LastCommandError switch
                    {
                        "" => l == "en" ? $"Processed · {_lastEffectName}" : $"Procesado · {_lastEffectName}",
                        "rom_changed" => "El juego cambió. El efecto anterior se canceló.",
                        _ => st.LastCommandError
                    };
                    if (!string.IsNullOrWhiteSpace(st.LastCommandDetail))
                        TxtSimResult.Text += $" · {st.LastCommandDetail}";
                    TxtLatestAlertEffect.Text = TxtSimResult.Text;
                    if (st.LastCommandError.Length > 0) TxtLatestAlertEffect.Text = TxtSimResult.Text;
                    ReportAutoTestResult(id, TxtSimResult.Text);
                }
            }
            BtnConfirmControls.Content = $"Confirmar controles · {st.SystemId}";
            TxtLastPlayerButton.Text = string.IsNullOrEmpty(st.LastPlayerButton)
                ? "Jugador 1 · pulsa un botón en el juego" : $"Jugador 1 · último botón recibido: {st.LastPlayerButton}";
            TxtLiveGame.Text = string.IsNullOrWhiteSpace(st.CurrentGame) ? st.RomName : $"{st.CurrentGame} ({st.SystemId})";
            if (!_cfg.Shuffler.ShowCountdown || st.RemainingSwapFrames < 0)
                TxtLiveCountdown.Text = "∞";
            else
            {
                double secs = st.RemainingSwapFrames / 60.0;
                TxtLiveCountdown.Text = $"{secs:0.0}s";
            }
            TxtLiveSwaps.Text = $"{st.TotalSwaps} (✅ {st.CompletedCount})";
            TxtLiveSpeed.Text = st.Paused ? "PAUSED" : $"{st.SpeedPercent}%";
            TxtActiveEffects.Text = st.ActiveEffects.Count > 0
                ? $"Efectos activos: {string.Join(", ", st.ActiveEffects)}"
                : "Efectos activos: ninguno";
            TickAutoTest(st);
            TickSessionOptions(st);
        }
        else if (!emuOn)
        {
            TxtLiveGame.Text = "—";
            TxtLiveCountdown.Text = "—";
        }
    }

    private void OnTikTokBridgeEvent(TikTokBridgeEvent ev)
    {
        Dispatcher.Invoke(() =>
        {
            switch (ev.Type)
            {
                case "status":
                    HandleTikTokStatus(ev);
                    break;
                case "roomUserSeq":
                    PillViewers.Visibility = Visibility.Visible;
                    TxtViewers.Text = $"👁 {ev.Viewers}";
                    break;
                case "chat":
                    AddChatEntry($"💬 {ev.User}: {ev.Comment}", Color.FromRgb(226, 232, 240));
                    DispatchChatCommand(ev.User, ev.Comment);
                    break;
                case "gift":
                    HandleGiftEvent(ev.User, ev.GiftName, ev.Diamonds, ev.DeltaCount, ev.IsCombo, ev.IsFinal, ev.GiftId);
                    break;
                case "follow":
                    AddChatEntry($"➕ {ev.User} comenzó a seguirte", Color.FromRgb(167, 243, 208));
                    break;
                case "share":
                    AddChatEntry($"🔗 {ev.User} compartió el live", Color.FromRgb(147, 197, 253));
                    break;
            }
        });
    }

    private void HandleTikTokStatus(TikTokBridgeEvent ev)
    {
        var l = _cfg.Language;
        if (ev.State == "connected")
        {
            if (!_tikTokConnected)
            {
                TxtViewers.Text = "👁 —";
                PillViewers.Visibility = Visibility.Visible;
            }
            _tikTokConnected = true;
            TxtTikTokStatus.Text = $"{I18n.T("StatusTikTokOn", l)} (@{ev.Username})";
            PillTikTok.Background = new SolidColorBrush(Color.FromRgb(20, 83, 45));
            TxtTikTokStatus.Foreground = new SolidColorBrush(Color.FromRgb(134, 239, 172));
            BtnConnectTikTok.Content = I18n.T("BtnDisconnectTikTok", l);
            TxtLiveReadiness.Text = "Directo detectado. Los regalos con reglas activas pueden activar efectos.";
            AddChatEntry($"🟢 Conectado a @{ev.Username}", Color.FromRgb(74, 222, 128));
        }
        else if (ev.State == "connecting" || ev.State == "reconnecting")
        {
            _tikTokConnected = false;
            TxtViewers.Text = "👁 —";
            PillViewers.Visibility = Visibility.Visible;
            TxtTikTokStatus.Text = I18n.T("StatusTikTokConnecting", l);
            PillTikTok.Background = new SolidColorBrush(Color.FromRgb(113, 63, 18));
            TxtTikTokStatus.Foreground = new SolidColorBrush(Color.FromRgb(253, 224, 71));
        }
        else
        {
            _tikTokConnected = false;
            PillViewers.Visibility = Visibility.Collapsed;
            TxtTikTokStatus.Text = I18n.T("StatusTikTokOff", l);
            PillTikTok.Background = new SolidColorBrush(Color.FromRgb(63, 29, 43));
            TxtTikTokStatus.Foreground = new SolidColorBrush(Color.FromRgb(253, 164, 175));
            BtnConnectTikTok.Content = I18n.T("BtnConnectTikTok", l);
            TxtLiveReadiness.Text = ev.State == "error" ? "No se pudo conectar. Comprueba el usuario y que estés en directo." : "Inicia tu directo antes de conectar.";
            if (!string.IsNullOrWhiteSpace(ev.Message))
                AddChatEntry($"🔴 TikTok: {ev.Message}", Color.FromRgb(252, 165, 165));
        }
    }

    private void HandleGiftEvent(string user, string giftName, int coinsPerGift, int deltaCount, bool isCombo, bool isFinal,
        int giftId = 0, bool simulated = false)
    {
        if (deltaCount <= 0 && (isCombo || !isFinal)) return;
        int count = Math.Max(1, deltaCount);
        AddChatEntry($"🎁 {user} envió {giftName} x{count} ({(long)coinsPerGift * count} 🪙)", Color.FromRgb(253, 186, 116));

        if (!simulated && LearnGift(giftId, giftName, coinsPerGift))
        {
            _store.SaveConfig(_cfg);
            UpdateLearnedGiftPickers();
        }
        var matching = _cfg.GiftRules.Where(r => r.Enabled && MatchesGiftRule(r, giftName, coinsPerGift, giftId)).ToList();
        if (matching.Count == 0)
        {
            TxtLatestAlertTitle.Text = $"🎁 {user} envió {giftName} x{count}";
            TxtLatestAlertEffect.Text = "Sin regla asignada (puedes asignarla en 'Regalos y Efectos')";
            if (simulated) TxtSimResult.Text = TxtLatestAlertEffect.Text;
            return;
        }

        foreach (var rule in matching)
        {
            var eff = FindEffect(rule.EffectId);
            if (eff == null) continue;
            bool stacks = EffectValue(eff, "durationSeconds") != null;
            if (!stacks && !simulated && _ruleCooldowns.TryGetValue(rule.Id, out var until) && DateTime.UtcNow < until)
                continue;

            int times = !stacks && rule.MultiplyByRepeat ? Math.Clamp(count, 1, 6) : 1;
            bool sent = false;
            for (int i = 0; i < times; i++)
            {
                if (!ExecuteEffect(eff, user, rule, stacks ? count : 1)) break;
                sent = true;
            }

            if (!sent) continue;
            if (!stacks && !simulated) _ruleCooldowns[rule.Id] = DateTime.UtcNow.AddSeconds(Math.Max(0, rule.CooldownSeconds));
            TxtLatestAlertTitle.Text = $"🎁 {user} donó {giftName} x{count}";
            TxtLatestAlertEffect.Text = $"⚡ {eff.Icon} {ConfiguredEffectName(eff, rule, stacks ? count : 1)}";
        }
    }

    private static bool SameGiftName(string left, string right) =>
        !string.IsNullOrWhiteSpace(left) && left.Trim().Equals(right.Trim(), StringComparison.OrdinalIgnoreCase);

    private bool MatchesGiftRule(GiftRule rule, string giftName, int coins, int giftId)
    {
        return rule.MatchType switch
        {
            RuleMatchType.AnyGift => true,
            RuleMatchType.ExactGift when rule.GiftId > 0 => giftId == rule.GiftId ||
                (giftId <= 0 && ResolveGift(giftName, coins: coins)?.Id == rule.GiftId),
            RuleMatchType.ExactGift when rule.ExactGiftCoins is int price => coins == price &&
                (SameGiftName(rule.GiftName, giftName) || _giftsCatalog.Gifts.Any(gift => gift.Coins == price &&
                    (SameGiftName(gift.NameEs, rule.GiftName) && MatchesCapturedGiftName(gift.NameEn, giftName) ||
                     SameGiftName(gift.NameEn, rule.GiftName) && MatchesCapturedGiftName(gift.NameEs, giftName)))),
            RuleMatchType.ExactGift => SameGiftName(rule.GiftName, giftName) ||
                (ResolveGift(rule.GiftName) is { Id: 0 } reference &&
                    (SameGiftName(reference.NameEs, giftName) || SameGiftName(reference.NameEn, giftName))) ||
                (giftId > 0 && GiftOptions().Any(gift => gift.Id == giftId &&
                    (SameGiftName(rule.GiftName, gift.NameEs) || SameGiftName(rule.GiftName, gift.NameEn)))),
            RuleMatchType.CoinTier => coins >= rule.MinCoins && coins <= rule.MaxCoins,
            _ => false
        };
    }

    private void DispatchChatCommand(string user, string comment, bool simulated = false)
    {
        var cmdText = comment.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        if (string.IsNullOrEmpty(cmdText)) return;

        foreach (var rule in _cfg.GiftRules.Where(r => r.Enabled && r.MatchType == RuleMatchType.ChatCommand))
        {
            if (!cmdText.Equals(rule.ChatCommand, StringComparison.OrdinalIgnoreCase)) continue;
            if (!simulated && _ruleCooldowns.TryGetValue(rule.Id, out var until) && DateTime.UtcNow < until) continue;

            var eff = FindEffect(rule.EffectId);
            if (eff == null) continue;

            if (!ExecuteEffect(eff, user, rule)) continue;
            if (!simulated) _ruleCooldowns[rule.Id] = DateTime.UtcNow.AddSeconds(Math.Max(0, rule.CooldownSeconds));
            TxtLatestAlertTitle.Text = $"💬 {user} usó {cmdText}";
            TxtLatestAlertEffect.Text = $"⚡ {eff.Icon} {ConfiguredEffectName(eff, rule)}";
        }
    }

    private bool ExecuteEffect(EffectDefinition eff, string donor, GiftRule? rule = null, int giftCount = 1)
    {
        var status = _bizhawk.ReadStatus();
        string? error = null;
        bool en = _cfg.Language == "en";
        if (_configuringControls || _probeGames != null)
            error = "Termina la prueba de preparación antes de enviar efectos.";
        else if (!IsEffectEnabled(eff))
            error = en ? "This type of effect is disabled." : "Este tipo de efecto está desactivado en Inicio.";
        else if (!_bizhawk.IsRunning || status is not { Running: true } || status.SystemId == "NULL")
            error = en ? "Start a game to send effects." : "Inicia un juego para enviar efectos.";
        var effectName = ConfiguredEffectName(eff, rule, giftCount);
        var payload = new Dictionary<string, object>(eff.Command)
        {
            ["banner"] = $"{donor}: {effectName}"
        };
        if (giftCount > 1) payload["giftCount"] = giftCount;
        if (rule?.DurationSeconds is int duration && EffectValue(eff, "durationSeconds") != null)
            payload["durationSeconds"] = Math.Clamp(duration, 1, EffectDurationLimit(eff));
        if (rule?.SpeedPercent is int speed && EffectValue(eff, "percent") != null)
            payload["percent"] = Math.Clamp(speed, 10, 500);
        if (status != null && !string.IsNullOrEmpty(status.RomHash)) payload["rom_hash"] = status.RomHash;
        if (error == null)
        {
            try
            {
                if (_bizhawk.SendCommand(payload) is int id)
                {
                    _lastEffectCommand = id;
                    _lastEffectName = effectName;
                    TxtSimResult.Text = en ? $"Sent to game · {effectName}" : $"Enviado al juego · {effectName}";
                    return true;
                }
                error = en ? "The game stopped." : "El juego se detuvo.";
            }
            catch (IOException ex) { error = ex.Message; }
            catch (UnauthorizedAccessException ex) { error = ex.Message; }
        }
        TxtSimResult.Text = error;
        TxtLatestAlertEffect.Text = error;
        return false;
    }

    private void AddChatEntry(string text, Color color)
    {
        _chatFeed.Add(new ChatFeedEntry
        {
            DisplayText = $"[{DateTime.Now:HH:mm:ss}] {text}",
            ColorBrush = new SolidColorBrush(color)
        });
        while (_chatFeed.Count > 250)
            _chatFeed.RemoveAt(0);
        if (ListChatFeed.Items.Count > 0)
            ListChatFeed.ScrollIntoView(ListChatFeed.Items[^1]);
    }

    // ---------------- BUTTON HANDLERS ----------------

    private void BtnStartBizHawk_Click(object sender, RoutedEventArgs e) => StartGame();

    private async void StartGame(string? firstGame = null, bool showPanel = false, bool controlsOnly = false,
        bool fresh = false, string? sessionName = null)
    {
        if (_bizhawk.IsRunning || _importing || _workingSession != null) return;
        SaveUiToConfig();
        ScanRoms();
        var games = IncludedGames();
        if (controlsOnly)
            games = games.Where(game => game.FileName == firstGame && game.ActualSystem.Length != 0).ToList();
        else if (GetSetupIssue() is string issue)
        {
            MainTabs.SelectedItem = TabLiveItem;
            TxtSetupStatus.Text = issue;
            return;
        }
        if (games.Count == 0)
        {
            _cfg.ShowConfigPanel = true;
            UpdatePanelVisibility();
            MessageBox.Show(I18n.T("NoRomsHint", _cfg.Language), "ShufflerPilotControl", MessageBoxButton.OK, MessageBoxImage.Information);
            MainTabs.SelectedIndex = 1;
            return;
        }

        try
        {
            _configuringControls = controlsOnly;
            _sessionToReplace = !controlsOnly && !fresh && _bizhawk.HasSession(_cfg.SavedSession) ? _cfg.SavedSession : null;
            _newSessionName = string.IsNullOrWhiteSpace(sessionName) ? null : sessionName;
            _workingSession = _bizhawk.CreateWorkingSession(_sessionToReplace);
            _bizhawk.Launch(_cfg, games, firstGame: firstGame, sessionOverride: _workingSession, controlsOnly: controlsOnly);
            _launchTime = DateTime.UtcNow;
            _embeddedSession = true;
            _cfg.ShowConfigPanel = showPanel;
            UpdatePanelVisibility();
            StatusTimer_Tick(null, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            await FinishSessionAsync(save: false);
            MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void BtnStopBizHawk_Click(object sender, RoutedEventArgs e)
    {
        if (!await FinishSessionAsync(save: HasActiveGame() && !_configuringControls && _probeGames == null)) return;
        ResetGameLayout();
        StatusTimer_Tick(null, EventArgs.Empty);
    }

    private bool HasActiveGame() =>
        _sessionStarted || _bizhawk.ReadStatus() is { Running: true, SystemId: not "NULL" };

    private void ResetGameLayout()
    {
        _embeddedSession = false;
        ResetSessionControls();
        ResetAutoTest();
        TxtLastPlayerButton.Text = "Jugador 1 · pulsa un botón en el juego";
        _sessionStarted = false;
        _probeGames = null;
        BtnConfirmControls.Content = "Configurar controles";
        _lastEffectCommand = null;
        _cfg.ShowConfigPanel = true;
        UpdatePanelVisibility();
    }

    private void BtnToggleChat_Click(object sender, RoutedEventArgs e)
    {
        _cfg.ShowChatPanel = !_cfg.ShowChatPanel;
        UpdatePanelVisibility();
    }

    private void BtnToggleConfig_Click(object sender, RoutedEventArgs e)
    {
        _cfg.ShowConfigPanel = !_cfg.ShowConfigPanel;
        UpdatePanelVisibility();
    }

    private void UpdatePanelVisibility()
    {
        bool showSettings = !_embeddedSession || _cfg.ShowConfigPanel;
        ColConfig.Width = new GridLength(3, GridUnitType.Star);
        ColSplitter.Width = _cfg.ShowChatPanel ? new GridLength(10) : new GridLength(0);
        ColChat.Width = new GridLength(_cfg.ShowChatPanel ? Math.Clamp(ActualWidth * 0.24, 140, 440) : 0);
        GamePanel.Visibility = _embeddedSession ? Visibility.Visible : Visibility.Collapsed;
        GameRow.Height = _embeddedSession ? new GridLength(3, GridUnitType.Star) : new GridLength(0);
        SettingsRow.Height = showSettings ? new GridLength(2, GridUnitType.Star) : new GridLength(0);
        MainTabs.Visibility = showSettings ? Visibility.Visible : Visibility.Collapsed;
        BtnToggleConfig.IsEnabled = _embeddedSession;
        PanelChat.Visibility = _cfg.ShowChatPanel ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BtnQuickLang_Click(object sender, RoutedEventArgs e)
    {
        _cfg.Language = _cfg.Language == "es" ? "en" : "es";
        CmbLanguage.SelectedIndex = _cfg.Language == "en" ? 1 : 0;
        LoadSetupOptions();
        ApplyLocalization();
        ScanRoms();
        SaveUiToConfig();
    }

    private void CmbLanguage_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        _cfg.Language = CmbLanguage.SelectedIndex == 1 ? "en" : "es";
        ApplyLocalization();
        ScanRoms();
        SaveUiToConfig();
    }

    private void BtnConnectTikTok_Click(object sender, RoutedEventArgs e)
    {
        if (_tikTokConnected)
        {
            _tiktok.Disconnect();
            return;
        }
        SaveUiToConfig();
        if (GetSetupIssue() is string missing)
        {
            TxtLiveReadiness.Text = missing;
            return;
        }
        if (string.IsNullOrWhiteSpace(_cfg.TikTokUsername))
        {
            MessageBox.Show(_cfg.Language == "en" ? "Enter a TikTok username." : "Escribe tu usuario de TikTok.", "ShufflerPilotControl");
            return;
        }
        try { _tiktok.Connect(_cfg.TikTokUsername); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "TikTok Error", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void BtnForceSwap_Click(object sender, RoutedEventArgs e) =>
        _bizhawk.SendCommand(new Dictionary<string, object> { ["action"] = "force_swap", ["banner"] = "Shuffler: Cambio manual" });

    private void BtnPause_Click(object sender, RoutedEventArgs e) => ToggleSessionPause();

    private void BtnResetSpeed_Click(object sender, RoutedEventArgs e) =>
        _bizhawk.SendCommand(new Dictionary<string, object> { ["action"] = "set_speed", ["percent"] = 100, ["durationSeconds"] = 0 });

    private void BtnMarkComplete_Click(object sender, RoutedEventArgs e)
    {
        if (!_cfg.EnableShuffler || _bizhawk.ReadStatus() is not { Running: true, Paused: false, SessionPaused: false } game)
            return;

        var name = string.IsNullOrWhiteSpace(game.RomName) ? game.CurrentGame : game.RomName;
        if (MessageBox.Show(this, $"¿Dar por cumplida la meta de {name}? El juego saldrá de la rotación de esta partida.",
            "Meta cumplida", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        _bizhawk.SendCommand(new()
        {
            ["action"] = "mark_complete", ["rom_hash"] = game.RomHash,
            ["target_game"] = game.CurrentGame, ["banner"] = $"Meta cumplida · {name}"
        });
    }

    private void OpenSettingsSection_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string title }) return;
        ShowSettingsSection(title, title == "Apariencia y mandos" ? AppearanceSettings : VersionSettings);
    }

    private void ShowSettingsSection(string title, Border card)
    {
        if (card.Parent is not Panel parent) return;
        int index = parent.Children.IndexOf(card);
        parent.Children.RemoveAt(index);
        card.Visibility = Visibility.Visible;
        var scroll = new ScrollViewer { Content = card, Padding = new Thickness(18), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        scroll.SetResourceReference(BackgroundProperty, "BgPanel");
        var dialog = new Window
        {
            Owner = this, Title = title, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false, Width = Math.Min(620, ActualWidth - 28), Height = Math.Min(440, ActualHeight - 28),
            Content = scroll
        };
        try { dialog.ShowDialog(); }
        finally
        {
            scroll.Content = null;
            card.Visibility = Visibility.Collapsed;
            parent.Children.Insert(index, card);
        }
    }

    private void ChkOsdAlerts_Changed(object sender, RoutedEventArgs e) => SaveUiToConfig();

    private async void BtnAddRoms_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Multiselect = true,
            Title = _cfg.Language == "en" ? "Select ROM files" : "Selecciona archivos ROM",
            Filter = $"Juegos y discos|{GameImport.FilePatterns}|Todos los archivos|*.*"
        };
        if (dlg.ShowDialog() == true)
        {
            await CopyRomsToFolderAsync(dlg.FileNames);
        }
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            await CopyRomsToFolderAsync(files);
    }

    private void BtnOpenRoms_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_store.GamesDir);
        Process.Start(new ProcessStartInfo { FileName = _store.GamesDir, UseShellExecute = true });
    }

    private void BtnRefreshRoms_Click(object sender, RoutedEventArgs e) => ScanRoms();

    private void BtnApplyLive_Click(object sender, RoutedEventArgs e)
    {
        SaveUiToConfig();
        _bizhawk.WriteShufflerConfigLua(_cfg);
        _bizhawk.UpdateShufflerLive(_cfg.Shuffler, _cfg.EnableShuffler);
        AddChatEntry("⚙️ Configuración de Shuffler guardada y aplicada en vivo", Color.FromRgb(56, 189, 248));
    }

    private void BtnResetStates_Click(object sender, RoutedEventArgs e)
    {
        if (_bizhawk.IsRunning)
        {
            MessageBox.Show(_cfg.Language == "en" ? "Stop BizHawk before clearing savestates." : "Detén BizHawk antes de borrar los savestates.");
            return;
        }
        _bizhawk.ClearSavestates(_cfg.SavedSession);
        UpdateContinueButton();
        MessageBox.Show(_cfg.Language == "en" ? "Savestates cleared." : "Savestates eliminados.");
    }

    private void CmbRuleMatchType_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        RefreshGiftPickerOptions();
        UpdateComboOptions();
    }

    private void BtnAddRule_Click(object sender, RoutedEventArgs e)
    {
        var modeStr = (CmbRuleMatchType.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "ExactGift";
        var effectId = (CmbRuleEffectPicker.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        if (string.IsNullOrEmpty(effectId)) return;

        var rule = new GiftRule
        {
            EffectId = effectId,
            DurationSeconds = _draftEffectSettings.DurationSeconds,
            SpeedPercent = _draftEffectSettings.SpeedPercent,
            CooldownSeconds = int.TryParse(TxtRuleCooldown.Text, out int cd) ? Math.Max(0, cd) : 3,
            MultiplyByRepeat = ChkRuleMultiply.IsChecked == true
        };

        if (modeStr == "ExactGift")
        {
            rule.MatchType = RuleMatchType.ExactGift;
            var selectedGift = ReadGiftPicker(CmbRuleGiftPicker.Text);
            rule.GiftName = selectedGift == null ? CmbRuleGiftPicker.Text.Trim() : GiftName(selectedGift);
            if (string.IsNullOrEmpty(rule.GiftName)) return;
            rule.GiftId = ReadGiftId(rule.GiftName);
            if (rule.GiftId == 0) rule.GiftId = (selectedGift ?? ResolveGift(rule.GiftName))?.Id ?? 0;
            if (selectedGift is { Id: 0, Coins: > 0 }) rule.ExactGiftCoins = selectedGift.Coins;
        }
        else if (modeStr == "CoinTier")
        {
            rule.MatchType = RuleMatchType.CoinTier;
            if (CmbRuleGiftPicker.SelectedItem is ComboBoxItem ci && ci.Tag is CoinTierInfo tier)
            {
                rule.MinCoins = tier.MinCoins;
                rule.MaxCoins = tier.MaxCoins;
            }
            else
            {
                rule.MinCoins = 1;
                rule.MaxCoins = 100;
            }
        }
        else if (modeStr == "AnyGift")
        {
            rule.MatchType = RuleMatchType.AnyGift;
        }
        else if (modeStr == "ChatCommand")
        {
            rule.MatchType = RuleMatchType.ChatCommand;
            rule.ChatCommand = CmbRuleGiftPicker.Text.Trim();
            if (string.IsNullOrEmpty(rule.ChatCommand)) return;
        }

        _cfg.GiftRules.Insert(0, rule);
        GiftSetupChanged();
        RefreshRulesList();
    }

    private void BtnDeleteRule_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string id)
        {
            _cfg.GiftRules.RemoveAll(r => r.Id == id);
            GiftSetupChanged();
            RefreshRulesList();
        }
    }

    private void RuleToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: GiftRuleViewModel item } checkBox)
            item.Rule.Enabled = checkBox.IsChecked == true;
        GiftSetupChanged();
    }

    private void BtnLoadPresets_Click(object sender, RoutedEventArgs e)
    {
        _cfg.GiftRules = ConfigStore.BuildRecommendedRules();
        GiftSetupChanged();
        RefreshRulesList();
    }

    private void BtnSendSimGift_Click(object sender, RoutedEventArgs e)
    {
        var viewer = string.IsNullOrWhiteSpace(TxtSimViewer.Text) ? "Viewer_Test" : TxtSimViewer.Text.Trim();
        var rawGift = CmbSimGift.Text.Trim();
        int count = int.TryParse(TxtSimCount.Text, out int c) ? Math.Max(1, c) : 1;

        if (string.IsNullOrWhiteSpace(rawGift)) return;
        var matchedGift = ReadGiftPicker(rawGift) ?? ResolveGift(rawGift);

        string giftName = matchedGift != null
            ? (_cfg.Language == "en" ? matchedGift.NameEn : matchedGift.NameEs)
            : rawGift;
        int coins = int.TryParse(TxtSimCoins.Text, out int customCoins) ? Math.Max(0, customCoins) : (matchedGift is { Coins: > 0 } ? matchedGift.Coins : 1);

        TxtSimResult.Text = _cfg.Language == "en" ? "No available effect for this gift." : "Ningún efecto disponible para este regalo.";
        HandleGiftEvent(viewer, giftName, coins, count, false, true, matchedGift?.Id ?? ReadGiftId(rawGift), simulated: true);
    }

    private void BtnSendSimChat_Click(object sender, RoutedEventArgs e)
    {
        var viewer = string.IsNullOrWhiteSpace(TxtSimViewer.Text) ? "Viewer_Test" : TxtSimViewer.Text.Trim();
        var msg = TxtSimChat.Text.Trim();
        if (string.IsNullOrEmpty(msg)) return;
        AddChatEntry($"💬 {viewer}: {msg}", Color.FromRgb(226, 232, 240));
        TxtSimResult.Text = _cfg.Language == "en" ? "No rule for this command." : "No hay una regla para este comando.";
        DispatchChatCommand(viewer, msg, simulated: true);
    }

    private void BtnClearChat_Click(object sender, RoutedEventArgs e) => _chatFeed.Clear();

    // ---------------- GITHUB UPDATES & DOWNGRADE ----------------


    private async void BtnCheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        SaveUiToConfig();
        await CheckUpdatesAsync(silent: false);
    }

    private async Task CheckUpdatesAsync(bool silent)
    {
        try
        {
            TxtUpdateStatus.Text = "Consultando releases en GitHub...";
            _releases = await _updater.FetchReleasesAsync();

            ListReleases.Items.Clear();
            foreach (var r in _releases)
                ListReleases.Items.Add($"{r.TagName} — {r.PublishedAt:yyyy-MM-dd} — {r.Name}");

            var latest = _releases.FirstOrDefault(r => r.InstallerAsset != null);
            if (latest != null && GitHubUpdaterService.IsNewerVersion(latest.CleanVersion, CurrentVersion))
            {
                _latestAvailableRelease = latest;
                BtnUpdateAlert.Visibility = Visibility.Visible;
                BannerUpdate.Visibility = Visibility.Visible;
                TxtBannerUpdate.Text = $"¡Nueva versión disponible: {latest.TagName} (actual: v{CurrentVersion})!";
                TxtUpdateStatus.Text = $"Nueva versión disponible: {latest.TagName}";
                if (silent && IsVisible && !_bizhawk.IsRunning && !_tikTokConnected)
                    await InstallReleaseAsync(latest);
            }
            else
            {
                _latestAvailableRelease = null;
                BannerUpdate.Visibility = Visibility.Collapsed;
                BtnUpdateAlert.Visibility = Visibility.Collapsed;
                TxtUpdateStatus.Text = _releases.Count == 0
                    ? "No hay releases publicados todavía en este repositorio."
                    : $"Estás usando la última versión (v{CurrentVersion}).";
            }
        }
        catch (Exception ex)
        {
            if (!silent)
                TxtUpdateStatus.Text = $"No se pudieron consultar actualizaciones: {ex.Message}";
        }
    }

    private async void BtnUpdateAlert_Click(object sender, RoutedEventArgs e)
    {
        if (_latestAvailableRelease is { } release)
            await InstallReleaseAsync(release);
    }

    private async void BtnUpdateNow_Click(object sender, RoutedEventArgs e)
    {
        if (_latestAvailableRelease == null) return;
        await InstallReleaseAsync(_latestAvailableRelease);
    }

    private void ListReleases_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        int idx = ListReleases.SelectedIndex;
        if (idx >= 0 && idx < _releases.Count)
        {
            var rel = _releases[idx];
            TxtChangelog.Text = string.IsNullOrWhiteSpace(rel.Body) ? "(Sin notas de versión)" : rel.Body;
            BtnInstallSelectedRelease.IsEnabled = rel.InstallerAsset != null;
        }
        else
        {
            BtnInstallSelectedRelease.IsEnabled = false;
        }
    }

    private async void BtnInstallSelectedRelease_Click(object sender, RoutedEventArgs e)
    {
        int idx = ListReleases.SelectedIndex;
        if (idx < 0 || idx >= _releases.Count) return;
        await InstallReleaseAsync(_releases[idx]);
    }

    private async Task InstallReleaseAsync(GitHubReleaseInfo release)
    {
        if (_updateInProgress || !ShowReleasePreview(release)) return;
        if (_bizhawk.IsRunning || _tikTokConnected)
        {
            const string message = "Detén la partida y desconecta TikTok antes de actualizar.";
            TxtUpdateStatus.Text = message;
            MessageBox.Show(this, message, "Actualización", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var stage = new TextBlock { Text = "Descargando el instalador…", FontSize = 16, FontWeight = FontWeights.SemiBold };
        var bar = new ProgressBar { Height = 12, Minimum = 0, Maximum = 100, Margin = new Thickness(0, 16, 0, 10) };
        var detail = new TextBlock
        {
            Text = "No cierres la aplicación. Se reiniciará automáticamente al terminar.",
            TextWrapping = TextWrapping.Wrap
        };
        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(stage);
        panel.Children.Add(bar);
        panel.Children.Add(detail);
        var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive) ?? this;
        var dialog = CreateUpdateDialog(owner, $"Actualizando a {release.TagName}", panel);
        dialog.SizeToContent = SizeToContent.Height;

        _updateInProgress = true;
        dialog.Closing += (_, args) => args.Cancel = _updateInProgress;
        dialog.Show();
        owner.IsEnabled = false;
        bool handedOff = false;
        string? error = null;
        try
        {
            TxtUpdateStatus.Text = $"Descargando {release.TagName}…";
            var progress = new Progress<double>(percent =>
            {
                bar.Value = percent;
                stage.Text = percent >= 100 ? "Verificando el instalador…" : $"Descargando el instalador… {percent:0}%";
            });
            await _updater.DownloadAndInstallAsync(release, progress);
            stage.Text = "Instalando y reiniciando…";
            bar.IsIndeterminate = true;
            TxtUpdateStatus.Text = stage.Text;
            handedOff = true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            TxtUpdateStatus.Text = $"La actualización no se completó. {error}";
        }
        finally
        {
            _updateInProgress = false;
            owner.IsEnabled = true;
            dialog.Close();
        }

        if (handedOff) Application.Current.Shutdown();
        else if (error != null) MessageBox.Show(owner, error, "No se pudo actualizar", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private bool ShowReleasePreview(GitHubReleaseInfo release)
    {
        var panel = new DockPanel { Margin = new Thickness(24) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var later = new Button
        {
            Content = "Ahora no", IsCancel = true, Margin = new Thickness(0, 0, 8, 0),
            MinWidth = 96, Style = (Style)FindResource("ModernButton")
        };
        var install = new Button { Content = "Instalar esta versión", IsDefault = true,
            Style = (Style)FindResource("PrimaryButton") };
        buttons.Children.Add(later);
        buttons.Children.Add(install);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        var notes = string.IsNullOrWhiteSpace(release.Body) ? "Esta versión no tiene notas publicadas."
            : string.Join("\n", release.Body.Replace("\r", "").Split('\n').Select(line =>
                line.StartsWith("- ", StringComparison.Ordinal) ? "• " + line[2..] : line.TrimStart('#').TrimStart()));
        panel.Children.Add(new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new TextBlock { Text = notes, TextWrapping = TextWrapping.Wrap, LineHeight = 22 }
        });
        var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive) ?? this;
        var dialog = CreateUpdateDialog(owner, $"Novedades de {release.TagName}", panel);
        dialog.Height = Math.Min(440, SystemParameters.WorkArea.Height - 40);
        install.Click += (_, _) => dialog.DialogResult = true;
        return dialog.ShowDialog() == true;
    }

    private static Window CreateUpdateDialog(Window owner, string title, FrameworkElement content)
    {
        var dialog = new Window
        {
            Owner = owner, Title = title, Width = 470, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Content = content
        };
        dialog.SetResourceReference(BackgroundProperty, "BgPanel");
        dialog.SetResourceReference(ForegroundProperty, "TextPrimary");
        return dialog;
    }

    private void ShowPostUpdateChangelog(string previousVersion)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CHANGELOG.md");
        if (stream == null) return;
        using var reader = new StreamReader(stream);
        var current = Version.Parse(CurrentVersion);
        Version? previous = Version.TryParse(previousVersion, out var parsed)
            ? new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build)) : null;
        var timeline = reader.ReadToEnd().Replace("\r", "").Split("\n## ").Skip(1);
        var changes = new StackPanel();
        foreach (var entry in timeline)
        {
            var lines = entry.Split('\n');
            var heading = lines[0].Split(' ', 2)[0];
            if (!Version.TryParse(heading, out var version) || version > current ||
                (version != current && (previous == null || version <= previous)))
                continue;

            changes.Children.Add(new TextBlock
            {
                Text = $"Versión {heading}", FontWeight = FontWeights.SemiBold, FontSize = 15,
                Margin = new Thickness(0, 0, 0, 5)
            });
            foreach (var line in lines.Skip(1).Where(line => !string.IsNullOrWhiteSpace(line)))
            {
                changes.Children.Add(new TextBlock
                {
                    Text = line.StartsWith("- ", StringComparison.Ordinal) ? "• " + line[2..] : line,
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6)
                });
            }
            changes.Children.Add(new Border { Height = 12 });
        }
        var panel = new DockPanel { Margin = new Thickness(24), LastChildFill = true };
        var title = new TextBlock
        {
            Text = $"Novedades de ShufflerPilotControl {CurrentVersion}",
            FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 14)
        };
        DockPanel.SetDock(title, Dock.Top);
        panel.Children.Add(title);
        var close = new Button
        {
            Content = "Entendido", ToolTip = "Cierra las novedades y vuelve a la aplicación.", IsDefault = true, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0), Style = (Style)FindResource("PrimaryButton")
        };
        DockPanel.SetDock(close, Dock.Bottom);
        panel.Children.Add(close);
        panel.Children.Add(new ScrollViewer
        {
            Content = changes, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        var dialog = CreateUpdateDialog(this, "Actualización completada", panel);
        dialog.Height = Math.Min(460, SystemParameters.WorkArea.Height - 40);
        close.Click += (_, _) => dialog.Close();
        dialog.ShowDialog();
    }

}

public class ChatFeedEntry
{
    public string DisplayText { get; set; } = "";
    public Brush ColorBrush { get; set; } = Brushes.White;
}

public class GiftRuleViewModel
{
    public bool CanAdjustEffect { get; set; }
    public string Id { get; set; } = "";
    public bool Enabled { get; set; }
    public GiftRule Rule { get; set; } = new();
    public string TriggerSummary { get; set; } = "";
    public string EffectSummary { get; set; } = "";
}
