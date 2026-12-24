using System.IO;
using System.Windows;
using System.Windows.Media;
using ShufflerPilotControl.Models;

namespace ShufflerPilotControl;

public partial class MainWindow
{
    private readonly HashSet<string> _autoTestUsed = new(StringComparer.Ordinal);
    private (EffectDefinition Effect, string RomHash)? _autoTestPending;
    private string? _autoTestGame;
    private int? _autoTestCommand;
    private DateTime _autoTestNext;

    private void AutoTestEffects_Changed(object sender, RoutedEventArgs e)
    {
        _cfg.AutoTestEffects = ChkAutoTestEffects.IsChecked == true;
        SaveUiToConfig();
        ResetAutoTest();
        if (_cfg.AutoTestEffects)
        {
            if (!_cfg.ShowChatPanel) { _cfg.ShowChatPanel = true; UpdatePanelVisibility(); }
            AddChatEntry("Prueba automática activada. Juega normalmente y mira el chat para ver el próximo efecto.", Colors.LightSkyBlue);
        }
    }

    private void ResetAutoTest()
    {
        _autoTestUsed.Clear();
        _autoTestPending = null;
        _autoTestGame = null;
        _autoTestCommand = null;
        _autoTestNext = default;
    }

    private void TickAutoTest(BizHawkStatus status)
    {
        if (!_cfg.AutoTestEffects || _tikTokConnected || !status.Running ||
            status.SystemId == "NULL" || string.IsNullOrEmpty(status.RomHash)) return;

        var now = DateTime.UtcNow;
        if (_autoTestGame != status.RomHash)
        {
            ResetAutoTest();
            _autoTestGame = status.RomHash;
            ScheduleAutoTest(now);
        }
        if (status.Paused || _sessionPauseRequested) return;
        if (SwapIsNear(status))
        {
            if (_autoTestPending != null)
            {
                AddChatEntry("Prueba automática · aviso cancelado por el próximo cambio de juego.", Colors.LightSkyBlue);
                _autoTestPending = null;
                ScheduleAutoTest(now);
            }
            return;
        }
        if (now < _autoTestNext) return;

        if (_autoTestPending is { } pending)
        {
            _autoTestPending = null;
            ScheduleAutoTest(now);
            if (pending.RomHash == status.RomHash && IsEffectEnabled(pending.Effect))
            {
                if (ExecuteEffect(pending.Effect, "Prueba automática"))
                {
                    _autoTestCommand = _lastEffectCommand;
                    _autoTestUsed.Add(pending.Effect.Id);
                }
                else
                    AddChatEntry(TxtSimResult.Text, Colors.LightSkyBlue);
            }
            return;
        }

        var pool = _gamesCatalog.UniversalEffects
            .Where(IsEffectEnabled)
            .Where(effect => (!effect.Command.TryGetValue("action", out var action) ||
                 action?.ToString() is not ("savestate_troll" or "restart_current_game" or "rewind")))
            .ToList();
        if (IncludedGames().Count < 2) pool.RemoveAll(effect => effect.Id == "univ_force_swap");
        if (pool.Count == 0) { ScheduleAutoTest(now); return; }

        var remaining = pool.Where(effect => !_autoTestUsed.Contains(effect.Id)).ToArray();
        if (remaining.Length == 0)
        {
            _autoTestUsed.Clear();
            remaining = pool.ToArray();
        }
        var next = remaining[Random.Shared.Next(remaining.Length)];
        _autoTestPending = (next, status.RomHash);
        _autoTestNext = now.AddSeconds(4);
        var notice = $"En 4 s · {next.GetName(_cfg.Language)}";
        AddChatEntry($"Prueba automática · {notice}", Colors.LightSkyBlue);
        try
        {
            _bizhawk.SendCommand(new() { ["action"] = "osd_alert", ["banner"] = notice, ["rom_hash"] = status.RomHash });
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void ScheduleAutoTest(DateTime now) => _autoTestNext = now.AddSeconds(Random.Shared.Next(25, 46));

    private void ReportAutoTestResult(int id, string result)
    {
        if (_autoTestCommand != id) return;
        _autoTestCommand = null;
        AddChatEntry($"Prueba automática · {result}", Colors.LightSkyBlue);
    }
}
