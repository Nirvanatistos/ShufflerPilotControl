using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using ShufflerPilotControl.Models;

namespace ShufflerPilotControl.Services;

public class BizHawkService : IDisposable
{
    private readonly ConfigStore _store;
    private Process? _emuProc;
    private IntPtr _emuWindow;
    private int _cmdSeq = 1;
    private readonly object _cmdLock = new();
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonSerializerOptions CommandJsonOpts = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public string IpcDir => Path.Combine(_store.ShufflerDir, "ccp-ipc");
    public string InboxDir => Path.Combine(IpcDir, "inbox");
    public string StatusFile => Path.Combine(IpcDir, "status.json");
    public string StartupErrorFile => Path.Combine(IpcDir, "error.log");
    public string ProbeResultsFile => Path.Combine(IpcDir, "probe.tsv");

    private string SessionsDirectory => Path.Combine(_store.ShufflerDir, "ccp-sessions");
    internal static string SessionPath(string id) =>
        Guid.TryParseExact(id, "N", out var guid) ? $"ccp-sessions/{guid:N}" : "";
    private string SessionConfig(string id) => Path.Combine(_store.ShufflerDir,
        SessionPath(id) is { Length: > 0 } root ? $"{root}/config.lua" : "shuffler-src/config.lua");
    private string StatesPath(string id) => Path.Combine(_store.ShufflerDir,
        SessionPath(id) is { Length: > 0 } root ? $"{root}/states" : "games/.savestates");

    internal IEnumerable<SavedSessionOption> GetSessions()
    {
        yield return new("", "Partida anterior");
        if (!Directory.Exists(SessionsDirectory)) yield break;
        foreach (var directory in Directory.EnumerateDirectories(SessionsDirectory))
        {
            string id = Path.GetFileName(directory);
            string nameFile = Path.Combine(directory, "name.txt");
            if (SessionPath(id).Length > 0 && File.Exists(nameFile))
                yield return new(id, File.ReadAllText(nameFile));
        }
    }

    internal string CreateWorkingSession(string? copyFrom)
    {
        string id = Guid.NewGuid().ToString("N");
        string directory = Path.Combine(SessionsDirectory, id);
        Directory.CreateDirectory(directory);
        if (copyFrom != null && File.Exists(SessionConfig(copyFrom)))
            File.Copy(SessionConfig(copyFrom), SessionConfig(id));
        if (copyFrom != null && Directory.Exists(StatesPath(copyFrom)))
        {
            Directory.CreateDirectory(StatesPath(id));
            foreach (var source in Directory.EnumerateFiles(StatesPath(copyFrom)))
                File.Copy(source, Path.Combine(StatesPath(id), Path.GetFileName(source)));
        }
        if (copyFrom != null)
        {
            var checkpoint = SessionPath(copyFrom) is { Length: > 0 } path
                ? Path.Combine(_store.ShufflerDir, path, "checkpoint.state")
                : Path.Combine(IpcDir, "checkpoint.state");
            if (File.Exists(checkpoint)) File.Copy(checkpoint, Path.Combine(directory, "checkpoint.state"));
        }
        return id;
    }

    internal void RenameSession(string id, string name)
    {
        if (SessionPath(id).Length == 0 || !HasSession(id))
            throw new InvalidOperationException("Selecciona una partida guardada.");
        if (GetSessions().Any(session => session.Id != id && session.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Ya existe una partida con ese nombre.");
        File.WriteAllText(Path.Combine(SessionsDirectory, id, "name.txt"), name);
    }

    internal string CommitWorkingSession(string id, string? replaceId, string name)
    {
        if (SessionPath(id).Length == 0 || !HasSession(id))
            throw new InvalidOperationException("No se encontró el estado de la partida.");
        var source = Path.Combine(SessionsDirectory, id);
        File.WriteAllText(Path.Combine(source, "name.txt"), name);
        if (replaceId == null || SessionPath(replaceId).Length == 0) return id;

        var destination = Path.Combine(SessionsDirectory, replaceId);
        var backup = Path.Combine(SessionsDirectory, Guid.NewGuid().ToString("N"));
        Directory.Move(destination, backup);
        try { Directory.Move(source, destination); }
        catch
        {
            Directory.Move(backup, destination);
            throw;
        }
        try { DiscardWorkingSession(Path.GetFileName(backup)); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return replaceId;
    }

    internal void DiscardWorkingSession(string id)
    {
        if (SessionPath(id).Length == 0) return;
        var root = Path.GetFullPath(SessionsDirectory);
        var target = Path.GetFullPath(Path.Combine(root, id));
        if (!string.Equals(Path.GetDirectoryName(target), root, StringComparison.OrdinalIgnoreCase) ||
            !Directory.Exists(target) || File.GetAttributes(target).HasFlag(FileAttributes.ReparsePoint)) return;
        Directory.Delete(target, recursive: true);
    }

    internal bool HasSession(string id) => File.Exists(SessionConfig(id));

    internal void SetSessionPaused(bool paused)
    {
        var marker = Path.Combine(IpcDir, "session-paused.flag");
        if (paused) File.WriteAllText(marker, "");
        else File.Delete(marker);
    }

    public bool IsRunning => _emuProc is { HasExited: false };

    public BizHawkService(ConfigStore store)
    {
        _store = store;
        Directory.CreateDirectory(InboxDir);
    }

    public List<string> GetAvailablePlugins()
    {
        var dir = Path.Combine(_store.ShufflerDir, "plugins");
        if (!Directory.Exists(dir)) return new();
        return Directory.GetFiles(dir, "*.lua")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(n => !string.IsNullOrWhiteSpace(n) && n != "countdown")
            .OrderBy(n => n == "shufflerpilotcontrol" ? "" : n, StringComparer.OrdinalIgnoreCase)
            .ToList()!;
    }

    public void Launch(AppConfig cfg, IReadOnlyList<RomScanItem> games, bool probe = false, string? firstGame = null,
        string? sessionOverride = null, bool controlsOnly = false)
    {
        if (IsRunning) return;
        Stop();

        var emuExe = Path.Combine(_store.BizHawkDir, "EmuHawk.exe");
        if (!File.Exists(emuExe))
            throw new FileNotFoundException("EmuHawk.exe not found in BizHawk folder.", emuExe);

        Directory.CreateDirectory(IpcDir);
        Directory.CreateDirectory(InboxDir);
        File.Delete(StatusFile);
        File.Delete(StartupErrorFile);
        File.Delete(ProbeResultsFile);
        File.Delete(Path.Combine(IpcDir, "save-request.flag"));
        File.Delete(Path.Combine(IpcDir, "save-reply.txt"));
        SetSessionPaused(false);
        InstallScript("ccp-boot.lua", _store.ShufflerDir);
        InstallScript("shufflerpilotcontrol.lua", Path.Combine(_store.ShufflerDir, "plugins"));

        // Clean previous inbox files and reset command sequence
        foreach (var f in Directory.GetFiles(InboxDir))
        {
            try { File.Delete(f); } catch { }
        }
        lock (_cmdLock) { _cmdSeq = 1; }

        Directory.CreateDirectory(Path.Combine(_store.ShufflerDir, "output-info"));
        File.WriteAllLines(Path.Combine(IpcDir, "games.txt"), games.Select(game => game.FileName));
        var firstGameFile = Path.Combine(IpcDir, "first-game.txt");
        if (firstGame == null) File.Delete(firstGameFile);
        else File.WriteAllText(firstGameFile, firstGame);
        var probeFlag = Path.Combine(IpcDir, "probe.flag");
        if (probe)
        {
            File.WriteAllText(probeFlag, "");
        }
        else
        {
            File.Delete(probeFlag);
            var session = sessionOverride ?? cfg.SavedSession;
            PrepareSavestates(session);
            WriteShufflerConfigLua(cfg, session);
            var sh = cfg.Shuffler;
            File.WriteAllText(Path.Combine(IpcDir, "session-options.lua"),
                $"return {{ countdown = {LuaBoolean(sh.ShowCountdown)}, input_corner = \"{EscapeLua(cfg.InputCorner)}\", " +
                $"session = \"{SessionPath(session)}\", hotkey = \"{EscapeLua(sh.CompleteHotkey)}\", " +
                $"min_swap = {Math.Min(sh.MinSwapSeconds, sh.MaxSwapSeconds)}, max_swap = {Math.Max(sh.MinSwapSeconds, sh.MaxSwapSeconds)}, " +
                $"auto_shuffle = {LuaBoolean(!controlsOnly && sh.AutoShuffle && cfg.EnableShuffler)}, shuffle_enabled = {LuaBoolean(!controlsOnly && cfg.EnableShuffler)}, " +
                $"random_order = {LuaBoolean(sh.RandomOrder)}, output_files = {sh.OutputFilesMode} }}");
        }

        var psi = new ProcessStartInfo
        {
            FileName = emuExe,
            WorkingDirectory = _store.ShufflerDir,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        ConfigureWindowedMode();
        psi.ArgumentList.Add("--lua=" + Path.Combine(_store.ShufflerDir, "ccp-boot.lua"));

        _emuProc = Process.Start(psi);
    }

    private void ConfigureWindowedMode()
    {
        var path = Path.Combine(_store.BizHawkDir, "config.ini");
        if (!File.Exists(path)) return;
        var config = JsonNode.Parse(File.ReadAllText(path))?.AsObject();
        if (config == null) return;
        config["StartFullscreen"] = false;
        config["DispChromeAllowDoubleClickFullscreen"] = false;
        // The foreground window belongs to WPF when EmuHawk is a child window.
        config["AcceptBackgroundInput"] = true;
        config["AcceptBackgroundInputControllerOnly"] = true;
        config["RunInBackground"] = true;
        // Lua speed percentages use BizHawk's clock throttle.
        config["ClockThrottle"] = true;
        config["VSyncThrottle"] = false;
        config["SoundThrottle"] = false;
        config["SuperHawkThrottle"] = false;
        config["Unthrottled"] = false;
        config["SpeedPercent"] = 100;
        if (config["HotkeyBindings"] is JsonObject hotkeys) hotkeys["Full Screen"] = "";
        File.WriteAllText(path, config.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    private void PrepareSavestates(string session)
    {
        var states = StatesPath(session);
        Directory.CreateDirectory(states);
        var initialStates = Path.Combine(_store.ShufflerDir, "start-states");
        if (Directory.Exists(initialStates))
        {
            foreach (var source in Directory.EnumerateFiles(initialStates, "*", new EnumerationOptions { RecurseSubdirectories = true }))
            {
                var destination = Path.Combine(states, Path.GetRelativePath(initialStates, source));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                if (!File.Exists(destination)) File.Copy(source, destination, overwrite: false);
            }
        }
    }

    private static void InstallScript(string name, string directory)
    {
        Directory.CreateDirectory(directory);
        using var source = typeof(BizHawkService).Assembly.GetManifestResourceStream(name)!;
        using var destination = File.Create(Path.Combine(directory, name));
        source.CopyTo(destination);
    }

    internal bool SaveActiveGame()
    {
        if (!IsRunning) return false;
        var reply = Path.Combine(IpcDir, "save-reply.txt");
        File.Delete(reply);
        File.WriteAllText(Path.Combine(IpcDir, "save-request.flag"), "");
        var wait = Stopwatch.StartNew();
        while (IsRunning && wait.ElapsedMilliseconds < 3500)
        {
            if (File.Exists(reply))
            {
                try
                {
                    string result = File.ReadAllText(reply);
                    if (result is "ok" or "error") return result == "ok";
                }
                catch (IOException) { }
            }
            Thread.Sleep(25);
        }
        return false;
    }

    public void Stop(bool save = true)
    {
        try
        {
            if (_emuProc is { HasExited: false })
            {
                if (save && ReadStatus() is { Running: true, SystemId: not "NULL" })
                    SaveActiveGame();
                if (_emuWindow != IntPtr.Zero)
                    PostMessage(_emuWindow, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
                else
                    _emuProc.CloseMainWindow();
                if (!_emuProc.WaitForExit(5000))
                {
                    _emuProc.Kill();
                    _emuProc.WaitForExit(1500);
                }
            }
        }
        catch { }
        _emuProc?.Dispose();
        _emuProc = null;
        _emuWindow = IntPtr.Zero;
    }

    public void ClearSavestates(string session)
    {
        var statesDir = StatesPath(session);
        if (Directory.Exists(statesDir))
            Directory.Delete(statesDir, recursive: true);

        var cfgLua = SessionConfig(session);
        if (File.Exists(cfgLua))
            File.Delete(cfgLua);
    }

    public void WriteShufflerConfigLua(AppConfig cfg, string? session = null)
    {
        var sh = cfg.Shuffler;
        var configLuaPath = SessionConfig(session ?? cfg.SavedSession);

        // If resuming and config.lua already exists, let shuffler keep existing state and apply live updates after launch
        if (File.Exists(configLuaPath))
            return;

        var pluginsBuilder = new StringBuilder();
        var enabled = new HashSet<string>(sh.EnabledPlugins, StringComparer.OrdinalIgnoreCase)
        {
            "shufflerpilotcontrol"
        };

        foreach (var p in enabled.OrderBy(x => x))
        {
            if (p.Equals("shufflerpilotcontrol", StringComparison.OrdinalIgnoreCase))
            {
                pluginsBuilder.AppendLine($@"		[""{p}""] = {{
			[""settings""] = {{
				[""ipc_dir""] = ""ccp-ipc"",
				[""show_osd""] = {(cfg.ShowOsdAlerts ? "true" : "false")},
			}},
			[""state""] = {{}},
		}},");
            }
            else
            {
                pluginsBuilder.AppendLine($@"		[""{p}""] = {{
			[""settings""] = {{}},
			[""state""] = {{}},
		}},");
            }
        }

        int minSwap = Math.Min(sh.MinSwapSeconds, sh.MaxSwapSeconds);
        int maxSwap = Math.Max(sh.MinSwapSeconds, sh.MaxSwapSeconds);
        int shuffleIdx = sh.RandomOrder ? -1 : 0;
        int seed = Random.Shared.Next(1, 99999999);

        var lua = $@"config=
{{
	[""auto_shuffle""] = {(sh.AutoShuffle && cfg.EnableShuffler ? "true" : "false")},
	[""completed_games""] = {{}},
	[""frame_count""] = 0,
	[""game_frame_count""] = {{}},
	[""game_swaps""] = {{}},
	[""hk_complete""] = """",
	[""max_swap""] = {maxSwap},
	[""min_swap""] = {minSwap},
	[""nseed""] = {seed},
	[""output_files""] = {sh.OutputFilesMode},
	[""plugins""] = {{
{pluginsBuilder}	}},
	[""seed""] = {seed},
	[""shuffle_index""] = {shuffleIdx},
	[""total_swaps""] = 0,
}}";

        Directory.CreateDirectory(Path.GetDirectoryName(configLuaPath)!);
        File.WriteAllText(configLuaPath, lua);
    }

    public int? SendCommand(Dictionary<string, object> cmd)
    {
        if (!IsRunning) return null;
        lock (_cmdLock)
        {
            Directory.CreateDirectory(InboxDir);
            var tmp = Path.Combine(InboxDir, $"{_cmdSeq:D6}.tmp");
            var dst = Path.Combine(InboxDir, $"{_cmdSeq:D6}.json");
            File.WriteAllText(tmp, JsonSerializer.Serialize(cmd, CommandJsonOpts));
            File.Move(tmp, dst, overwrite: true);
            return _cmdSeq++;
        }
    }

    public void UpdateShufflerLive(ShufflerSettings sh, bool enabled)
    {
        if (!IsRunning) return;
        SendCommand(new Dictionary<string, object>
        {
            ["action"] = "update_shuffler",
            ["min_swap"] = Math.Min(sh.MinSwapSeconds, sh.MaxSwapSeconds),
            ["max_swap"] = Math.Max(sh.MinSwapSeconds, sh.MaxSwapSeconds),
            ["auto_shuffle"] = sh.AutoShuffle && enabled,
            ["shuffle_enabled"] = enabled,
            ["random_order"] = sh.RandomOrder,
            ["hotkey"] = sh.CompleteHotkey,
            ["countdown"] = sh.ShowCountdown,
            ["output_files"] = sh.OutputFilesMode
        });
    }

    public BizHawkStatus? ReadStatus()
    {
        if (!File.Exists(StatusFile)) return null;
        try
        {
            var json = File.ReadAllText(StatusFile, Encoding.UTF8);
            return JsonSerializer.Deserialize<BizHawkStatus>(json, JsonOpts);
        }
        catch
        {
            return null;
        }
    }

    internal bool AttachTo(EmulatorHost host)
    {
        if (_emuProc is not { HasExited: false } process) return false;
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out uint processId);
            if (processId != process.Id || !IsWindowVisible(window)) return true;
            var title = new StringBuilder(256);
            GetWindowText(window, title, title.Capacity);
            string text = title.ToString();
            if (text.Equals("Lua Console", StringComparison.Ordinal))
                ShowWindowAsync(window, 0); // SW_HIDE keeps the script running
            else if (_emuWindow == IntPtr.Zero &&
                     (text.StartsWith("BizHawk", StringComparison.Ordinal) ||
                      text.EndsWith(" - BizHawk", StringComparison.Ordinal)))
                _emuWindow = window;
            return true;
        }, IntPtr.Zero);
        return host.Attach(_emuWindow);
    }

    private static string LuaBoolean(bool value) => value ? "true" : "false";

    private static string EscapeLua(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"")
        .Replace("\r", "\\r").Replace("\n", "\\n");

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    private delegate bool EnumWindowsCallback(IntPtr window, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder title, int capacity);
    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(IntPtr window, int command);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    public void Dispose()
    {
        Stop();
    }
}
