using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShufflerPilotControl.Services;

public sealed class GitHubReleaseInfo
{
    [JsonPropertyName("tag_name")] public string TagName { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("body")] public string Body { get; set; } = "";
    [JsonPropertyName("published_at")] public DateTime PublishedAt { get; set; }
    [JsonPropertyName("prerelease")] public bool Prerelease { get; set; }
    [JsonPropertyName("assets")] public List<GitHubAssetInfo> Assets { get; set; } = [];
    public string CleanVersion => TagName.TrimStart('v', 'V');
    public GitHubAssetInfo? InstallerAsset => Assets.FirstOrDefault(a =>
        a.Name == $"ShufflerPilotControl-Setup-v{CleanVersion}.exe" && a.Size > 0);
}

public sealed class GitHubAssetInfo
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonPropertyName("digest")] public string? Digest { get; set; }
    [JsonPropertyName("browser_download_url")] public string BrowserDownloadUrl { get; set; } = "";
}

public sealed class GitHubUpdaterService(ConfigStore store)
{
    private const string Repository = "Nirvanatistos/ShufflerPilotControl";

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ShufflerPilotControl/2.0");
        return http;
    }

    public async Task<List<GitHubReleaseInfo>> FetchReleasesAsync()
    {
        using var http = CreateClient();
        using var response = await http.GetAsync($"https://api.github.com/repos/{Repository}/releases?per_page=100");
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync();
        return (JsonSerializer.Deserialize<List<GitHubReleaseInfo>>(json) ?? [])
            .Where(r => !r.Prerelease && Version.TryParse(r.CleanVersion, out _) && r.InstallerAsset != null)
            .OrderByDescending(r => Version.Parse(r.CleanVersion)).ToList();
    }

    public static bool IsNewerVersion(string candidate, string current) =>
        Version.TryParse(candidate, out var next) && Version.TryParse(current, out var installed) && next > installed;

    public async Task DownloadAndInstallAsync(GitHubReleaseInfo release, IProgress<double>? progress = null)
    {
        var asset = release.InstallerAsset ?? throw new InvalidOperationException("La versión no tiene instalador.");
        var expectedUrl = $"https://github.com/{Repository}/releases/download/{release.TagName}/{asset.Name}";
        if (!string.Equals(asset.BrowserDownloadUrl, expectedUrl, StringComparison.OrdinalIgnoreCase) ||
            asset.Digest is not { Length: 71 } digest || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("GitHub no publicó una huella verificable para el instalador.");

        var tempDir = Directory.CreateTempSubdirectory("ShufflerPilotControl-");
        var installer = Path.Combine(tempDir.FullName, asset.Name);
        try
        {
            using var http = CreateClient();
            using var response = await http.GetAsync(expectedUrl, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            await using (var remote = await response.Content.ReadAsStreamAsync())
            await using (var local = File.Create(installer))
            {
                var buffer = new byte[65536];
                long total = 0;
                int read;
                while ((read = await remote.ReadAsync(buffer)) > 0)
                {
                    total += read;
                    if (total > asset.Size) throw new IOException("El tamaño del instalador supera el declarado por GitHub.");
                    await local.WriteAsync(buffer.AsMemory(0, read));
                    progress?.Report(100.0 * total / asset.Size);
                }
                if (total != asset.Size) throw new IOException("La descarga está incompleta.");
            }

            byte[] hash;
            await using (var file = File.OpenRead(installer)) hash = await SHA256.HashDataAsync(file);
            if (!digest.AsSpan(7).Equals(Convert.ToHexString(hash), StringComparison.OrdinalIgnoreCase))
                throw new IOException("La huella SHA-256 del instalador no coincide.");

            static string Literal(string path) => "'" + path.Replace("'", "''") + "'";
            var appExe = Path.Combine(store.AppRoot, "ShufflerPilotControl.exe");
            var args = $"/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /DIR=\"{store.AppRoot}\"";
            var script = $$"""
                Wait-Process -Id {{Environment.ProcessId}} -ErrorAction SilentlyContinue
                try {
                    $result = Start-Process -FilePath {{Literal(installer)}} -ArgumentList {{Literal(args)}} -Wait -PassThru
                    if ($result.ExitCode -ne 0) { throw "El instalador terminó con el código $($result.ExitCode)." }
                    Start-Process -FilePath {{Literal(appExe)}} -ArgumentList '--show-changelog'
                } catch {
                    Add-Type -AssemblyName PresentationFramework
                    [System.Windows.MessageBox]::Show($_.Exception.Message, 'No se pudo actualizar') | Out-Null
                    if (Test-Path -LiteralPath {{Literal(appExe)}}) { Start-Process -FilePath {{Literal(appExe)}} }
                } finally {
                    Remove-Item -LiteralPath {{Literal(installer)}} -ErrorAction SilentlyContinue
                    Remove-Item -LiteralPath {{Literal(tempDir.FullName)}} -ErrorAction SilentlyContinue
                }
                """;
            var shell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            var start = new ProcessStartInfo(shell) { CreateNoWindow = true, UseShellExecute = false };
            start.ArgumentList.Add("-NoProfile");
            start.ArgumentList.Add("-EncodedCommand");
            start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
            using var helper = Process.Start(start) ?? throw new IOException("No se pudo iniciar el actualizador.");
        }
        catch
        {
            if (File.Exists(installer)) File.Delete(installer);
            tempDir.Delete();
            throw;
        }
    }
}
