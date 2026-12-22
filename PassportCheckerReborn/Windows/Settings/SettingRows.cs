using PassportCheckerReborn.Config;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace PassportCheckerReborn.Windows;

internal static class SettingRows
{
    private const string Unavailable = "Not available on this game version; it needs a plugin update.";

    private delegate bool RowDraw<T, TState>(ConfigSetting<T> setting, TState state, string? description, bool enabled, ref T value);

    private static float ActionSize => 22f * M3.Scale;

    public static void Switch(ConfigSetting<bool> setting, bool enabled = true)
    {
        Row(setting, 0, static (ConfigSetting<bool> s, int _, string? description, bool on, ref bool value) =>
            M3Widgets.RowSwitch(s.RowLabel, ref value, description, on), enabled);
    }

    public static void Segmented(ConfigSetting<bool> setting, M3Segment[] segments, bool enabled = true)
    {
        Row(setting, segments, static (ConfigSetting<bool> s, M3Segment[] choices, string? description, bool on, ref bool value) =>
        {
            var index = value ? 0 : 1;
            if (!M3Widgets.RowSegmented(s.RowLabel, ref index, choices, description, on))
            {
                return false;
            }

            value = index == 0;
            return true;
        }, enabled);
    }

    public static void Combo<T>(ConfigSetting<T> setting) where T : struct, Enum
    {
        Row(setting, 0, static (ConfigSetting<T> s, int _, string? description, bool on, ref T value) =>
            M3Widgets.RowCombo(s.RowLabel, ref value, description, enabled: on));
    }

    public static void Slider(ConfigSetting<int> setting)
    {
        Row(setting, 0, static (ConfigSetting<int> s, int _, string? description, bool on, ref int value) =>
        {
            var range = s.Range!;
            var shown = (float)value;
            if (!M3Widgets.RowDragFloat(s.RowLabel, ref shown, (float)range.Min, (float)range.Max, range.Format, description, enabled: on,
                    step: (float)range.Step))
            {
                return false;
            }

            value = (int)MathF.Round(shown);
            return true;
        });
    }

    public static void Slider(ConfigSetting<float> setting, bool enabled = true, string unavailable = Unavailable)
    {
        Row(setting, 0, static (ConfigSetting<float> s, int _, string? description, bool on, ref float value) =>
        {
            var range = s.Range!;
            var factor = range.DisplayFactor;
            var shown = value * factor;
            if (!M3Widgets.RowDragFloat(s.RowLabel, ref shown, (float)range.Min * factor, (float)range.Max * factor, range.Format, description,
                    enabled: on, step: (float)range.Step * factor))
            {
                return false;
            }

            value = shown / factor;
            return true;
        }, enabled, unavailable);
    }

    public static void Color(ConfigSetting<Vector4> setting)
    {
        Row(setting, 0, static (ConfigSetting<Vector4> s, int _, string? description, bool on, ref Vector4 value) =>
            M3Widgets.RowColor(s.RowLabel, ref value, null, description, alpha: false, enabled: on));
    }

    public static void ColorChoices(ConfigSetting<Vector4> setting, M3ColorChoice[] choices)
    {
        Row(setting, choices, static (ConfigSetting<Vector4> s, M3ColorChoice[] presets, string? description, bool on, ref Vector4 value) =>
            M3Widgets.RowColorChoices(s.RowLabel, ref value, presets, description, enabled: on));
    }

    public static void Input(ConfigSetting<string> setting, ref string input, string hint, int maxLength, bool password = false)
    {
        var (description, enabled) = Describe(setting, true, Unavailable);
        var start = BeginRow();
        try
        {
            _ = M3Widgets.RowText(setting.RowLabel, ref input, hint, description, maxLength, enabled, password);
        }
        finally
        {
            M3SettingRow.ReserveNext(0f);
        }

        DrawAction(setting, start);
    }

    public static void StoreInput(ConfigSetting<string> setting, string value)
    {
        var store = Plugin.Settings;
        if (value.Length == 0)
        {
            store.Reset(setting);
        }
        else if (value != setting.Get(store.Config))
        {
            store.Set(setting, value);
        }
    }

    private static void Row<T, TState>(ConfigSetting<T> setting, TState state, RowDraw<T, TState> draw, bool available = true,
        string unavailable = Unavailable)
    {
        var store = Plugin.Settings;
        var (description, enabled) = Describe(setting, available, unavailable);
        var current = setting.Get(store.Config);
        var value = current;
        var start = BeginRow();
        bool changed;
        try
        {
            changed = draw(setting, state, description, enabled, ref value);
        }
        finally
        {
            M3SettingRow.ReserveNext(0f);
        }

        DrawAction(setting, start);
        if (!changed || EqualityComparer<T>.Default.Equals(value, current))
        {
            return;
        }

        if (ImGui.IsAnyItemActive())
        {
            store.Draft(setting, value);
        }
        else
        {
            store.Set(setting, value);
        }
    }

    private static (string Description, bool Enabled) Describe(ConfigSetting setting, bool available, string unavailable)
    {
        var store = Plugin.Settings;
        return !available ? (unavailable, false)
            : setting.DependsOn is { } dependency && !dependency.Get(store.Config) ? (setting.DisabledDescription, false)
            : store.OverrideOwner(setting) is { } owner ? (setting.OverrideText(owner).Description, true)
            : (setting.Description, true);
    }

    private static Vector2 BeginRow()
    {
        M3SettingRow.ReserveNext(ActionSize);
        return ImGui.GetCursorScreenPos();
    }

    private static void DrawAction(ConfigSetting setting, Vector2 start)
    {
        var store = Plugin.Settings;
        var owner = store.OverrideOwner(setting);
        var row = M3SettingRow.ReservedRow;
        if ((owner == null && !store.IsStored(setting)) || row.AccessorySize <= 0f || row.Min.Y < start.Y - 0.5f)
        {
            return;
        }

        var end = ImGui.GetCursorScreenPos();
        ImGui.SetCursorScreenPos(row.AccessoryPosition);
        if (owner != null)
        {
            var tertiary = M3.Scheme.Tertiary;
            ImGui.GetWindowDrawList().AddRectFilled(row.Min, row.Max, M3.U32(tertiary, 0.12f), M3.ShapeMedium);
            _ = M3Widgets.IconButton(setting.OverrideId, FontAwesomeIcon.Plug, setting.OverrideText(owner).Tooltip, tint: tertiary,
                diameter: row.AccessorySize);
        }
        else if (M3Widgets.IconButton(setting.ResetId, FontAwesomeIcon.Undo, setting.ResetTooltip, tint: M3.Scheme.Primary,
                     diameter: row.AccessorySize))
        {
            ResetWithUndo(store, setting);
        }

        ImGui.SetCursorScreenPos(end);
    }

    private static void ResetWithUndo(ConfigStore store, ConfigSetting setting)
    {
        var previous = setting.GetBoxed(store.Config);
        store.Reset(setting);
        M3Snackbar.Show($"{setting.Label} reset to its default.", "Undo", () => store.Set(setting, previous));
    }
}
