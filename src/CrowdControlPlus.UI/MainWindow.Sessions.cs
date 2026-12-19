using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ShufflerPilotControl.Models;

namespace ShufflerPilotControl;

public partial class MainWindow
{
    private bool _sessionPauseRequested;
    private bool _loadingSessions;
    private bool _configuringControls;
    private string? _workingSession;
    private string? _sessionToReplace;
    private string? _newSessionName;
    private bool _finishingSession;
    private bool _closeApproved;
    private int _lastCountdownSound;

    private void LoadSessionOptions()
    {
        RefreshSavedSessions();
        CmbInputCorner.SelectedItem = CmbInputCorner.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(item => Equals(item.Tag, _cfg.InputCorner)) ?? CmbInputCorner.Items[0];
    }

    private void RefreshSavedSessions()
    {
        _loadingSessions = true;
        try
        {
            var options = _bizhawk.GetSessions().ToList();
            CmbSavedSession.ItemsSource = options;
            CmbSavedSession.SelectedItem = options.Find(session => session.Id == _cfg.SavedSession) ?? options[0];
        }
        finally { _loadingSessions = false; }
        UpdateContinueButton();
    }

    private void SavedSession_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingSessions || _isInitializing || CmbSavedSession.SelectedItem is not SavedSessionOption session) return;
        _cfg.SavedSession = session.Id;
        _store.SaveConfig(_cfg);
        UpdateContinueButton();
    }

    private void CreateSession_Click(object sender, RoutedEventArgs e)
    {
        string name = TxtSessionName.Text.Trim();
        string? action = (sender as Button)?.Tag as string;
        bool rename = action == "rename";
        if (name.Length > 60 || rename && name.Length == 0)
        {
            MessageBox.Show(this, "Escribe un nombre de entre 1 y 60 caracteres.", "Partidas guardadas");
            return;
        }
        try
        {
            if (rename)
            {
                _bizhawk.RenameSession(_cfg.SavedSession, name);
                RefreshSavedSessions();
            }
            else
            {
                if (!string.IsNullOrEmpty(name) && _bizhawk.GetSessions().Any(item =>
                    item.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Ya existe una partida con ese nombre. Usa otro o deja el campo vacío.");
                if (action == "copy")
                {
                    if (!_bizhawk.HasSession(_cfg.SavedSession))
                        throw new InvalidOperationException("Selecciona una partida guardada para copiarla.");
                    string working = _bizhawk.CreateWorkingSession(_cfg.SavedSession);
                    _cfg.SavedSession = _bizhawk.CommitWorkingSession(working, null, name.Length == 0 ? DefaultSessionName() : name);
                    _store.SaveConfig(_cfg);
                    RefreshSavedSessions();
                }
                else StartGame(fresh: true, sessionName: name);
            }
            TxtSessionName.Clear();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            MessageBox.Show(this, ex.Message, "Partidas guardadas");
        }
    }

    private string DefaultSessionName()
    {
        string prefix = $"Partida · {DateTime.Now:dd-MM-yyyy HH-mm}";
        var names = _bizhawk.GetSessions().Select(item => item.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string name = prefix;
        for (int number = 2; names.Contains(name); number++) name = $"{prefix} ({number})";
        return name;
    }

    private async Task<bool> FinishSessionAsync(bool save)
    {
        if (_finishingSession) return false;
        _finishingSession = true;
        try
        {
            if (save && _workingSession != null && _bizhawk.IsRunning && !await _bizhawk.SaveActiveGameAsync())
                throw new IOException("No se pudo guardar el estado. Puedes volver a intentar o continuar la partida.");

            _bizhawk.Stop();
            if (_workingSession != null)
            {
                if (save)
                {
                    string name = _newSessionName ?? _bizhawk.GetSessions()
                        .FirstOrDefault(item => item.Id == _sessionToReplace && item.Id.Length > 0)?.Name ?? DefaultSessionName();
                    _cfg.SavedSession = _bizhawk.CommitWorkingSession(_workingSession, _sessionToReplace, name);
                    _workingSession = null;
                    _store.SaveConfig(_cfg);
                    RefreshSavedSessions();
                }
                else
                {
                    _bizhawk.DiscardWorkingSession(_workingSession);
                    _workingSession = null;
                }
            }

            _configuringControls = false;
            _sessionToReplace = null;
            _newSessionName = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            MessageBox.Show(this, ex.Message, "Partidas guardadas");
            return false;
        }
        finally { _finishingSession = false; }
    }

    private void UpdateContinueButton()
    {
        bool saved = _bizhawk.HasSession(_cfg.SavedSession);
        BtnRenameSession.IsEnabled = saved && _cfg.SavedSession.Length > 0;
        BtnCopySession.IsEnabled = saved;
        bool en = _cfg.Language == "en";
        BtnPlay.Content = saved ? (en ? "▶ Continue" : "▶ Continuar partida") : (en ? "▶ Play" : "▶ Jugar");
        BtnStartBizHawk.Content = BtnPlay.Content;
    }

    private void ToggleSessionPause()
    {
        if (!_bizhawk.IsRunning || _probeGames != null) return;
        try
        {
            bool requested = !_sessionPauseRequested;
            _bizhawk.SetSessionPaused(requested);
            _sessionPauseRequested = requested;
            ResetAutoTest();
            BtnSessionPause.Content = requested ? "Reanudar partida" : "Pausar partida";
            AddChatEntry(requested ? "Partida en pausa. Los efectos de los viewers quedan en espera."
                : "Partida reanudada.", Colors.LightSkyBlue);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(ex.Message, "Pausa de la partida");
        }
    }

    private void ResetSessionControls()
    {
        _sessionPauseRequested = false;
        _lastCountdownSound = 0;
        BtnSessionPause.Content = "Pausar partida";
        UpdateContinueButton();
    }

    private void GameDisplayOptions_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _cfg.InputCorner = (CmbInputCorner.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        _store.SaveConfig(_cfg);
        if (ReferenceEquals(sender, CmbInputCorner))
            _bizhawk.SendCommand(new() { ["action"] = "input_corner", ["corner"] = _cfg.InputCorner });
    }

    private static bool SwapIsNear(BizHawkStatus status) =>
        status.RemainingSwapFrames >= 0 && status.RemainingSwapFrames <= 300 * Math.Max(1, status.SpeedPercent / 100d);

    private void TickSessionOptions(BizHawkStatus status)
    {
        if (!_sessionPauseRequested && !status.Paused && _cfg.Shuffler.SoundCountdown &&
            status.CountdownSecond is >= 1 and <= 3 && status.CountdownSecond != _lastCountdownSound)
            SystemSounds.Beep.Play();
        _lastCountdownSound = status.CountdownSecond;

    }
}
