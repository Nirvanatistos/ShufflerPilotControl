using System.IO;

namespace ShufflerPilotControl.Services;

internal static class GameImport
{
    public const string FilePatterns = "*.md;*.gen;*.smd;*.bin;*.nes;*.fds;*.sfc;*.smc;*.z64;*.n64;*.v64;*.gb;*.gbc;*.gba;*.zip";

    private static readonly HashSet<string> Extensions = FilePatterns.Split(';')
        .Select(pattern => pattern[1..]).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static bool IsGameFile(string path) =>
        !Path.GetFileName(path).StartsWith('.') && Extensions.Contains(Path.GetExtension(path));

    public static bool Copy(string source, string gamesDirectory)
    {
        if (!IsGameFile(source)) throw new IOException("Formato no admitido. Para N64, importa .z64, .n64 o .v64 sin comprimir.");

        string target = Path.Combine(gamesDirectory, Path.GetFileName(source));
        if (source.Equals(target, StringComparison.OrdinalIgnoreCase)) return false;
        if (File.Exists(target))
        {
            if (new FileInfo(source).Length == new FileInfo(target).Length &&
                Hash(source).SequenceEqual(Hash(target))) return false;
            throw new IOException($"Ya existe un archivo distinto con el nombre {Path.GetFileName(target)}.");
        }
        Directory.CreateDirectory(gamesDirectory);
        string temporary = Path.Combine(gamesDirectory, $".import-{Guid.NewGuid():N}");
        try
        {
            File.Copy(source, temporary);
            File.Move(temporary, target);
        }
        finally
        {
            File.Delete(temporary);
        }
        return true;
    }

    private static byte[] Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return System.Security.Cryptography.SHA256.HashData(stream);
    }
}
