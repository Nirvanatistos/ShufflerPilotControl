using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ShufflerPilotControl.Models;
using ShufflerPilotControl.Services;

namespace ShufflerPilotControl;

public partial class MainWindow
{
    private bool _importing;
    private List<RomScanItem>? _probeGames;
    private int _probeCompleted;
    private DateTime _probeProgress;
    private (int Step, bool Idle, bool Controls, bool Ready, bool CanConnect, bool CanConfirmGifts)? _setupButtons;

    private void LoadSetupOptions()
    {
        CmbTheme.ItemsSource = ThemeCatalog.Names;
        CmbTheme.SelectedItem = ThemeCatalog.Names.Contains(_cfg.Theme) ? _cfg.Theme : "Oscuro";
        ThemeCatalog.Apply((string)CmbTheme.SelectedItem);
        ChkEnableShuffler.IsChecked = _cfg.EnableShuffler;
        ChkEnableUniversal.IsChecked = _cfg.EnableUniversalEffects;
        TxtLiveReadiness.Text = "Inicia tu directo en TikTok y conecta tu canal cuando la sesión esté preparada.";
    }

    private void CmbTheme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || CmbTheme.SelectedItem is not string theme) return;
        _cfg.Theme = theme;
        ThemeCatalog.Apply(theme);
        SaveUiToConfig();
    }

    private void FeatureChanged(object sender, RoutedEventArgs e)
    {
        _cfg.EnableShuffler = ChkEnableShuffler.IsChecked == true;
        _cfg.EnableUniversalEffects = ChkEnableUniversal.IsChecked == true;
        SaveUiToConfig();
        _bizhawk.UpdateShufflerLive(_cfg.Shuffler, _cfg.EnableShuffler);
        UpdateSetupStatus();
    }

    private bool IsEffectEnabled(EffectDefinition effect)
    {
        if (effect.Command.TryGetValue("action", out var action) && action?.ToString() == "force_swap") return _cfg.EnableShuffler;
        return _cfg.EnableUniversalEffects && _gamesCatalog.UniversalEffects.Contains(effect);
    }

    private bool HasActiveGiftRule() => _cfg.GiftRules.Any(rule => rule.Enabled &&
        rule.MatchType != RuleMatchType.ChatCommand &&
        FindEffect(rule.EffectId) is { } effect && IsEffectEnabled(effect));

    private int SetupStep(IReadOnlyList<RomScanItem> games)
    {
        if (games.Count == 0) return 0;
        if (games.Any(game => game.ActualSystem.Length == 0)) return 1;
        if (games.Any(game => !_cfg.ConfirmedControllers.Contains(game.ActualSystem))) return 2;
        return _cfg.GiftSetupConfirmed && HasActiveGiftRule() ? 4 : 3;
    }

    private string? GetSetupIssue()
    {
        var games = IncludedGames();
        return SetupStep(games) switch
        {
            0 => "1 de 4 · Importa tus juegos.",
            1 => "2 de 4 · Prueba el arranque de los juegos incluidos.",
            2 => "3 de 4 · Configura y confirma los controles de cada consola.",
            3 when !_cfg.EnableShuffler && !_cfg.EnableUniversalEffects => "Activa cambios de juego o efectos universales.",
            3 => "4 de 4 · Asigna al menos un regalo a un efecto activo y confirma la asignación.",
            4 when _cfg.EnableShuffler && !_cfg.EnableUniversalEffects && games.Count < 2 =>
                "Importa al menos dos juegos para usar los cambios de juego.",
            _ => null
        };
    }

    private static readonly Brush PendingStepBrush = new SolidColorBrush(Color.FromRgb(153, 27, 27));
    private static readonly Brush CompletedStepBrush = new SolidColorBrush(Color.FromRgb(22, 101, 52));

    private void UpdateSetupStatus()
    {
        if (_probeGames == null && !_importing)
            TxtSetupStatus.Text = GetSetupIssue() ?? "Configuración completa. Puedes jugar o conectar TikTok.";
        UpdateSetupButtons();
    }

    private void UpdateSetupButtons()
    {
        var games = IncludedGames();
        int step = SetupStep(games);
        bool idle = !_importing && !_bizhawk.IsRunning && _probeGames == null;
        bool controls = _configuringControls && _sessionStarted;
        bool ready = step == 4 && (!_cfg.EnableShuffler || _cfg.EnableUniversalEffects || games.Count >= 2);
        bool connect = _tikTokConnected || ready && !_configuringControls;
        bool confirmGifts = step >= 3 && HasActiveGiftRule();
        var state = (step, idle, controls, ready, connect, confirmGifts);
        if (_setupButtons == state) return;
        _setupButtons = state;
        var buttons = new[] { BtnSetupImport, BtnProbeGames, BtnConfirmControls, BtnSetupGifts };
        for (int index = 0; index < buttons.Length; index++)
        {
            var button = buttons[index];
            if (index <= step)
            {
                button.Foreground = Brushes.White;
                button.Background = index == step ? PendingStepBrush : CompletedStepBrush;
            }
            else
            {
                button.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
                button.SetResourceReference(Control.BackgroundProperty, "BgCard");
            }
            button.IsEnabled = (idle && index <= step) || (index == 2 && controls);
            string action = index switch
            {
                0 => "Añade tus archivos de juego a la biblioteca.",
                1 => "Comprueba que los juegos incluidos arrancan.",
                2 => "Abre un juego para configurar y confirmar el mando o teclado de cada consola.",
                _ => "Vincula los regalos de TikTok a acciones del juego activo."
            };
            string status = index < step ? "Paso completado." : index == step ? "Siguiente paso requerido." : "Completa primero el paso anterior.";
            button.ToolTip = $"{action} {status}";
        }
        BtnPlay.IsEnabled = BtnStartBizHawk.IsEnabled = BtnNewSession.IsEnabled = idle && ready;
        BtnConnectTikTok.IsEnabled = connect;
        BtnConfirmGiftSetup.IsEnabled = confirmGifts;
        BtnQuickTests.IsEnabled = step == 4 && !_configuringControls && _probeGames == null;
    }

    private void BtnConfirmGiftSetup_Click(object sender, RoutedEventArgs e)
    {
        if (SetupStep(IncludedGames()) < 3 || !HasActiveGiftRule()) return;
        _cfg.GiftSetupConfirmed = true;
        _store.SaveConfig(_cfg);
        MainTabs.SelectedItem = TabLiveItem;
        UpdateSetupStatus();
    }

    private void GiftSetupChanged()
    {
        _cfg.GiftSetupConfirmed = false;
        SaveUiToConfig();
        UpdateSetupStatus();
    }

    private void ApplyGameVerification()
    {
        foreach (var game in _scannedRoms)
        {
            game.IsOmitted = _cfg.ExcludedGames.Contains(game.FileName);
            if (!game.CanBoot || !_cfg.VerifiedGames.TryGetValue(game.FileName, out var value) ||
                !value.StartsWith(game.FileStamp + "|", StringComparison.Ordinal)) continue;
            string system = value[(game.FileStamp.Length + 1)..];
            if (system == "NULL")
            {
                game.StatusMessage = $"Falló el arranque · {game.StatusMessage}";
                continue;
            }
            game.ActualSystem = system;
            game.StatusMessage = $"Arranque probado · {system} · {game.StatusMessage}";
        }
    }

    private void BtnGoToGifts_Click(object sender, RoutedEventArgs e) => MainTabs.SelectedItem = TabGiftsItem;

    private List<RomScanItem> IncludedGames() =>
        _scannedRoms.Where(game => game.CanBoot && !game.IsOmitted).ToList();

    private void BtnExcludeGame_Click(object sender, RoutedEventArgs e)
    {
        if (ListRoms.SelectedItem is RomScanItem game) ToggleGameRotation(game);
    }

    private bool CanChangeRotation(RomScanItem? game) => game is { CanBoot: true } && !_bizhawk.IsRunning && !_importing;

    private void GameSelection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitializing) UpdateRotationButton();
    }

    private void UpdateRotationButton()
    {
        var game = ListRoms.SelectedItem as RomScanItem;
        BtnExcludeGame.Content = game == null ? "Incluir u omitir seleccionado" :
            game.IsOmitted ? "Incluir seleccionado" : "Omitir seleccionado";
        BtnExcludeGame.IsEnabled = CanChangeRotation(game);
        BtnExcludeGame.ToolTip = _bizhawk.IsRunning ? "Detén la partida para editar la rotación." :
            game == null ? "Selecciona un juego en la lista." :
            game.IsOmitted ? "Vuelve a incluir este juego en la rotación." : "Quita este juego de la rotación.";
    }

    private void GameRow_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ListViewItem { ContextMenu: null } row) return;
        var item = new MenuItem();
        item.SetBinding(HeaderedItemsControl.HeaderProperty,
            new System.Windows.Data.Binding("DataContext.RotationMenuLabel") { Source = row });
        ToolTipService.SetShowOnDisabled(item, true);
        var menu = new ContextMenu();
        menu.Items.Add(item);
        row.AddHandler(ContextMenuService.ContextMenuOpeningEvent, new ContextMenuEventHandler((_, _) =>
        {
            if (row.DataContext is not RomScanItem game) return;
            ListRoms.SelectedItem = game;
            item.IsEnabled = CanChangeRotation(game);
            item.ToolTip = _bizhawk.IsRunning ? "Detén la partida para editar la rotación." : item.Header;
        }), handledEventsToo: true);
        item.Click += (_, _) =>
        {
            if (row.DataContext is not RomScanItem game) return;
            ListRoms.SelectedItem = game;
            ToggleGameRotation(game);
        };
        row.ContextMenu = menu;
    }

    private void ToggleGameRotation(RomScanItem game)
    {
        if (!CanChangeRotation(game)) return;
        bool omitted = !game.IsOmitted;
        if (omitted) _cfg.ExcludedGames.Add(game.FileName);
        else _cfg.ExcludedGames.Remove(game.FileName);
        try { _store.SaveConfig(_cfg); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (omitted) _cfg.ExcludedGames.Remove(game.FileName);
            else _cfg.ExcludedGames.Add(game.FileName);
            MessageBox.Show(this, ex.Message, "Biblioteca de juegos");
            return;
        }
        game.IsOmitted = omitted;
        UpdateRotationButton();
        UpdateSetupStatus();
    }

    private async void BtnConfirmControls_Click(object sender, RoutedEventArgs e)
    {
        if (SetupStep(IncludedGames()) < 2 || _probeGames != null) return;
        if (_bizhawk.IsRunning)
        {
            if (!_configuringControls || _bizhawk.ReadStatus() is not { Running: true, SystemId: not "NULL" } game) return;
            if (MessageBox.Show($"Abre Config → Controllers en el área de juego y prueba el teclado o mando. ¿Confirmas que funcionan los controles de {game.SystemId}?",
                "Controles", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            _cfg.ConfirmedControllers.Add(game.SystemId);
            SaveUiToConfig();
            if (!await FinishSessionAsync(save: false)) return;
            ResetGameLayout();
            UpdateSetupStatus();
            return;
        }
        var target = NextUnconfirmedGame();
        if (target == null)
        {
            TxtSetupStatus.Text = _scannedRoms.Any(game => game.ActualSystem.Length > 0)
                ? "Ya confirmaste los controles de las plataformas probadas." : "Primero importa y prueba el arranque de tus juegos.";
            return;
        }
        StartGame(target.FileName, showPanel: true, controlsOnly: true);
        TxtSetupStatus.Text = $"Configura y prueba el mando o teclado de {target.ActualSystem} desde Config → Controllers. Después pulsa «Confirmar controles».";
    }

    private RomScanItem? NextUnconfirmedGame() => IncludedGames().FirstOrDefault(game =>
        game.ActualSystem.Length > 0 && !_cfg.ConfirmedControllers.Contains(game.ActualSystem));

    private void BtnProbeGames_Click(object sender, RoutedEventArgs e)
    {
        if (_bizhawk.IsRunning || _importing)
        {
            TxtSetupStatus.Text = "Detén el juego o espera a que termine la operación actual.";
            return;
        }
        ScanRoms();
        var games = IncludedGames();
        if (games.Count == 0) return;
        try
        {
            _bizhawk.Launch(_cfg, games, probe: true);
            _probeGames = games;
            _probeCompleted = 0;
            _launchTime = _probeProgress = DateTime.UtcNow;
            _embeddedSession = true;
            _cfg.ShowConfigPanel = true;
            UpdatePanelVisibility();
            TxtSetupStatus.Text = $"Probando arranque · 0 de {games.Count}";
        }
        catch (Exception ex)
        {
            TxtSetupStatus.Text = ex.Message;
        }
    }

    private void PollGameProbe()
    {
        var games = _probeGames!;
        var path = _bizhawk.ProbeResultsFile;
        string[] results;
        try { results = File.Exists(path) ? File.ReadAllLines(path) : []; }
        catch (IOException) { return; }
        int completed = Math.Min(results.Length, games.Count);
        if (completed > _probeCompleted)
        {
            _probeProgress = DateTime.UtcNow;
            for (int i = _probeCompleted; i < completed; i++)
                _cfg.VerifiedGames[games[i].FileName] = games[i].FileStamp + "|" + results[i];
            _probeCompleted = completed;
            _store.SaveConfig(_cfg);
        }
        bool done = completed == games.Count;
        if (done || DateTime.UtcNow - _probeProgress > TimeSpan.FromSeconds(45) || File.Exists(_bizhawk.StartupErrorFile))
        {
            BtnStopBizHawk_Click(this, new RoutedEventArgs());
            ScanRoms();
            int succeeded = results.Count(system => system != "NULL");
            TxtSetupStatus.Text = done
                ? $"Arranque probado en {succeeded} de {games.Count} juegos. {GetSetupIssue() ?? "Ya puedes preparar el directo."}"
                : $"La prueba se interrumpió tras {completed} juegos. Revisa posibles avisos de firmware o archivos en «Juegos».";
            return;
        }
        TxtSetupStatus.Text = $"Probando arranque · {completed} de {games.Count} · {games[completed].FileName}";
    }

    private async Task CopyRomsToFolderAsync(IEnumerable<string> paths)
    {
        if (_bizhawk.IsRunning || _importing)
        {
            MessageBox.Show("Detén el juego o espera a que termine la importación.", "Importar juegos");
            return;
        }
        _importing = true;
        TxtSetupStatus.Text = "Importando juegos…";
        List<string> failures;
        try
        {
            failures = await Task.Run(() =>
            {
                var errors = new List<string>();
                foreach (string source in paths)
                {
                    try
                    {
                        var inspection = RomValidator.InspectRom(source, _gamesCatalog, _cfg.Language);
                        if (!inspection.CanBoot) throw new IOException(inspection.StatusMessage);
                        GameImport.Copy(source, _store.GamesDir);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                    {
                        errors.Add($"{Path.GetFileName(source)} · {ex.Message}");
                    }
                }
                return errors;
            });
        }
        finally { _importing = false; }
        ScanRoms();
        MainTabs.SelectedItem = TabLiveItem;
        if (failures.Count > 0) MessageBox.Show(string.Join(Environment.NewLine, failures), "Importar juegos");
    }

    private void BtnQuickTests_Click(object sender, RoutedEventArgs e)
    {
        var panel = new WrapPanel { Margin = new Thickness(16) };
        var dialog = new Window
        {
            Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner, Title = "Pruebas rápidas",
            Width = Math.Min(540, ActualWidth - 24), Height = Math.Min(350, ActualHeight - 24), ShowInTaskbar = false,
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        var result = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Width = Math.Max(200, dialog.Width - 58), Margin = new Thickness(0, 0, 0, 10),
            Text = "Selecciona un efecto para probarlo en el juego activo."
        };
        panel.Children.Add(result);
        foreach (var effect in _gamesCatalog.UniversalEffects.Where(IsEffectEnabled))
        {
            var button = new Button
            {
                Content = effect.GetName(_cfg.Language), ToolTip = effect.GetDesc(_cfg.Language), Margin = new Thickness(0, 0, 8, 8),
                Style = (Style)FindResource("ModernButton")
            };
            button.Click += (_, _) =>
            {
                if (_bizhawk.ReadStatus() is { Paused: true } or { SessionPaused: true } || _sessionPauseRequested)
                {
                    result.Text = "Reanuda la partida antes de probar un efecto.";
                    return;
                }
                if (ExecuteEffect(effect, "Prueba rápida"))
                {
                    dialog.Close();
                    return;
                }
                result.Text = TxtSimResult.Text;
            };
            panel.Children.Add(button);
        }
        if (panel.Children.Count == 1) result.Text = "Activa los efectos universales o los cambios de juego en Inicio.";
        dialog.ShowDialog();
    }
}
