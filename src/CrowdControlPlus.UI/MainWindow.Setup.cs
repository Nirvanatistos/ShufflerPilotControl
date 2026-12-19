using System.IO;
using System.Windows;
using System.Windows.Controls;
using ShufflerPilotControl.Models;
using ShufflerPilotControl.Services;

namespace ShufflerPilotControl;

public partial class MainWindow
{
    private bool _importing;
    private List<RomScanItem>? _probeGames;
    private int _probeCompleted;
    private DateTime _probeProgress;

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

    private string? GetSetupIssue()
    {
        var games = IncludedGames();
        if (games.Count == 0) return "Importa un juego para empezar.";
        if (games.Any(game => game.ActualSystem.Length == 0)) return "Usa «Probar arranque» para verificar los juegos de la biblioteca.";
        var systems = games.Select(game => game.ActualSystem).Distinct().Where(system => !_cfg.ConfirmedControllers.Contains(system)).ToArray();
        if (systems.Length > 0) return $"Prueba y confirma los controles de {string.Join(", ", systems)}.";
        if (!_cfg.EnableShuffler && !_cfg.EnableUniversalEffects)
            return "Activa al menos una función para tu sesión.";
        if (_cfg.EnableUniversalEffects)
        {
            if (!_cfg.GiftRules.Any(rule => rule.Enabled && rule.MatchType != RuleMatchType.ChatCommand &&
                FindEffect(rule.GameId, rule.EffectId) is { } effect && IsEffectEnabled(effect))) return "Asigna al menos un regalo a un efecto activo que puedas usar con tus juegos.";
        }
        if (_cfg.EnableShuffler && !_cfg.EnableUniversalEffects && games.Count < 2)
            return "Importa al menos dos juegos para usar los cambios de juego.";
        return null;
    }

    private void UpdateSetupStatus()
    {
        if (_probeGames != null || _importing) return;
        TxtSetupStatus.Text = GetSetupIssue() ?? "Sesión preparada. Puedes jugar o conectar tu directo de TikTok.";
    }

    private void ApplyGameVerification()
    {
        foreach (var game in _scannedRoms)
        {
            if (_cfg.ExcludedGames.Contains(game.FileName))
                game.StatusMessage = $"Omitido · {game.StatusMessage}";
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
        _scannedRoms.Where(game => game.CanBoot && !_cfg.ExcludedGames.Contains(game.FileName)).ToList();

    private void BtnExcludeGame_Click(object sender, RoutedEventArgs e)
    {
        if (_bizhawk.IsRunning || _importing || ListRoms.SelectedItem is not RomScanItem game) return;
        if (!_cfg.ExcludedGames.Remove(game.FileName)) _cfg.ExcludedGames.Add(game.FileName);
        _store.SaveConfig(_cfg);
        ScanRoms();
    }

    private void BtnConfirmControls_Click(object sender, RoutedEventArgs e)
    {
        if (_probeGames != null) return;
        if (_bizhawk.IsRunning)
        {
            if (_bizhawk.ReadStatus() is not { Running: true, SystemId: not "NULL" } game) return;
            if (MessageBox.Show($"Abre Config → Controllers en el área de juego y prueba el teclado o mando. ¿Confirmas que funcionan los controles de {game.SystemId}?",
                "Controles", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            _cfg.ConfirmedControllers.Add(game.SystemId);
            SaveUiToConfig();
            UpdateSetupStatus();
            var next = NextUnconfirmedGame();
            if (next != null) TxtSetupStatus.Text += " Detén el juego y pulsa «Configurar controles» para abrir la siguiente plataforma.";
            return;
        }
        var target = NextUnconfirmedGame();
        if (target == null)
        {
            TxtSetupStatus.Text = _scannedRoms.Any(game => game.ActualSystem.Length > 0)
                ? "Ya confirmaste los controles de las plataformas probadas." : "Primero importa y prueba el arranque de tus juegos.";
            return;
        }
        StartGame(target.FileName, showPanel: true);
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
                Content = effect.GetName(_cfg.Language), Margin = new Thickness(0, 0, 8, 8),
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
