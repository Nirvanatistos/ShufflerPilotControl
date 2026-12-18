using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using ShufflerPilotControl.Models;

namespace ShufflerPilotControl.Services;

public static class RomValidator
{
    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int k = 0; k < 8; k++)
                c = (c & 1) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
            table[i] = c;
        }
        return table;
    }

    private static uint ComputeCrc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in data)
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFFu;
    }

    public static List<RomScanItem> ScanDirectory(string gamesDir, GamesCatalog catalog, string lang, string databaseDirectory)
    {
        var results = new List<RomScanItem>();
        if (!Directory.Exists(gamesDir)) return results;

        var files = Directory.GetFiles(gamesDir).Where(GameImport.IsGameFile).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        var names = ReadGameDatabase(databaseDirectory);

        foreach (var file in files)
        {
            results.Add(InspectRom(file, catalog, lang, names));
        }
        return results;
    }

    private static Dictionary<string, string> ReadGameDatabase(string directory)
    {
        var games = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in new[] { "sega_md", "nes", "goodnes", "neshomebrew", "snes", "n64" })
        {
            string path = Path.Combine(directory, $"gamedb_{name}.txt");
            if (!File.Exists(path)) continue;
            foreach (string line in File.ReadLines(path))
            {
                var fields = line.Split('\t', 4);
                if (fields.Length >= 3 && fields[0].Length == 40)
                    games.TryAdd(fields[0], fields[2]);
            }
        }
        return games;
    }

    public static RomScanItem InspectRom(string filePath, GamesCatalog catalog, string lang, IReadOnlyDictionary<string, string>? names = null)
    {
        var item = new RomScanItem
        {
            FileName = Path.GetFileName(filePath),
            FullPath = filePath,
            System = GuessSystem(Path.GetExtension(filePath))
        };

        try
        {
            var ext = Path.GetExtension(filePath).ToLowerInvariant();
            var info = new FileInfo(filePath);
            if (info.Length == 0) throw new IOException(lang == "en" ? "Empty file." : "Archivo vacío.");
            item.FileStamp = $"{info.Length}:{info.LastWriteTimeUtc.Ticks}";
            if (!GameImport.IsGameFile(filePath)) throw new IOException(lang == "en" ? "Unsupported game format." : "Formato de juego no admitido.");
            byte[] data;
            string innerExt = ext;

            if (ext == ".zip")
            {
                using var archive = ZipFile.OpenRead(filePath);
                if (archive.Entries.Any(e => GuessSystem(Path.GetExtension(e.Name)) == "N64"))
                    throw new IOException(lang == "en" ? "Extract the N64 ROM before importing." : "Extrae la ROM de Nintendo 64 antes de importarla.");
                var cartridges = archive.Entries.Where(e => e.Length > 0 &&
                    Path.GetExtension(e.Name).ToLowerInvariant() is ".nes" or ".fds" or ".sfc" or ".smc" or ".md" or ".gen" or ".smd" or ".bin").ToArray();
                if (cartridges.Length == 0)
                {
                    throw new IOException(lang == "en" ? "The ZIP must contain one supported cartridge." : "El ZIP debe contener un cartucho de una consola admitida.");
                }
                if (cartridges.Length != 1) throw new IOException(lang == "en" ? "Import one ROM per ZIP." : "Importa una ROM por ZIP.");
                var entry = cartridges[0];
                innerExt = Path.GetExtension(entry.Name).ToLowerInvariant();
                item.System = GuessSystem(innerExt);
                if (entry.Length > 64 * 1024 * 1024)
                {
                    item.StatusMessage = lang == "en" ? "Large ROM (Universal effects ready)" : "ROM grande (Efectos universales listos)";
                    return item;
                }
                using var stream = entry.Open();
                using var ms = new MemoryStream();
                stream.CopyTo(ms);
                data = ms.ToArray();
            }
            else
            {
                var fi = new FileInfo(filePath);
                if (fi.Length > 64 * 1024 * 1024)
                {
                    item.StatusMessage = lang == "en" ? "Disc/Large ROM (Universal effects ready)" : "ROM de disco (Efectos universales listos)";
                    return item;
                }
                data = File.ReadAllBytes(filePath);
            }
            if (innerExt == ".bin" && (data.Length < 0x104 || !data.AsSpan(0x100, 4).SequenceEqual("SEGA"u8)))
                throw new IOException(lang == "en" ? "This BIN does not have a Sega cartridge header." : "El archivo BIN no tiene cabecera de cartucho Sega.");

            item.Crc32 = ComputeCrc32(data).ToString("X8");
            item.HeaderlessCrc32 = item.Crc32;
            if (item.System == "N64")
            {
                NormalizeN64(data);
                item.HeaderlessCrc32 = ComputeCrc32(data).ToString("X8");
            }

            // Strip 512-byte SMC header for SNES if present
            if ((innerExt == ".smc" || innerExt == ".sfc") && data.Length % 1024 == 512)
            {
                item.HeaderlessCrc32 = ComputeCrc32(data.AsSpan(512)).ToString("X8");
            }
            // Strip 16-byte iNES header for NES if present
            else if (innerExt == ".nes" && data.Length > 16 && data[0] == 'N' && data[1] == 'E' && data[2] == 'S' && data[3] == 0x1A)
            {
                item.HeaderlessCrc32 = ComputeCrc32(data.AsSpan(16)).ToString("X8");
            }

            foreach (var game in catalog.Games)
            {
                if (game.ValidCrc32.Any(c => c.Equals(item.Crc32, StringComparison.OrdinalIgnoreCase) || c.Equals(item.HeaderlessCrc32, StringComparison.OrdinalIgnoreCase)))
                {
                    item.MatchedGameId = game.Id;
                    item.MatchedGameTitle = game.Title;
                    item.System = game.System;
                    item.Status = RomMatchStatus.ExactMatch;
                    item.StatusMessage = lang == "en"
                        ? $"Verified pack: {game.Title} ({game.Region})"
                        : $"Pack verificado: {game.Title} ({game.Region})";
                    return item;
                }

                var wrong = game.WrongVersions.FirstOrDefault(w =>
                    w.Crc32.Equals(item.Crc32, StringComparison.OrdinalIgnoreCase) ||
                    w.Crc32.Equals(item.HeaderlessCrc32, StringComparison.OrdinalIgnoreCase));
                if (wrong != null)
                {
                    item.MatchedGameId = game.Id;
                    item.MatchedGameTitle = game.Title;
                    item.System = game.System;
                    item.Status = RomMatchStatus.WrongVersion;
                    item.StatusMessage = lang == "en" ? wrong.WarningEn : wrong.WarningEs;
                    return item;
                }
            }

            item.Status = RomMatchStatus.UniversalOnly;
            string label = lang == "en" ? "Universal effects" : "Efectos universales";
            if (names != null && (names.TryGetValue(Convert.ToHexString(SHA1.HashData(data)), out var title) ||
                (innerExt is ".sfc" or ".smc" && data.Length % 1024 == 512 &&
                names.TryGetValue(Convert.ToHexString(SHA1.HashData(data.AsSpan(512))), out title))))
                label = $"{title} · {label}";
            item.StatusMessage = label;
        }
        catch (Exception ex)
        {
            item.Status = RomMatchStatus.Invalid;
            item.StatusMessage = ex.Message;
        }

        return item;
    }

    private static string GuessSystem(string ext) => ext.ToLowerInvariant() switch
    {
        ".gb" => "GB",
        ".gbc" => "GBC",
        ".gba" => "GBA",
        ".nes" or ".fds" => "NES",
        ".smc" or ".sfc" => "SNES",
        ".z64" or ".n64" or ".v64" => "N64",
        ".md" or ".gen" or ".smd" or ".bin" => "GEN",
        _ => "ROM"
    };

    private static void NormalizeN64(byte[] data)
    {
        if (data.Length < 0x1000 || data.Length % 4 != 0) throw new IOException("ROM de Nintendo 64 incompleta.");
        uint magic = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data);
        int unit = magic switch
        {
            0x80371240 => 1,
            0x37804012 => 2,
            0x40123780 => 4,
            _ => throw new IOException("Cabecera de Nintendo 64 inválida. Usa un cartucho .z64, .n64 o .v64 sin comprimir.")
        };
        if (unit == 1) return;
        for (int i = 0; i < data.Length; i += unit) data.AsSpan(i, unit).Reverse();
    }
}
