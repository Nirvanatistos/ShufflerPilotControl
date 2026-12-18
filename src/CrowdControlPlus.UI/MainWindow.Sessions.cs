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
        if (name.Length is < 1 or > 60)
        {
            MessageBox.Show("Escribe un nombre de entre 1 y 60 caracteres.", "Partidas guardadas");
            return;
        }
        try
        {
            _cfg.SavedSession = _bizhawk.CreateSession(name, (sender as Button)?.Tag as string == "copy" ? _cfg.SavedSession : null);
            _store.SaveConfig(_cfg);
            TxtSessionName.Clear();
            RefreshSavedSessions();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            MessageBox.Show(ex.Message, "Partidas guardadas");
        }
    }

    private void UpdateContinueButton()
    {
        bool saved = _bizhawk.HasSession(_cfg.SavedSession);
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
