using AppBar.Core.Config;

namespace AppBar.Core.Items;

/// <summary>What an action tile does when clicked.</summary>
public enum BarActionKind
{
    /// <summary>Sends a media key (any player that follows Windows media keys).</summary>
    MediaKey,
    /// <summary>Mutes / unmutes the default output device.</summary>
    ToggleSpeakerMute,
    /// <summary>Mutes / unmutes the default microphone.</summary>
    ToggleMicrophoneMute,
}

/// <summary>State of an action tile as drawn: normal, active ("muted", red) or unavailable (no such device, dimmed).</summary>
public enum BarActionState
{
    Normal,
    Active,
    Unavailable,
}

/// <summary>
/// One built-in action tile. <paramref name="Glyph"/> and <paramref name="ActiveGlyph"/> are characters of the
/// "Segoe MDL2 Assets" font (on Windows 10 and 11); the active glyph and a red tile show "muted".
/// </summary>
/// <param name="Id">Stored in the settings as the item's ParsingName, e.g. "action:media.playpause".</param>
/// <param name="LabelKey">Text key of the label under the tile.</param>
/// <param name="ActiveLabelKey">Label while active (e.g. "Unmute microphone"); null for actions without a state.</param>
/// <param name="VirtualKey">Media key code for <see cref="BarActionKind.MediaKey"/>.</param>
/// <param name="UnavailableLabelKey">Label when the device is missing (e.g. "No microphone"); null for media keys.</param>
public sealed record BarAction(string Id, BarActionKind Kind, string LabelKey, string? ActiveLabelKey, char Glyph, char ActiveGlyph, ushort VirtualKey = 0, string? UnavailableLabelKey = null)
{
    public bool HasState => Kind != BarActionKind.MediaKey;

    public string LabelFor(BarActionState state) => Localization.Strings.Get(state switch
    {
        BarActionState.Active when ActiveLabelKey is not null => ActiveLabelKey,
        BarActionState.Unavailable when UnavailableLabelKey is not null => UnavailableLabelKey,
        _ => LabelKey,
    });
}

/// <summary>The action tiles offered in "Add tile". Only added by hand; nothing is ever added automatically.</summary>
public static class BarActions
{
    public const string Prefix = "action:";

    public static IReadOnlyList<BarAction> All { get; } =
    [
        new(Prefix + "media.playpause", BarActionKind.MediaKey, "Action_PlayPause", null, '\uE768', '\uE768', 0xB3),
        new(Prefix + "media.next", BarActionKind.MediaKey, "Action_Next", null, '\uE893', '\uE893', 0xB0),
        new(Prefix + "media.previous", BarActionKind.MediaKey, "Action_Previous", null, '\uE892', '\uE892', 0xB1),
        new(Prefix + "audio.mute", BarActionKind.ToggleSpeakerMute, "Action_Mute", "Action_Unmute", '\uE767', '\uE74F', UnavailableLabelKey: "Action_NoSpeaker"),
        new(Prefix + "mic.mute", BarActionKind.ToggleMicrophoneMute, "Action_MuteMic", "Action_UnmuteMic", '\uE720', '\uEC54', UnavailableLabelKey: "Action_NoMic"),
    ];

    public static BarAction? Find(string? id) =>
        string.IsNullOrEmpty(id) ? null : All.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>A new tile for <paramref name="action"/>; its name follows the app language (see <see cref="BarItem.Label"/>).</summary>
    public static BarItem NewItem(BarAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return new BarItem(BarItem.NewId(), ItemKind.Action, action.Id, string.Empty);
    }

    public static bool IsOnBar(IEnumerable<BarItem> items, BarAction action) =>
        items.Any(i => i.Kind == ItemKind.Action && string.Equals(i.ParsingName, action.Id, StringComparison.OrdinalIgnoreCase));
}
