using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using ShufflerPilotControl.Models;
using Microsoft.Win32;

namespace ShufflerPilotControl;

public partial class MainWindow
{
    private IEnumerable<TikTokGiftInfo> GiftOptions() =>
        _giftsCatalog.Gifts.Concat(_cfg.LearnedGifts.Values).DistinctBy(gift => (gift.Id, gift.NameEs, gift.NameEn));

    private IEnumerable<string> GiftNames() => GiftOptions()
        .Select(gift => _cfg.Language == "en" ? gift.NameEn : gift.NameEs)
        .Where(name => !string.IsNullOrWhiteSpace(name))
        .Distinct(StringComparer.OrdinalIgnoreCase);

    private static int ReadGiftId(string input)
    {
        var match = Regex.Match(input.Trim(), "^(?:gift\\s*)?#([1-9][0-9]*)$", RegexOptions.IgnoreCase);
        return match.Success && int.TryParse(match.Groups[1].Value, out int id) ? id : 0;
    }

    private TikTokGiftInfo? ResolveGift(string name, int id = 0)
    {
        if (id == 0) id = ReadGiftId(name);
        if (id > 0)
            return _cfg.LearnedGifts.GetValueOrDefault(id) ?? _giftsCatalog.Gifts.FirstOrDefault(gift => gift.Id == id);
        var matches = GiftOptions().Where(gift => SameGiftName(gift.NameEs, name) || SameGiftName(gift.NameEn, name))
            .DistinctBy(gift => gift.Id).Take(2).ToArray();
        if (matches.Length != 1) return null;
        return _cfg.LearnedGifts.GetValueOrDefault(matches[0].Id) ?? matches[0];
    }

    private bool LearnGift(int id, string name, int coins)
    {
        if (id <= 0 || string.IsNullOrWhiteSpace(name) || ReadGiftId(name) != 0) return false;
        string cleaned = name.Trim();
        if (_cfg.LearnedGifts.TryGetValue(id, out var previous) && previous.NameEs == cleaned && previous.Coins == coins)
            return false;
        _cfg.LearnedGifts[id] = new TikTokGiftInfo { Id = id, NameEs = cleaned, NameEn = cleaned, Coins = Math.Max(0, coins) };
        return true;
    }

    private void UpdateLearnedGiftPickers()
    {
        bool exact = (CmbRuleMatchType.SelectedValue as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString() == "ExactGift";
        foreach (string name in GiftNames())
        {
            if (!CmbSimGift.Items.Contains(name)) CmbSimGift.Items.Add(name);
            if (exact && !CmbRuleGiftPicker.Items.Contains(name)) CmbRuleGiftPicker.Items.Add(name);
        }
    }

    private void BtnImportGifts_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Importar catálogo de regalos", Filter = "Catálogo JSON|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            using var source = File.OpenRead(dialog.FileName);
            using var json = JsonDocument.Parse(source);
            var entries = json.RootElement;
            if (entries.ValueKind == JsonValueKind.Object && entries.TryGetProperty("data", out var data)) entries = data;
            if (entries.ValueKind == JsonValueKind.Object && entries.TryGetProperty("gifts", out var gifts)) entries = gifts;
            if (entries.ValueKind != JsonValueKind.Array) throw new JsonException("Se esperaba una lista de regalos.");
            int added = 0;
            foreach (var gift in entries.EnumerateArray())
            {
                if (gift.ValueKind != JsonValueKind.Object) continue;
                var name = ReadText(gift, "name", "nameEs", "nameEn");
                int id = ReadNumber(gift, "id", "gift_id", "giftId");
                int value = ReadNumber(gift, "diamond_count", "diamondCount", "coins");
                if (LearnGift(id, name, value)) added++;
            }
            _store.SaveConfig(_cfg);
            UpdateLearnedGiftPickers();
            MessageBox.Show($"{added} regalos nuevos o actualizados.", "Catálogo de regalos");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            MessageBox.Show(ex.Message, "Catálogo de regalos");
        }
    }

    private static string ReadText(JsonElement item, params string[] keys)
    {
        foreach (var key in keys)
            if (item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String)
                return value.GetString() ?? "";
        return "";
    }

    private static int ReadNumber(JsonElement item, params string[] keys)
    {
        foreach (var key in keys)
            if (item.TryGetProperty(key, out var value) && int.TryParse(value.ToString(), out int number))
                return number;
        return 0;
    }
}
