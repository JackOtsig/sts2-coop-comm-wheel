using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Runs;
using Sts2Loc;
using Sts2Ui;

namespace Sts2CommWheel;

/// <summary>
/// The chat panel: the last messages above, one text line below. It is open exactly while its line is being
/// edited, so there is never a panel on screen while the keys go to the game.
///
/// OPEN. The chat key (T) on release, so no "t" lands in the box; the Chat button; a controller's select on it.
/// CLOSE. Enter sends and closes, Esc closes and keeps the draft, a click outside closes (and goes to the game).
/// The game closes it too: another screen, a popup taking focus, the wheel or pointing, the game's targeting.
///
/// WHERE. Fight in front: right of the player list, under the relic row. Anywhere else: the left column under the
/// Ping and Chat buttons, as many lines as fit above the map's Back button. 1920x1080 numbers, scaled.
///
/// KEYS. While it's open the game's hotkeys see nothing: KeyGate below, with the rules in Chat.Swallow.
/// </summary>
internal static class ChatBox
{
    private const string LayerName = "Sts2CommWheelChatLayer";
    private const float FightWidth = 560f, SideWidth = 380f, ShopWidth = 300f, LineHeight = 28f, SideBottom = 716f, Pad = 12f;
    private static readonly Vector2 FightAt = new(420f, 160f);   // the player rows are 389 px wide, from x 12
    // The fight list's height: four English rows, three Chinese ones; the panel then ends above the characters' swords (y 382).
    private const float FightList = 120f;
    private const int MinLines = 3, CounterFrom = 80;

    private static CanvasLayer? _layer;
    private static PanelContainer? _panel;
    private static ScrollContainer? _scroll;
    private static VBoxContainer? _lines;
    private static Label? _empty, _note;
    private static LineEdit? _box;
    private static int _shownVersion = -1, _lastScroll;
    // The list stays on the newest line until the player scrolls up, and follows again once they're back at the bottom.
    private static bool _follow = true;
    // One list line as drawn: Chinese lines are taller than English ones.
    private static float _lineH = LineHeight;
    private static bool _keyArmed, _keyWasDown, _mouseWasDown;
    private static double _closedAt = double.NegativeInfinity, _slowUntil;

    internal static double Clock => Time.GetTicksMsec() / 1000.0;

    /// <summary>When it last closed: the Chat button ignores a release whose press closed the panel.</summary>
    internal static double ClosedAt => _closedAt;

    internal static bool CanOpen => ModMenuPage.ChatOn && CommButton.Usable && !Chat.IsOpen && !Wheel.IsOpen && !Pointing.Active &&
                                    !Wheel.Typing() && NTargetManager.Instance?.IsInSelection != true;

    /// <summary>Each frame, from the wheel's loop.</summary>
    internal static void Frame()
    {
        if (!Chat.IsOpen) { PollKey(); return; }
        _keyArmed = false;
        if (!Valid() || !ModMenuPage.ChatOn || !CommButton.Usable || Wheel.IsOpen || Pointing.Active || NTargetManager.Instance?.IsInSelection == true)
        {
            Close(auto: true);
            return;
        }
        var mouse = _panel!.GetGlobalMousePosition();
        bool down = Input.IsMouseButtonPressed(MouseButton.Left) || Input.IsMouseButtonPressed(MouseButton.Right);
        bool inside = _panel.GetGlobalRect().HasPoint(mouse);
        bool click = down && !_mouseWasDown;
        _mouseWasDown = down;
        if (click && !inside) { Close(auto: false); return; }
        if (!_box!.HasFocus() || !_box.IsEditing())
        {
            // A click on the panel's own list may take focus from the line: give it back. Anything else took it.
            if (down && inside) { _box.GrabFocus(); _box.Edit(); }
            else { Close(auto: true); return; }
        }
        MeasureLine();
        Place();
        Refresh();
        if (_slowUntil > 0 && Clock >= _slowUntil) { _slowUntil = 0; Note(); }
        Follow();
    }

    // The key opens on release, and only if it went down while the chat could open (not in another text box).
    private static void PollKey()
    {
        var key = ModMenuPage.ChatKey;
        bool down = key != Key.None && key != ModMenuPage.WheelKey && Input.IsKeyPressed(key);
        if (down && !_keyWasDown) _keyArmed = CanOpen;
        if (!down && _keyWasDown && _keyArmed) Open();
        if (!down) _keyArmed = false;
        _keyWasDown = down;
    }

    internal static void Open()
    {
        if (!CanOpen || !Ensure()) return;
        Chat.Opened();
        _follow = true; _lastScroll = 0;
        _layer!.Visible = true;
        _box!.Text = Chat.Draft;
        _box.CaretColumn = _box.Text.Length;
        _slowUntil = 0;
        _mouseWasDown = Input.IsMouseButtonPressed(MouseButton.Left) || Input.IsMouseButtonPressed(MouseButton.Right);
        _shownVersion = -1;
        Place();
        Refresh();
        Note();
        _box.GrabFocus();
        _box.Edit();
    }

    /// <summary>Closes it, keeping the draft. Auto: the game closed it, so keys typed just after still go nowhere.</summary>
    internal static void Close(bool auto)
    {
        if (!Chat.IsOpen) return;
        Chat.Closed(auto, Clock);
        _closedAt = Clock;
        if (_box is not null && GodotObject.IsInstanceValid(_box))
        {
            Chat.Draft = _box.Text;
            if (_box.IsEditing()) _box.Unedit();
            if (_box.HasFocus()) _box.ReleaseFocus();
        }
        if (_layer is not null && GodotObject.IsInstanceValid(_layer)) _layer.Visible = false;
        // A key still held now isn't a new press when it comes up: T must not reopen the chat, C must not open the wheel.
        _keyArmed = false;
        _keyWasDown = ModMenuPage.ChatKey != Key.None && Input.IsKeyPressed(ModMenuPage.ChatKey);
        Wheel.HeldAtClose();
    }

    private static void Submit()
    {
        string text = _box!.Text;
        if (!Chat.Send(text))
        {
            _slowUntil = Clock + 2.5;
            Note();
            return;
        }
        _box.Text = "";
        Chat.Draft = "";
        Close(auto: false);
    }

    // ------------------------------------------------------------------ keys in the box

    // The box's own signal runs before the LineEdit's code, so Enter, Esc and the arrows are ours.
    private static void OnBoxInput(InputEvent e)
    {
        if (!Chat.IsOpen || _box is null) return;
        if (e is InputEventKey k)
        {
            Chat.Saw(Chat.KeyId(k), k.Pressed, Clock);
            if (!k.Pressed) return;
            bool composing = DisplayServer.ImeGetText().Length > 0;   // the Enter that picks an IME candidate isn't ours
            switch (k.Keycode)
            {
                case Key.Enter or Key.KpEnter:
                    _box.AcceptEvent();
                    if (!composing && !k.Echo) Submit();
                    return;
                case Key.Escape:
                    _box.AcceptEvent();
                    if (!composing) Close(auto: false);
                    return;
                case Key.Up: Scroll(-_lineH); _box.AcceptEvent(); return;
                case Key.Down: Scroll(_lineH); _box.AcceptEvent(); return;
                case Key.Pageup: Scroll(-Page()); _box.AcceptEvent(); return;
                case Key.Pagedown: Scroll(Page()); _box.AcceptEvent(); return;
            }
            return;
        }
        // Raw pad buttons and Steam Input's controller actions go on: the game turns them into its own ui_ and mega_ actions
        // later (NInputManager._UnhandledInput), and those come back here. Those are ours: back closes, up and down scroll,
        // nothing else reaches the game. Back closes on its press or its release, whichever arrives first.
        if (e is not InputEventAction { Action: var action } || !(action.ToString().StartsWith("ui_") || action.ToString().StartsWith("mega_"))) return;
        _box.AcceptEvent();
        if (Back.Any(b => e.IsActionPressed(b) || e.IsActionReleased(b))) Close(auto: false);
        else if (e.IsActionPressed("ui_up")) Scroll(-_lineH);
        else if (e.IsActionPressed("ui_down")) Scroll(_lineH);
    }

    private static readonly string[] Back = ["ui_cancel", "mega_back", "mega_pause_and_back"];

    private static float Page() => Math.Max(_lineH, (_scroll?.Size.Y ?? 0) - _lineH);

    private static void Scroll(float by)
    {
        if (_scroll is null) return;
        _scroll.ScrollVertical = Math.Max(0, _scroll.ScrollVertical + (int)by);
    }

    private static void Note()
    {
        if (_note is null || _box is null) return;
        int letters = Clean.Letters(_box.Text);
        _note.Text = _slowUntil > 0 ? L.T("Slow down a moment") : letters >= CounterFrom ? $"{letters}/{Clean.MaxLength}" : "";
        _note.Visible = _note.Text.Length > 0;
    }

    // ------------------------------------------------------------------ the list

    // One row of text as drawn (a message's height over its rows): Chinese rows are taller than English ones.
    private static void MeasureLine()
    {
        float h = _lines?.GetChildren().OfType<RichTextLabel>().Where(c => !c.IsQueuedForDeletion() && c.Size.Y > 0 && c.GetLineCount() > 0)
            .Select(c => c.Size.Y / c.GetLineCount()).DefaultIfEmpty(0).Max() ?? 0;
        if (h > 0) _lineH = Math.Clamp(h + 2, LineHeight, 36f);
    }

    private static void Follow()
    {
        var bar = _scroll!.GetVScrollBar();
        int bottom = (int)Math.Max(0, bar.MaxValue - bar.Page);
        if (_follow && _scroll.ScrollVertical < _lastScroll - 1) _follow = false;     // the player scrolled up
        else if (!_follow && _scroll.ScrollVertical >= bottom - 2) _follow = true;    // and came back down
        if (_follow) _scroll.ScrollVertical = bottom;
        _lastScroll = _scroll.ScrollVertical;
    }

    private static void Refresh()
    {
        if (_shownVersion == Chat.Version || _lines is null) return;
        _shownVersion = Chat.Version;
        foreach (var child in _lines.GetChildren()) child.QueueFree();
        _empty!.Visible = Chat.History.Count == 0;
        foreach (var line in Chat.History) _lines.AddChild(LineOf(line));
        _follow = true;     // a new message brings the list back to the newest
    }

    /// <summary>"Name: words", the name in the character's colour, own lines as "You". Plain text: nothing is parsed.</summary>
    private static RichTextLabel LineOf(Chat.Line line)
    {
        var r = new RichTextLabel
        {
            BbcodeEnabled = false, FitContent = true, ScrollActive = false, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Pass, SelectionEnabled = false,
        };
        r.AddThemeFontSizeOverride("normal_font_size", 20);
        r.AddThemeColorOverride("font_outline_color", Show.Outline);
        r.AddThemeConstantOverride("outline_size", 4);
        L.Font(r);
        r.PushColor(NameColor(line.From));
        r.AddText((line.Mine ? L.T("You") : line.Name) + L.T(": "));
        r.Pop();
        r.PushColor(line.Typed ? Ui.Cream : new Color(Ui.Muted, 0.75f));   // wheel and auto lines are dimmer
        r.AddText(line.Text);
        r.Pop();
        return r;
    }

    // The character's colour when it reads on the dark panel, lifted when it's too dark.
    private static Color NameColor(ulong from)
    {
        try
        {
            var player = RunManager.Instance.DebugOnlyGetState()?.Players.FirstOrDefault(p => p.NetId == from);
            if (player?.Character.NameColor is { } c) return c.Luminance < 0.45f ? c.Lightened(0.45f) : c;
        }
        catch { /* gold below */ }
        return Ui.Gold;
    }

    // ------------------------------------------------------------------ building and placing

    private static bool Valid() =>
        _layer is not null && GodotObject.IsInstanceValid(_layer) && _layer.GetParent() == NRun.Instance &&
        _box is not null && GodotObject.IsInstanceValid(_box);

    private static bool Ensure()
    {
        var run = NRun.Instance;
        if (run is null) return false;
        if (Valid()) return true;

        _layer = new CanvasLayer { Layer = 106, Name = LayerName, Visible = false };
        var box = new StyleBoxFlat { BgColor = Show.PlateBack, BorderColor = new Color(Ui.Gold, 0.75f), AntiAliasing = true };
        box.SetBorderWidthAll(2);
        box.SetCornerRadiusAll(12);
        box.SetContentMarginAll(Pad);
        _panel = new PanelContainer { Theme = Ui.Theme, MouseFilter = Control.MouseFilterEnum.Stop };
        _panel.AddThemeStyleboxOverride("panel", box);
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 8);

        _scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FocusMode = Control.FocusModeEnum.None,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        _lines = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Pass };
        _lines.AddThemeConstantOverride("separation", 2);
        _scroll.AddChild(_lines);
        _empty = new Label { Text = L.T("No messages yet."), MouseFilter = Control.MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
        _empty.AddThemeFontSizeOverride("font_size", 20);
        _empty.AddThemeColorOverride("font_color", Ui.Muted);
        L.Font(_empty);

        _box = new LineEdit
        {
            MaxLength = Clean.MaxLength, PlaceholderText = L.T("Type here. Enter sends."), ContextMenuEnabled = false,
            CustomMinimumSize = new Vector2(0, 44), CaretBlink = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            KeepEditingOnTextSubmit = true,
        };
        if (Ui.Regular is { } regular) _box.AddThemeFontOverride("font", regular);
        _box.AddThemeFontSizeOverride("font_size", 22);
        L.Font(_box);
        _box.GuiInput += OnBoxInput;
        _box.TextChanged += _ => Note();

        _note = new Label { HorizontalAlignment = HorizontalAlignment.Right, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _note.AddThemeFontSizeOverride("font_size", 18);
        _note.AddThemeColorOverride("font_color", Ui.Muted);
        L.Font(_note);

        column.AddChild(_scroll);
        column.AddChild(_empty);
        column.AddChild(_box);
        column.AddChild(_note);
        _panel.AddChild(column);
        _layer.AddChild(_panel);
        run.AddChild(_layer);
        _shownVersion = -1;
        return true;
    }

    /// <summary>The fight zone or the side column, for the current screen.</summary>
    private static void Place()
    {
        var screen = _panel!.GetViewportRect().Size;
        var s = screen / new Vector2(1920f, 1080f);
        float k = Math.Min(s.X, s.Y);
        _panel.Scale = new Vector2(k, k);
        float width, top;
        int lines;
        if (CommButton.FightInFront)
        {
            width = FightWidth;
            top = FightAt.Y;
            lines = Math.Max(2, (int)(FightList / _lineH)) - (_note!.Visible ? 1 : 0);   // the note takes a line's room, so the panel never grows toward the characters
            _panel.Position = FightAt * s;
        }
        else
        {
            // The open shop's first column of cards starts at x 332.
            width = ActiveScreenContext.Instance.GetCurrentScreen() is NMerchantInventory ? ShopWidth : SideWidth;
            top = (CommButton.RowBottom is { } bottom ? bottom / k : 440f) + 12f;
            float room = SideBottom - top - 2 * Pad - 44f - 8f - (_note!.Visible ? 30f : 0f) - 8f;
            lines = Math.Max(MinLines, (int)(room / _lineH));
            _panel.Position = new Vector2(16f * s.X, top * k);
        }
        float listHeight = lines * _lineH;
        _scroll!.CustomMinimumSize = new Vector2(width - 2 * Pad, Chat.History.Count == 0 ? 0 : listHeight);
        _scroll.Visible = Chat.History.Count > 0;
        _panel.CustomMinimumSize = new Vector2(width, 0);
        _panel.Size = new Vector2(width, 0);       // shrinks to its content
    }

    /// <summary>The open panel's rectangle on screen, for the probe.</summary>
    internal static Rect2? Rect => Chat.IsOpen && _panel is not null && GodotObject.IsInstanceValid(_panel) ? _panel.GetGlobalRect() : null;
}

/// <summary>
/// The one place keys become game actions (hotkeys, card keys, end turn, the map): while the chat has the keys, and
/// for the keys still coming up after it closes, the game doesn't see them. Always applied; Chat.Swallow decides.
/// </summary>
[HarmonyPatch(typeof(NInputManager), nameof(NInputManager._UnhandledKeyInput))]
internal static class KeyGate
{
    [HarmonyPrefix]
    private static bool Before(InputEvent inputEvent)
    {
        try
        {
            if (inputEvent is not InputEventKey k) return true;
            return !Chat.Swallow(Chat.KeyId(k), k.Pressed, ChatBox.Clock);
        }
        catch { return true; }
    }
}

/// <summary>
/// With the game's keyboard-only option on, an arrow key switches to keyboard-only play and moves focus to the screen's
/// default button. While typing, the arrows move the caret and scroll the list, so that switch waits until the chat is
/// closed. 0.111 calls it CheckForArrowKeyInput, 0.115 CheckForDirectionalKeyInput.
/// </summary>
[HarmonyPatch]
internal static class ArrowKeysWhileTyping
{
    private static IEnumerable<MethodBase> TargetMethods() =>
        new[] { "CheckForDirectionalKeyInput", "CheckForArrowKeyInput" }
            .Select(name => AccessTools.DeclaredMethod(typeof(NControllerManager), name)).Where(m => m is not null).Take(1)!;

    // A future game version with neither method: skip this patch instead of failing the mod.
    private static bool Prepare() => TargetMethods().Any();

    [HarmonyPrefix]
    private static bool Before() => !Chat.IsOpen;
}
