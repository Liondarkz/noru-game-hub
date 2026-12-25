using System.Windows;
using System.Windows.Media;
using Noru.Core.Abstractions;
using Noru.Settings;

namespace Noru.App.Services;

public sealed record AccentOption(string Key, string Name, Color Primary, Color Secondary);

/// <summary>Applies the accent color chosen in Settings by replacing the DynamicResource brushes.</summary>
public sealed class ThemeService(ISettingsService settings)
{
    public static readonly IReadOnlyList<AccentOption> Accents =
    [
        new("violet", "Violeta NORU", Color.FromRgb(0x7C, 0x5C, 0xFF), Color.FromRgb(0x3B, 0x82, 0xF6)),
        new("blue", "Azul elétrico", Color.FromRgb(0x3B, 0x82, 0xF6), Color.FromRgb(0x22, 0xD3, 0xEE)),
        new("magenta", "Roxo neon", Color.FromRgb(0xA8, 0x55, 0xF7), Color.FromRgb(0xEC, 0x48, 0x99)),
    ];

    public async Task ApplySavedAsync()
    {
        var appearance = await settings.GetAsync<AppearanceSettings>(SettingKeys.Appearance);
        ApplyAccent(appearance.Accent);
        ApplyMotion(appearance);
    }

    public static void ApplyMotion(AppearanceSettings appearance)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        Motion.Reduced = appearance.ReduceAnimations;
        Noru.BigPicture.AmbientBackground.Configure(appearance.AnimatedBackground, appearance.ReduceAnimations);
    }

    public static void ApplyAccent(string key)
    {
        var accent = Accents.FirstOrDefault(a => a.Key == key) ?? Accents[0];
        var resources = Application.Current.Resources;
        var solid = new SolidColorBrush(accent.Primary);
        solid.Freeze();
        var gradient = new LinearGradientBrush(accent.Primary, accent.Secondary, new Point(0, 0), new Point(1, 1));
        gradient.Freeze();
        resources["AccentBrush"] = solid;
        resources["AccentGradientBrush"] = gradient;

        // Fluent base controls (CheckBox, ComboBox, focus) follow the Windows accent by default; use NORU's instead.
        resources["SystemAccentColor"] = accent.Primary;
        foreach (var resourceKey in new[] { "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColorLight3" })
            resources[resourceKey] = Blend(accent.Primary, Colors.White, 0.25);
        foreach (var resourceKey in new[] { "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3" })
            resources[resourceKey] = Blend(accent.Primary, Colors.Black, 0.25);
        foreach (var resourceKey in new[] { "AccentFillColorDefaultBrush", "AccentFillColorSecondaryBrush", "AccentFillColorTertiaryBrush",
                                    "AccentTextFillColorPrimaryBrush", "AccentTextFillColorSecondaryBrush", "AccentStrokeColorDefaultBrush" })
            resources[resourceKey] = solid;
    }

    private static Color Blend(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + ((b.R - a.R) * t)), (byte)(a.G + ((b.G - a.G) * t)), (byte)(a.B + ((b.B - a.B) * t)));
}
