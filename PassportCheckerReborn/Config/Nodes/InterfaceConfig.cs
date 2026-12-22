using System.Collections.Generic;
using System.Numerics;

namespace PassportCheckerReborn.Config;

[ConfigNode(Node)]
public sealed class InterfaceConfig : IM3Settings
{
    public const string Node = "interface";

    public static readonly Vector4 DefaultAccentColor = M3ColorMath.FromRgb(0x024A8A);

    [Setting("Accent color", "The whole color scheme is built from this one color. Pick a preset, or the last swatch for your own color.")]
    public Vector4 UiAccentColor { get; set; } = DefaultAccentColor;

    [SettingRange(M3Appearance.MinTextScale, M3Appearance.MaxTextScale, 0.05, Format = "%.2fx")]
    [Setting("Text size", "Scales the text, on top of Dalamud's own font size.")]
    public float UiTextScale { get; set; } = 1f;

    [SettingRange(M3.MinTextContrast, M3.MaxTextContrast, 0.05, Format = "%.0f%%", DisplayFactor = 100f)]
    [Setting("Text contrast", "Brightens text and descriptions against the background. 0% is the standard look.")]
    public float UiTextContrast { get; set; }

    [SettingRange(M3Appearance.MinElementScale, M3Appearance.MaxElementScale, 0.05, Format = "%.2fx")]
    [Setting("Control size", "Scales buttons, switches, fields and the other controls.")]
    public float UiElementScale { get; set; } = 1f;

    [SettingRange(M3Appearance.MinPaddingScale, M3Appearance.MaxPaddingScale, 0.05, Format = "%.2fx")]
    [Setting("Spacing", "Scales the space around and between things, without resizing them.")]
    public float UiPaddingScale { get; set; } = 1f;

    [SettingRange(M3Appearance.MinMotionScale, M3Appearance.MaxMotionScale, 0.05, Format = "%.0f%%", DisplayFactor = 100f)]
    [Setting("Animation length", "How long animations take, such as folding a window or opening a card. 0% turns them off.")]
    public float UiMotionScale { get; set; } = 1f;

    [Setting("Compact layout", "Tighter padding and shorter rows, so more fits on screen.")]
    public bool UiCompactLayout { get; set; }

    [Setting("Inline descriptions", "Show each setting's description under its name. Turn it off to show descriptions on hover instead.")]
    public bool UiInlineDescriptions { get; set; } = true;

    [Setting("Icons-only sidebar", "Turn the sidebar into a narrow strip of icons. Hover an icon to see its name.")]
    public bool UiIconSidebar { get; set; }

    public Dictionary<string, float> WindowOpacities
    {
        get;
        set => field = M3WindowAppearanceStore.NormalizeOpacities(value);
    } = [];

    public Dictionary<string, float> WindowBlurs
    {
        get;
        set => field = M3WindowAppearanceStore.NormalizeBlurs(value);
    } = [];

    bool IM3Settings.UiDescriptionTooltips => !UiInlineDescriptions;
}
