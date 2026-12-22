namespace Sts2CommWheel;

/// <summary>
/// Text chat, the parts with no screen in them (the panel is ChatBox): the history of everything said, the pace for
/// typed messages, the draft, and the gate that keeps typed keys away from the game's hotkeys.
///
/// A typed message is a CommSayMessage marked with <see cref="CommSayMessage.TypedMark"/>, so 0.1.0 players relay
/// and show it like any other message. Typed text is never written to the log (logs travel with Log Share and the
/// game's feedback reports); only its length is.
/// </summary>
internal static class Chat
{
    internal sealed record Line(ulong From, string Name, string Text, bool Typed, bool Auto, bool Mine);

    internal static readonly List<Line> History = new();
    internal static string Draft = "";
    /// <summary>Goes up whenever the history changes, so the panel knows to redraw it.</summary>
    internal static int Version;

    /// <summary>Everything shown goes in here too, newest last, at most the "messages kept" setting.</summary>
    internal static void Add(ulong from, string name, string text, bool typed, bool auto)
    {
        History.Add(new Line(from, name, text, typed, auto, from == Comm.Me));
        int keep = Math.Clamp(ModMenuPage.ChatKept, 10, 50);
        if (History.Count > keep) History.RemoveRange(0, History.Count - keep);
        Version++;
    }

    /// <summary>A new co-op connection: a new conversation.</summary>
    internal static void Reset() { History.Clear(); Draft = ""; _mineTyped.Clear(); Version++; }

    // ------------------------------------------------------------------ typed pace

    internal const int TypedBurst = 5;
    internal const double TypedWindow = 10, OwnTypedWindow = 10.5;
    private static readonly Queue<double> _mineTyped = new();

    /// <summary>
    /// Sends what was typed. False means not now (too fast): the text stays in the box and nothing was used up.
    /// Empty text counts as sent (there was nothing to say).
    /// </summary>
    internal static bool Send(string text)
    {
        text = Clean.Text(text);
        if (text.Length == 0) return true;
        while (_mineTyped.Count > 0 && Comm.Now - _mineTyped.Peek() >= OwnTypedWindow) _mineTyped.Dequeue();
        if (_mineTyped.Count >= TypedBurst) return false;
        if (!Comm.Say(text, typed: true)) return false;
        _mineTyped.Enqueue(Comm.Now);
        return true;
    }

    // ------------------------------------------------------------------ the key gate

    /// <summary>How long after an automatic close (a popup, the run ending) key presses still go nowhere.</summary>
    internal const double Grace = 0.6;
    private static bool _open, _graceOn;
    private static double _lastKey;
    private static readonly HashSet<long> _down = new();

    internal static bool IsOpen => _open;

    internal static void Opened() { _open = true; _graceOn = false; _down.Clear(); }

    /// <summary>Closed by Enter, Esc or a click (auto false), or by the game (auto true: a popup, the run ending).</summary>
    internal static void Closed(bool auto, double now)
    {
        _open = false;
        _graceOn = auto;
        if (auto) _lastKey = now;
    }

    /// <summary>A key the chat box itself saw (it takes some keys before the game could): its release is the game's no more.</summary>
    internal static void Saw(long key, bool pressed, double now)
    {
        if (!_open) return;
        _lastKey = now;
        if (pressed) _down.Add(key); else _down.Remove(key);
    }

    /// <summary>
    /// Whether the game must not see this key. While open: none. After closing: the release of each key that went
    /// down while open (holding E and pressing Enter must not end the turn when E comes up). After an automatic close:
    /// any press within <see cref="Grace"/> of the last key, so a word in progress doesn't land in a popup.
    /// </summary>
    internal static bool Swallow(long key, bool pressed, double now)
    {
        if (_open)
        {
            _lastKey = now;
            if (pressed) _down.Add(key); else _down.Remove(key);
            return true;
        }
        if (!pressed && _down.Remove(key)) return true;
        if (pressed) _down.Remove(key);     // a new press: an old release that never came (Alt+Tab) is forgotten
        if (_graceOn)
        {
            if (now - _lastKey < Grace) { _lastKey = now; return true; }
            _graceOn = false;
        }
        return false;
    }

    /// <summary>One number per key: its keycode, or its character when it has none (IME input).</summary>
    internal static long KeyId(Godot.InputEventKey k) => k.Keycode != Godot.Key.None ? (long)k.Keycode : (k.Unicode == 0 ? (long)k.PhysicalKeycode : 0x1_0000_0000L + k.Unicode);
}
