using Dalamud.Interface.Windowing;
using System.Numerics;

namespace PassportCheckerReborn.Windows;

public partial class SettingsWindow
{
    private static readonly Vector2 DefaultSize = new(820f, 600f);

    private static readonly WindowSizeConstraints DefaultSizeConstraints = new()
    {
        MinimumSize = new Vector2(440, 360),
        MaximumSize = new Vector2(1600, 1400),
    };

    private static readonly M3WindowAction[] BarActions =
    [
        M3Support.DiscordAction,
        M3Support.KofiAction,
    ];

    protected override M3WindowAction[] WindowActions => BarActions;

    protected override void OnWindowAction(int index)
    {
        if (index >= 0 && index < BarActions.Length)
        {
            _ = M3Support.HandleWindowAction(BarActions[index]);
        }
    }
}
