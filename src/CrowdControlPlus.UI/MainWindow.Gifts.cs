using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ShufflerPilotControl.Models;
using Microsoft.Win32;

namespace ShufflerPilotControl;

public partial class MainWindow
{
    private IEnumerable<TikTokGiftInfo> GiftOptions() =>
        _giftsCatalog.Gifts.Concat(_cfg.LearnedGifts.Values).DistinctBy(gift => (gift.Id, gift.NameEs, gift.NameEn));

    private string GiftName(TikTokGiftInfo gift) => _cfg.Language == "en" ? gift.NameEn : gift.NameEs;

    private string GiftLabel(TikTokGiftInfo gift)
    {
        string price = gift.Coins <= 0
            ? (_cfg.Language == "en" ? "price unavailable" : "precio no confirmado")
            : gift.Coins == 1
                ? (_cfg.Language == "en" ? "1 coin" : "1 moneda")
                : $"{gift.Coins} {(_cfg.Language == "en" ? "coins" : "monedas")}";
        return $"{GiftName(gift)} ({price})";
    }

    private IEnumerable<TikTokGiftInfo> PickerGifts() => GiftOptions()
        .Where(gift => !string.IsNullOrWhiteSpace(GiftName(gift)))
        .GroupBy(GiftLabel, StringComparer.OrdinalIgnoreCase)
        .Select(group => group.OrderByDescending(gift => gift.Id > 0)
            .ThenByDescending(gift => gift.Coins > 0).First());

    private IEnumerable<string> GiftNames() => PickerGifts().Select(GiftLabel);

    private string _giftSearchPrefix = "";

    private bool FilteringExactGifts =>
        (CmbRuleMatchType?.SelectedItem as ComboBoxItem)?.Tag?.ToString() == "ExactGift";

    private static bool GiftLabelStartsWith(string label, string prefix) =>
        label.StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase) ||
        (label.StartsWith("Flor blanca (nombre sin confirmar)", StringComparison.Ordinal) &&
            "Rosa blanca".StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase));

    private void RuleGiftPicker_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!FilteringExactGifts || e.OriginalSource is not TextBox { IsKeyboardFocused: true } editor)
            return;

        string text = editor.Text;
        // Wait for the editable ComboBox to finish processing the keystroke.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (!FilteringExactGifts || !editor.IsKeyboardFocused || editor.Text != text ||
                string.Equals(CmbRuleGiftPicker.SelectedItem as string, text, StringComparison.Ordinal))
                return;

            string prefix = text.Trim();
            int caret = editor.CaretIndex;
            if (!string.Equals(_giftSearchPrefix, prefix, StringComparison.CurrentCultureIgnoreCase))
            {
                _giftSearchPrefix = prefix;
                CmbRuleGiftPicker.Items.Filter = prefix.Length == 0
                    ? null
                    : item => item is string label && GiftLabelStartsWith(label, prefix);
            }
            // Removing the previous selection can clear the editable text.
            if (editor.Text != text)
            {
                CmbRuleGiftPicker.Text = text;
                editor.CaretIndex = caret;
            }
            CmbRuleGiftPicker.IsDropDownOpen = CmbRuleGiftPicker.Items.Count > 0;
        });
    }

    private TikTokGiftInfo? ReadGiftPicker(string text)
    {
        string input = text.Trim();
        return PickerGifts().FirstOrDefault(option =>
            string.Equals(GiftLabel(option), input, StringComparison.OrdinalIgnoreCase));
    }

    private static int ReadGiftId(string input)
    {
        var match = Regex.Match(input.Trim(), "^(?:gift\\s*)?#([1-9][0-9]*)$", RegexOptions.IgnoreCase);
        return match.Success && int.TryParse(match.Groups[1].Value, out int id) ? id : 0;
    }

    private TikTokGiftInfo? ResolveGift(string name, int id = 0, int coins = 0)
    {
        if (id == 0) id = ReadGiftId(name);
        if (id > 0)
            return _cfg.LearnedGifts.GetValueOrDefault(id) ?? _giftsCatalog.Gifts.FirstOrDefault(gift => gift.Id == id);
        var matches = GiftOptions()
            .Where(gift => (coins <= 0 || gift.Coins == coins) &&
                (SameGiftName(gift.NameEs, name) || SameGiftName(gift.NameEn, name)))
            .DistinctBy(gift => (gift.Id, Price: gift.Id == 0 ? gift.Coins : 0))
            .OrderByDescending(gift => gift.Id > 0).Take(2).ToArray();
        if (matches.Length == 0 || (matches.Length > 1 && matches[1].Id > 0)) return null;
        return _cfg.LearnedGifts.GetValueOrDefault(matches[0].Id) ?? matches[0];
    }

    private static bool MatchesCapturedGiftName(string catalogName, string liveName)
    {
        if (SameGiftName(catalogName, liveName)) return true;
        return catalogName.EndsWith('…') &&
            liveName.Trim().StartsWith(catalogName[..^1].TrimEnd(), StringComparison.OrdinalIgnoreCase);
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
        foreach (string name in GiftNames())
        {
            if (!CmbSimGift.Items.Contains(name)) CmbSimGift.Items.Add(name);
            if (FilteringExactGifts && !CmbRuleGiftPicker.Items.SourceCollection.Cast<object>().Contains(name))
                CmbRuleGiftPicker.Items.Add(name);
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
