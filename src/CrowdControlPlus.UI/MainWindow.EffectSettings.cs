using System.Windows;
using System.Windows.Controls;
using ShufflerPilotControl.Models;

namespace ShufflerPilotControl;

public partial class MainWindow
{
    private GiftRule _draftEffectSettings = new();

    private static int? EffectValue(EffectDefinition? effect, string key) =>
        effect != null && effect.Command.TryGetValue(key, out var value) && int.TryParse(value?.ToString(), out int number)
            ? number : null;

    private static bool IsRewindEffect(EffectDefinition effect) =>
        effect.Command.TryGetValue("action", out var value) && value?.ToString() == "rewind";

    private static int EffectDurationLimit(EffectDefinition effect) => IsRewindEffect(effect) ? 15 : 60;

    private string ConfiguredEffectName(EffectDefinition effect, GiftRule? rule, int giftCount = 1)
    {
        string name = effect.GetName(_cfg.Language);
        if (effect.Id == "univ_speed_up")
        {
            int percent = rule?.SpeedPercent ?? EffectValue(effect, "percent") ?? 200;
            int duration = rule?.DurationSeconds ?? EffectValue(effect, "durationSeconds") ?? 10;
            return $"Velocidad {percent / 100.0:0.##}× · {(long)duration * giftCount} s";
        }
        if (rule?.SpeedPercent is int speed)
            name = $"Velocidad {speed / 100.0:0.##}×";
        else if (rule?.DurationSeconds != null)
        {
            int suffix = name.LastIndexOf(" (", StringComparison.Ordinal);
            if (suffix >= 0) name = name[..suffix];
        }
        if (giftCount > 1 && EffectValue(effect, "durationSeconds") is int defaultDuration)
        {
            long total = (long)(rule?.DurationSeconds ?? defaultDuration) * giftCount;
            return IsRewindEffect(effect) ? $"{name} · hasta {Math.Min(15, total)} s" : $"{name} ×{giftCount} · +{total} s";
        }
        return rule?.DurationSeconds is int seconds ? $"{name} · {seconds} s" : name;
    }

    private EffectDefinition? SelectedRuleEffect() =>
        CmbRuleEffectPicker.SelectedItem is ComboBoxItem { Tag: string id } ? FindEffect(id) : null;

    private void RuleEffectPicker_Changed(object sender, SelectionChangedEventArgs e)
    {
        _draftEffectSettings = new GiftRule();
        UpdateComboOptions();
        UpdateSettingsButton();
    }

    private void UpdateSettingsButton()
    {
        if (BtnEffectSettings == null) return;
        var effect = SelectedRuleEffect();
        BtnEffectSettings.IsEnabled = EffectValue(effect, "durationSeconds") != null;
        BtnEffectSettings.Content = effect?.Id == "univ_speed_up"
            ? $"Ajustar · {ConfiguredEffectName(effect, _draftEffectSettings)}" : "Ajustar efecto…";
    }

    private void UpdateComboOptions()
    {
        if (StackHint == null || ChkRuleMultiply == null || RuleCooldownPanel == null) return;
        bool chat = (CmbRuleMatchType.SelectedItem as ComboBoxItem)?.Tag?.ToString() == "ChatCommand";
        bool stacks = !chat && EffectValue(SelectedRuleEffect(), "durationSeconds") != null;
        StackHint.Visibility = stacks ? Visibility.Visible : Visibility.Collapsed;
        RuleCooldownPanel.Visibility = stacks ? Visibility.Collapsed : Visibility.Visible;
        ChkRuleMultiply.Visibility = stacks || chat ? Visibility.Collapsed : Visibility.Visible;
    }

    private void BtnEffectSettings_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedRuleEffect() is { } effect && EditEffectSettings(effect, _draftEffectSettings))
            UpdateSettingsButton();
    }

    private void BtnEditEffectSettings_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: GiftRule rule } && FindEffect(rule.EffectId) is { } effect &&
            EditEffectSettings(effect, rule))
        {
            _store.SaveConfig(_cfg);
            RefreshRulesList();
        }
    }

    private bool TestEffect(EffectDefinition effect, string source)
    {
        if (effect.Id != "univ_speed_up") return ExecuteEffect(effect, source);
        var trial = new GiftRule();
        if (EditEffectSettings(effect, trial, true)) return ExecuteEffect(effect, source, trial);
        TxtSimResult.Text = "Prueba cancelada.";
        return false;
    }

    private bool EditEffectSettings(EffectDefinition effect, GiftRule rule, bool testing = false)
    {
        if (EffectValue(effect, "durationSeconds") is not int defaultDuration) return false;
        var panel = new StackPanel { Margin = new Thickness(24) };
        Slider AddSlider(string label, int value, int min, int max, int step, string unit)
        {
            var slider = new Slider { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max),
                TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step * 5 };
            var caption = new TextBlock { Margin = new Thickness(0, 8, 0, 5) };
            void Update() => caption.Text = unit == "%"
                ? $"{label} · {slider.Value / 100:0.##}× ({slider.Value:0} %)"
                : $"{label} · {slider.Value:0} {unit}";
            slider.ValueChanged += (_, _) => Update();
            slider.ToolTip = label;
            Update();
            panel.Children.Add(caption);
            panel.Children.Add(slider);
            return slider;
        }

        var duration = AddSlider(IsRewindEffect(effect) ? "Retroceder" : "Duración",
            rule.DurationSeconds ?? defaultDuration, 1, EffectDurationLimit(effect), 1, "s");
        int? defaultSpeed = EffectValue(effect, "percent");
        Slider? speed = null;
        if (defaultSpeed is int percent)
            speed = AddSlider("Velocidad", rule.SpeedPercent ?? percent, percent < 100 ? 10 : 105,
                percent < 100 ? 95 : 500, 5, "%");

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 18, 0, 0) };
        var defaults = new Button { Content = "Restablecer", Margin = new Thickness(0, 0, 8, 0) };
        defaults.Click += (_, _) =>
        {
            duration.Value = defaultDuration;
            if (speed != null && defaultSpeed is int value) speed.Value = value;
        };
        var save = new Button { Content = testing ? "Probar" : "Guardar", IsDefault = true, Style = (Style)FindResource("PrimaryButton") };
        var cancel = new Button { Content = "Cancelar", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        buttons.Children.Add(defaults);
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        panel.Children.Add(buttons);
        var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive) ?? this;
        var dialog = CreateUpdateDialog(owner, $"Ajustar · {effect.GetName(_cfg.Language)}", panel);
        dialog.SizeToContent = SizeToContent.Height;
        save.Click += (_, _) => dialog.DialogResult = true;
        if (dialog.ShowDialog() != true) return false;
        rule.DurationSeconds = duration.Value == defaultDuration ? null : (int)duration.Value;
        rule.SpeedPercent = speed == null || speed.Value == defaultSpeed ? null : (int)speed.Value;
        return true;
    }
}
