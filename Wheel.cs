using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Runs;
using Sts2Loc;
using Sts2Ui;

namespace Sts2CommWheel;

/// <summary>
/// The wheel: eight slots around a centre, the game's own emote-wheel art with words beside each wedge.
///
/// OPENING. Click the Ping button (the wheel stays open: click a slot, or Escape, right-click or the centre to
/// close). Hold C, or the key chosen in SSMM (let go over a slot to send it, in the centre to cancel). On a
/// controller, hold the right stick in, tilt it, let go. Only in a co-op run, on the run's own screens, and not
/// while typing in a text box.
///
/// LOOK. The game's wheel (scenes/ui/reaction_wheel.tscn) is icon-only and small: wedges are
/// images/ui/emote/wedge_2.png at 182x188, 170 px from the centre, tinted #e0f9ff40 and #c2f3ffc0 when picked,
/// pushed 25 px out. This wheel uses the same art and colours at 0.85 scale, with the slot's icon in the wedge and
/// its words outside it (Kreon Bold, cream with a dark outline; gold when picked), the player's map marker in the
/// centre turning to the pick as in the game's, over a light dim so the words read on any background.
/// </summary>
internal static class Wheel
{
    internal enum Mode { Click, Hold, Pad }

    private const string LayerName = "Sts2CommWheelLayer";
    private const float WedgeRadius = 170f, CenterRadius = 60f, OuterRadius = 300f, LabelGap = 122f, LabelWidth = 240f, LabelHeight = 76f, BaseScale = 0.85f;
    private static readonly Vector2 WedgeSize = new(182f, 188f);
    private static readonly Color WedgeColor = new("e0f9ff40"), WedgePicked = new("c2f3ffc0");
    private static readonly Color Outline = new(0.0756f, 0.12084f, 0.18f);

    private static CanvasLayer? _layer;
    private static Control? _root, _disc;
    private static readonly TextureRect[] _wedges = new TextureRect[8];
    private static readonly TextureRect[] _icons = new TextureRect[8];
    private static readonly Label[] _labels = new Label[8];
    private static TextureRect? _marker;
    private static Slot[] _slots = Wheels.Fight;
    private static Mode _mode;
    private static int _selected = -1;
    private static float _scale = 1f;
    private static bool _keyWasDown, _padWasDown;
    private static Vector2 _openedMouse;
    private static bool _mouseMoved;

    internal static bool IsOpen => _layer is not null && GodotObject.IsInstanceValid(_layer) && _layer.Visible;

    /// <summary>Which wheel is showing: true for the fight wheel.</summary>
    internal static bool FightWheel { get; private set; }

    internal static void Start() => _ = Loop();

    private static async Task Loop()
    {
        SceneTree? tree;
        while ((tree = Engine.GetMainLoop() as SceneTree) is null) await Task.Delay(500);
        bool warned = false;
        while (true)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            try { Frame(); Pointing.Frame(); ChatBox.Frame(); Auto.Pump(); Comm.Pump(); Show.Pump(); }
            catch (Exception ex)
            {
                if (!warned) Main.Logger.Warn($"Comm Wheel input failed: {ex.Message}");
                warned = true;
                try { ChatBox.Close(auto: true); } catch { Chat.Closed(auto: true, ChatBox.Clock); }
                Close();
            }
        }
    }

    // Polled each frame: the hold key and the controller's right stick, and where the pointer is.
    private static void Frame()
    {
        var key = ModMenuPage.WheelKey;
        bool keyDown = key != Key.None && Input.IsKeyPressed(key) && !Typing();
        bool padDown = Input.IsJoyButtonPressed(0, JoyButton.RightStick) && !Typing();

        if (!IsOpen)
        {
            if (Pointing.Active) { }
            else if (keyDown && !_keyWasDown && CommButton.Usable) Open(Mode.Hold, Mouse());
            else if (padDown && !_padWasDown && CommButton.Usable) Open(Mode.Pad, Screen() / 2f);
        }
        else
        {
            if (!CommButton.Usable) Close();
            else if (_mode == Mode.Pad)
            {
                var stick = new Vector2(Input.GetJoyAxis(0, JoyAxis.RightX), Input.GetJoyAxis(0, JoyAxis.RightY));
                if (stick.Length() > 0.5f) Select(SlotAt(stick));
                if (!padDown) Release();
            }
            else
            {
                // Nothing is picked until the pointer moves: a wheel opened from the button would otherwise pick
                // whichever slot points at the button.
                var mouse = Mouse();
                _mouseMoved |= mouse.DistanceTo(_openedMouse) > 6f;
                if (_mouseMoved) Select(SlotUnder(mouse));
                // A controller on a wheel opened from the focused button: either stick picks, A sends.
                var stick = new Vector2(Input.GetJoyAxis(0, JoyAxis.RightX) + Input.GetJoyAxis(0, JoyAxis.LeftX),
                                        Input.GetJoyAxis(0, JoyAxis.RightY) + Input.GetJoyAxis(0, JoyAxis.LeftY));
                if (_mode == Mode.Click && stick.Length() > 0.5f) { _mouseMoved = false; _openedMouse = mouse; Select(SlotAt(stick)); }
                if (_mode == Mode.Click && _selected >= 0 && (Input.IsActionJustPressed("ui_accept") || Input.IsActionJustPressed("ui_select"))) Release();
                if (_mode == Mode.Hold && !keyDown) Release();
            }
        }
        _keyWasDown = keyDown;
        _padWasDown = padDown;
    }

    /// <summary>
    /// The slot under the pointer. Held open (key), any direction away from the centre counts, so a quick flick works.
    /// Clicked open, only the wheel itself and the words beside it: a click anywhere else closes it without sending.
    /// </summary>
    private static int SlotUnder(Vector2 mouse)
    {
        var d = mouse - Center();
        if (d.Length() < CenterRadius * _scale) return -1;
        if (_mode == Mode.Hold) return SlotAt(d);
        if (d.Length() <= OuterRadius * _scale) return SlotAt(d);
        for (int i = 0; i < 8; i++)
            if (_labels[i].GetGlobalRect().HasPoint(mouse)) return i;
        return -1;
    }

    /// <summary>The chat just closed: a key or stick still held isn't a new press, so it doesn't open the wheel.</summary>
    internal static void HeldAtClose() { _keyWasDown = true; _padWasDown = true; }

    internal static bool Typing() =>
        (Engine.GetMainLoop() as SceneTree)?.Root.GuiGetFocusOwner() is LineEdit or TextEdit;

    private static Vector2 Mouse() => (Engine.GetMainLoop() as SceneTree)?.Root.GetMousePosition() ?? Vector2.Zero;
    private static Vector2 Screen() => (Engine.GetMainLoop() as SceneTree)?.Root.GetVisibleRect().Size ?? new Vector2(1920, 1080);
    private static Vector2 Center() => _disc!.Position;

    /// <summary>Where a wheel opened from the button goes: the middle of the screen, a little high, clear of the hand.</summary>
    internal static Vector2 Middle() => Screen() * new Vector2(0.5f, 0.45f);

    /// <summary>The slot in a direction: 0 Up, then clockwise. Screen angles grow clockwise (y points down).</summary>
    internal static int SlotAt(Vector2 d)
    {
        int fromRight = (int)Math.Round(Math.Atan2(d.Y, d.X) / (Math.PI / 4));
        return ((fromRight % 8) + 8 + 2) % 8;
    }

    private static Vector2 DirOf(int slot)
    {
        double a = (slot - 2) * Math.PI / 4;
        return new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
    }

    // ------------------------------------------------------------------ open and close

    internal static void Open(Mode mode, Vector2 at)
    {
        if (!CommButton.Usable || NRun.Instance is null) return;
        ChatBox.Close(auto: false);
        if (!Ensure()) return;
        _mode = mode;
        FightWheel = CommButton.InFight;
        _slots = FightWheel ? Wheels.Fight : Wheels.Run;

        var screen = Screen();
        _scale = BaseScale * Math.Min(screen.X / 1920f, screen.Y / 1080f);
        for (int i = 0; i < 8; i++) Fill(i);
        if (_marker is not null) _marker.Texture = MyMarker();

        // Keep the whole wheel, words included, on screen.
        float reachX = (WedgeRadius + LabelGap + LabelWidth) * _scale, reachY = (WedgeRadius + LabelGap) * _scale + LabelHeight * _scale;
        at = new Vector2(Math.Clamp(at.X, reachX, Math.Max(reachX, screen.X - reachX)), Math.Clamp(at.Y, reachY, Math.Max(reachY, screen.Y - reachY)));
        _disc!.Position = at;
        _disc.Scale = Vector2.One * 0.9f * _scale;
        _disc.Modulate = new Color(1, 1, 1, 0);
        _selected = -1;
        if (_marker is not null) _marker.Visible = false;
        for (int i = 0; i < 8; i++) Unpick(i, instant: true);
        _layer!.Visible = true;
        var tw = _disc.CreateTween().SetParallel();
        tw.TweenProperty(_disc, "scale", Vector2.One * _scale, 0.12).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Expo);
        tw.TweenProperty(_disc, "modulate:a", 1f, 0.1);
        if (mode == Mode.Hold) Input.WarpMouse(_root!.GetViewportTransform() * at);   // the pointer starts in the centre, as in the game's wheel
        _openedMouse = mode == Mode.Hold ? at : Mouse();
        _mouseMoved = false;
    }

    internal static void Close()
    {
        if (!IsOpen) return;
        _layer!.Visible = false;
        _selected = -1;
    }

    private static void Release()
    {
        int pick = _selected;
        Close();
        if (pick >= 0) Send.Slot(_slots[pick], controller: _mode == Mode.Pad || NControllerManager.Instance?.IsUsingDirectionalNavigation == true);
    }

    private static void Select(int slot)
    {
        if (slot == _selected) return;
        if (_selected >= 0) Unpick(_selected, instant: false);
        _selected = slot;
        if (slot >= 0) Pick(slot);
        if (_marker is not null)
        {
            _marker.Visible = slot >= 0;      // pointing at nothing until there's a pick
            var d = slot >= 0 ? DirOf(slot) : Vector2.Zero;
            _marker.Position = d * 30f - _marker.Size / 2f;
            _marker.Rotation = slot >= 0 ? (float)(Math.Atan2(d.Y, d.X) - Math.PI / 2) : 0f;
        }
    }

    private static void Pick(int i)
    {
        var w = _wedges[i];
        var tw = w.CreateTween().SetParallel();
        tw.TweenProperty(w, "position", WedgeHome(i) + DirOf(i) * 25f, 0.05).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Expo);
        tw.TweenProperty(w, "self_modulate", WedgePicked, 0.05);
        _labels[i].AddThemeColorOverride("font_color", Ui.Gold);
    }

    private static void Unpick(int i, bool instant)
    {
        var w = _wedges[i];
        if (instant) { w.Position = WedgeHome(i); w.SelfModulate = WedgeColor; }
        else
        {
            var tw = w.CreateTween().SetParallel();
            tw.TweenProperty(w, "position", WedgeHome(i), 0.2).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Expo);
            tw.TweenProperty(w, "self_modulate", WedgeColor, 0.2);
        }
        _labels[i].AddThemeColorOverride("font_color", Ui.Cream);
    }

    // ------------------------------------------------------------------ building

    private static Vector2 WedgeHome(int i) => DirOf(i) * WedgeRadius - WedgeSize / 2f;

    private static bool Ensure()
    {
        var run = NRun.Instance;
        if (run is null) return false;
        if (_layer is not null && GodotObject.IsInstanceValid(_layer) && _layer.GetParent() == run) return true;

        _layer = new CanvasLayer { Layer = 110, Name = LayerName, Visible = false };
        _root = new Control { MouseFilter = Control.MouseFilterEnum.Stop, Theme = Ui.Theme };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var dim = new ColorRect { Color = new Color(0, 0, 0, 0.5f), MouseFilter = Control.MouseFilterEnum.Ignore };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(dim);
        _root.GuiInput += OnInput;

        // Escape and the controller's back button close it, before the game sees them (as the dialogs do it).
        var back = new Button { Flat = true, FocusMode = Control.FocusModeEnum.None, MouseFilter = Control.MouseFilterEnum.Ignore,
                                Modulate = new Color(1, 1, 1, 0), Size = Vector2.One };
        Ui.BackOn(back);
        back.Pressed += Close;
        _root.AddChild(back);

        // The disc: everything is placed around its origin and scaled with it.
        _disc = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        // A dark backing that fades out past the words, so busy art (Neow's text, the map's banner) never shows
        // through the wedges or behind a label.
        var fade = new Gradient();
        fade.SetColor(0, new Color(0.03f, 0.05f, 0.08f, 0.86f));
        fade.SetColor(1, new Color(0.03f, 0.05f, 0.08f, 0f));
        fade.AddPoint(0.62f, new Color(0.03f, 0.05f, 0.08f, 0.8f));
        const float Reach = 480f;
        var backing = new TextureRect
        {
            Texture = new GradientTexture2D { Gradient = fade, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f),
                                              FillTo = new Vector2(1f, 0.5f), Width = 256, Height = 256 },
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, Size = Vector2.One * Reach * 2f, Position = -Vector2.One * Reach,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _disc.AddChild(backing);
        var wedgeArt = Load("res://images/ui/emote/wedge_2.png");
        var shadowArt = Load("res://images/ui/emote/wedge_shadow.png");
        for (int i = 0; i < 8; i++)
        {
            var d = DirOf(i);
            float angle = (float)Math.Atan2(d.Y, d.X);
            if (shadowArt is not null)
                _disc.AddChild(new TextureRect
                {
                    Texture = shadowArt, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    Size = WedgeSize, PivotOffset = WedgeSize / 2f, Position = WedgeHome(i) + new Vector2(4, 6), Rotation = angle,
                    SelfModulate = new Color(0, 0, 0, 0.125f), MouseFilter = Control.MouseFilterEnum.Ignore,
                });
            _wedges[i] = new TextureRect
            {
                Texture = wedgeArt, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                Size = WedgeSize, PivotOffset = WedgeSize / 2f, Position = WedgeHome(i), Rotation = angle,
                SelfModulate = WedgeColor, MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _disc.AddChild(_wedges[i]);
            // The icon sits on the wedge but doesn't turn with it.
            _icons[i] = new TextureRect
            {
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                Size = new Vector2(84, 84), PivotOffset = new Vector2(42, 42), Rotation = -angle,
                Position = WedgeSize / 2f - new Vector2(42, 42), MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _wedges[i].AddChild(_icons[i]);
            _labels[i] = MakeLabel(i);
            _disc.AddChild(_labels[i]);
        }
        _marker = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Size = new Vector2(64, 64), PivotOffset = new Vector2(32, 32), Position = new Vector2(-32, -32), MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _disc.AddChild(_marker);
        _root.AddChild(_disc);
        _layer.AddChild(_root);
        run.AddChild(_layer);
        return true;
    }

    private static Label MakeLabel(int i)
    {
        var d = DirOf(i);
        var anchor = d * (WedgeRadius + LabelGap);
        var label = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart, Size = new Vector2(LabelWidth, LabelHeight),
            MouseFilter = Control.MouseFilterEnum.Ignore, ClipText = true, MaxLinesVisible = 2,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            HorizontalAlignment = d.X > 0.3f ? HorizontalAlignment.Left : d.X < -0.3f ? HorizontalAlignment.Right : HorizontalAlignment.Center,
            VerticalAlignment = d.Y < -0.9f ? VerticalAlignment.Bottom : d.Y > 0.9f ? VerticalAlignment.Top : VerticalAlignment.Center,
        };
        // Just outside the wedge, which reaches about 290 px out when it's picked and pushed out.
        label.Position = new Vector2(
            d.X > 0.3f ? anchor.X : d.X < -0.3f ? anchor.X - LabelWidth : anchor.X - LabelWidth / 2f,
            d.Y < -0.9f ? anchor.Y - LabelHeight : d.Y > 0.9f ? anchor.Y : anchor.Y - LabelHeight / 2f);
        if (Ui.Bold is { } bold) label.AddThemeFontOverride("font", bold);
        L.Font(label);
        label.AddThemeFontSizeOverride("font_size", 26);
        label.AddThemeColorOverride("font_color", Ui.Cream);
        label.AddThemeColorOverride("font_outline_color", Outline);
        label.AddThemeConstantOverride("outline_size", 10);
        label.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.25f));
        label.AddThemeConstantOverride("shadow_offset_x", 3);
        label.AddThemeConstantOverride("shadow_offset_y", 2);
        label.AddThemeConstantOverride("line_spacing", -4);
        return label;
    }

    private static void Fill(int i)
    {
        var slot = _slots[i];
        _icons[i].Texture = Icons.Texture(Icons.Number(slot.Icon));
        _icons[i].Scale = Vector2.One * Icons.Scale(slot.Icon);
        _labels[i].Text = Tokens.ForWheel(Wheels.Words(slot));
    }

    private static Texture2D? Load(string path) => ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;

    private static Texture2D? MyMarker()
    {
        // Loaded by path: the game's cached copy (Character.MapMarker) is freed between rooms.
        try
        {
            var me = LocalContext.GetMe(RunManager.Instance.DebugOnlyGetState());
            return me is null ? null : Load($"res://images/packed/map/icons/map_marker_{me.Character.Id.Entry.ToLowerInvariant()}.png");
        }
        catch { return null; }
    }

    private static void OnInput(InputEvent e)
    {
        // On the release: a pointed slot starts the game's targeting, and the release of the click that picked the
        // slot would otherwise end it at once with no target.
        if (e is not InputEventMouseButton mb) return;
        _root!.AcceptEvent();
        if (mb.ButtonIndex == MouseButton.Right && mb.Pressed) Close();
        else if (mb.ButtonIndex == MouseButton.Left && !mb.Pressed)
        {
            if (_selected >= 0) Release();
            else if (_mode == Mode.Click) Close();
        }
    }
}
