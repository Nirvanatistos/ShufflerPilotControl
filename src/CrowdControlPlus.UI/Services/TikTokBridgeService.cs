using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace ShufflerPilotControl.Services;

public class TikTokBridgeEvent
{
    public string Type { get; set; } = "";
    public string State { get; set; } = "";
    public string Username { get; set; } = "";
    public string RoomId { get; set; } = "";
    public string Message { get; set; } = "";
    public string User { get; set; } = "";
    public string UniqueId { get; set; } = "";
    public bool IsMod { get; set; }
    public bool IsFollower { get; set; }
    public string Comment { get; set; } = "";
    public int GiftId { get; set; }
    public string GiftName { get; set; } = "";
    public int Diamonds { get; set; }
    public int RepeatCount { get; set; } = 1;
    public bool IsCombo { get; set; }
    public bool IsFinal { get; set; } = true;
    public int DeltaCount { get; set; } = 1;
    public int DeltaDiamonds { get; set; }
    public int Count { get; set; }
    public int Total { get; set; }
    public long Viewers { get; set; }
}

public class TikTokBridgeService : IDisposable
{
    private readonly ConfigStore _store;
    private Process? _proc;
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public event Action<TikTokBridgeEvent>? OnEvent;
    public bool IsRunning => _proc is { HasExited: false };

    public TikTokBridgeService(ConfigStore store)
    {
        _store = store;
    }

    public void EnsureStarted()
    {
        if (IsRunning) return;

        var bundledNode = Path.Combine(_store.TikTokBridgeDir, "node.exe");
        var nodeExe = File.Exists(bundledNode) ? bundledNode : "node";
        var scriptPath = Path.Combine(_store.TikTokBridgeDir, "bridge.mjs");
        if (!File.Exists(scriptPath))
            throw new FileNotFoundException("TikTok bridge.mjs not found.", scriptPath);

        var psi = new ProcessStartInfo
        {
            FileName = nodeExe,
            Arguments = $"\"{scriptPath}\"",
            WorkingDirectory = _store.TikTokBridgeDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        _proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        _proc.OutputDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            try
            {
                var ev = JsonSerializer.Deserialize<TikTokBridgeEvent>(e.Data, JsonOpts);
                if (ev != null) OnEvent?.Invoke(ev);
            }
            catch
            {
                // Ignore non-JSON lines
            }
        };
        _proc.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                OnEvent?.Invoke(new TikTokBridgeEvent { Type = "status", State = "error", Message = e.Data });
        };

        _proc.Start();
        _proc.BeginOutputReadLine();
        _proc.BeginErrorReadLine();
    }

    public void Connect(string username)
    {
        EnsureStarted();
        SendCommand(new { cmd = "connect", username });
    }

    public void Disconnect()
    {
        if (!IsRunning) return;
        SendCommand(new { cmd = "disconnect" });
    }

    private void SendCommand(object payload)
    {
        if (_proc is not { HasExited: false }) return;
        var json = JsonSerializer.Serialize(payload);
        _proc.StandardInput.WriteLine(json);
        _proc.StandardInput.Flush();
    }

    public void Dispose()
    {
        try
        {
            if (_proc is { HasExited: false })
            {
                SendCommand(new { cmd = "exit" });
                if (!_proc.WaitForExit(1000))
                    _proc.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Ignore shutdown errors
        }
        _proc?.Dispose();
        _proc = null;
    }
}
