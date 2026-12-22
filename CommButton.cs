using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using Sts2Loc;
using Sts2Ui;

namespace Sts2CommWheel;

/// <summary>
/// The Ping button, always there in a co-op run, opening the wheel.
///
/// LOOK. A copy of the game's own Ping button (scenes/combat/ping_button.tscn): event_button.png through the hsv
/// shader, "Ping" (the game's own word for it, so it's translated) in Kreon Bold 24, cream with a dark outline. On
/// hover it brightens and lifts 2 px at once, and eases back over 0.5 s; a press sinks it 4 px. As NPingButton does.
/// Instancing the game's scene would bring NPingButton's fight-only wiring with it, so it's drawn here instead, and
/// the game's own button is hidden while this one is on.
///
/// WHERE. 0.8 of the game's size everywhere. In a fight, with the fight in front: under End Turn's right half
/// (1716,952 on the 1920x1080 canvas), clear of a full hand, End Turn and the discard pile. Anywhere else: under the
/// player list at the top left, which is the same place on every screen (map, rewards, shop, events, rest sites).
/// Moving between the two, it glides there (0.3 s), never while the pointer is on it.
///
/// WHEN. Co-op run, the setting on, and one of the run's own screens in front (Allowed), re-checked ten times a
/// second. Its own CanvasLayer under NRun, so it goes away with the run.
/// </summary>
internal static class CommButton
{
    private const string LayerName = "Sts2CommWheelButtonLayer";
    private static readonly Vector2 FightAt = new(1716f, 952f), Size = new(150f, 70f);
    private const float ButtonScale = 0.8f, ListGap = 16f;
    private static readonly Vector2 ListFallback = new(24f, 424f);
    private static readonly Color Outline = new(0.0756f, 0.12084f, 0.18f);

    // The run's own screens, by type name: rooms, the map, rewards and card choices, the open shop, the treasure
    // relic pick. Not menus, popups, deck and pile views, the game-over screen or tutorials.
    private static readonly HashSet<string> Allowed =
    [
        "NCombatRoom", "NEventRoom", "NMerchantRoom", "NMerchantInventory", "NFakeMerchant", "NRestSiteRoom", "NTreasureRoom",
        "NTreasureRoomRelicCollection", "NMapRoom", "NMapScreen", "NRewardsScreen", "NCardRewardSelectionScreen",
        "NCardGridSelectionScreen", "NChooseACardSelectionScreen", "NChooseABundleSelectionScreen", "NChooseARelicSelection",
        "NCrystalSphereScreen",
    ];

    private static CanvasLayer? _layer;
    private static GameButton? _ping, _chat;
    private static Key _tipKey = Key.None, _chatTipKey = Key.None;
    private static int _generation;

    internal static void Start()
    {
        int generation = ++_generation;
        _ = Loop(generation);
    }

    private static async Task Loop(int generation)
    {
        bool warned = false;
        while (generation == _generation)
        {
            try { Tick(); }
            catch (Exception ex)
            {
                if (!warned) Main.Logger.Warn($"Comm Wheel button update failed: {ex.Message}");
                warned = true;
            }
            var tree = NGame.Instance?.GetTree() ?? Engine.GetMainLoop() as SceneTree;
            if (tree is null) return;
            await tree.ToSignal(tree.CreateTimer(0.1, processAlways: true, processInPhysics: false, ignoreTimeScale: true),
                                SceneTreeTimer.SignalName.Timeout);
        }
    }

    /// <summary>The wheel can open: co-op, setting on, and one of the run's own screens in front.</summary>
    internal static bool Usable => ModMenuPage.On && (Comm.InCoop || Comm.ForceCoop) && NRun.Instance is not null &&
                                   RunScreen(ActiveScreenContext.Instance.GetCurrentScreen());

    // The type or one it's built on: the shop room is an NStandardMerchantRoom, which is an NMerchantRoom.
    private static bool RunScreen(object? screen)
    {
        for (var t = screen?.GetType(); t is not null && t != typeof(object); t = t.BaseType)
            if (Allowed.Contains(t.Name)) return true;
        return false;
    }

    internal static bool InFight => CombatManager.Instance.IsInProgress && NCombatRoom.Instance is not null;

    /// <summary>The fight itself is what's on screen (not the map or a card choice opened during it).</summary>
    internal static bool FightInFront => InFight && ActiveScreenContext.Instance.GetCurrentScreen() == NCombatRoom.Instance;

    private static void Tick()
    {
        bool show = Usable && !Wheel.IsOpen && !Pointing.Active;
        if (!show)
        {
            if (_layer is not null && GodotObject.IsInstanceValid(_layer)) _layer.Visible = false;
            return;
        }
        if (!Ensure()) return;
        bool appearing = !_layer!.Visible;
        _layer.Visible = true;
        if (ModMenuPage.WheelKey != _tipKey)
        {
            _tipKey = ModMenuPage.WheelKey;
            _ping!.Root.TooltipText = _tipKey == Key.None ? L.T("Open the Comm Wheel.")
                : L.F("Open the Comm Wheel. Hold {0} to open it anywhere.", OS.GetKeycodeString(_tipKey));
        }
        if (ModMenuPage.ChatKey != _chatTipKey)
        {
            _chatTipKey = ModMenuPage.ChatKey;
            _chat!.Root.TooltipText = _chatTipKey == Key.None ? L.T("Type a message to the others.")
                : L.F("Type a message to the others. Or press {0}.", OS.GetKeycodeString(_chatTipKey));
        }
        _chat!.Root.Visible = ModMenuPage.ChatOn;
        Place(appearing);
    }

    private static bool Ensure()
    {
        var run = NRun.Instance;
        if (run is null) return false;
        if (_layer is not null && GodotObject.IsInstanceValid(_layer) && _layer.GetParent() == run &&
            _ping is not null && GodotObject.IsInstanceValid(_ping.Root) && _chat is not null && GodotObject.IsInstanceValid(_chat.Root))
            return true;

        _layer = new CanvasLayer { Layer = 60, Name = LayerName, Visible = false };
        _tipKey = _chatTipKey = Key.None - 1;
        _ping = new GameButton("CommWheelPing", PingWord(), () => Wheel.Open(Wheel.Mode.Click, Wheel.Middle()));
        // A press that closed the open panel (a click outside it) doesn't reopen it on release.
        _chat = new GameButton("CommWheelChat", L.T("Chat"), () => { if (ChatBox.ClosedAt < _chat!.DownAt) ChatBox.Open(); });
        _layer.AddChild(_ping.Root);
        _layer.AddChild(_chat.Root);
        run.AddChild(_layer);
        _ping.Root.FocusNeighborRight = _chat.Root.GetPath();
        _chat.Root.FocusNeighborLeft = _ping.Root.GetPath();
        return true;
    }

    private static string PingWord()
    {
        try { return new LocString("gameplay_ui", "PING_BUTTON").GetFormattedText(); }
        catch { return L.T("Ping"); }
    }

    /// <summary>One button with the look of the game's Ping button: art through the hsv shader, a word on it.</summary>
    private sealed class GameButton
    {
        internal readonly Control Root;
        private readonly Control _visuals;
        private readonly ShaderMaterial _hsv = new();
        private readonly Action _pressed;
        private Tween? _style;
        private bool _hover, _down;
        internal double DownAt { get; private set; }

        internal GameButton(string name, string word, Action pressed)
        {
            _pressed = pressed;
            Root = new Control { Name = name, Size = Size, CustomMinimumSize = Size, MouseFilter = Control.MouseFilterEnum.Stop,
                                 FocusMode = Control.FocusModeEnum.All, MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                                 Theme = Ui.Theme };
            _visuals = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Size = Size };
            if (ResourceLoader.Exists("res://shaders/hsv.gdshader"))
            {
                _hsv.Shader = GD.Load<Shader>("res://shaders/hsv.gdshader");
                _hsv.SetShaderParameter("h", 1f); _hsv.SetShaderParameter("s", 1f); _hsv.SetShaderParameter("v", 1f);
            }
            var image = new TextureRect
            {
                Texture = GD.Load<Texture2D>("res://images/packed/common_ui/event_button.png"), Material = _hsv,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                Size = Size, MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            var label = new Label
            {
                Text = word, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Size = Size, MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            if (Ui.Bold is { } bold) label.AddThemeFontOverride("font", bold);
            L.Font(label);
            label.AddThemeFontSizeOverride("font_size", 24);
            label.AddThemeColorOverride("font_color", Ui.Cream);
            label.AddThemeColorOverride("font_outline_color", Outline);
            label.AddThemeConstantOverride("outline_size", 12);
            label.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.19f));
            label.AddThemeConstantOverride("shadow_offset_x", 3);
            label.AddThemeConstantOverride("shadow_offset_y", 2);
            _visuals.AddChild(image);
            _visuals.AddChild(label);
            Root.AddChild(_visuals);

            Root.MouseEntered += () => { _hover = true; Restyle(); };
            Root.MouseExited += () => { _hover = false; _down = false; Restyle(); };
            Root.FocusEntered += () => { _hover = true; Restyle(); };
            Root.FocusExited += () => { _hover = false; Restyle(); };
            Root.GuiInput += OnInput;
            Restyle();
        }

        // ui_select is the game's controller confirm (ui_accept has no buttons in its input map).
        private void OnInput(InputEvent e)
        {
            bool pressed = e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } || e.IsActionPressed("ui_accept") || e.IsActionPressed("ui_select");
            bool released = e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } || e.IsActionReleased("ui_accept") || e.IsActionReleased("ui_select");
            if (pressed) { _down = true; DownAt = ChatBox.Clock; Restyle(); Root.AcceptEvent(); }
            else if (released && _down)
            {
                _down = false; Restyle(); Root.AcceptEvent();
                _pressed();
            }
        }

        // As NPingButton: hover brightens and lifts at once; leaving and pressing ease over 0.5 s.
        private void Restyle()
        {
            _style?.Kill();
            if (_hover && !_down)
            {
                _visuals.Position = new Vector2(0, -2);
                _hsv.SetShaderParameter("v", 1.5f);
                return;
            }
            _style = _visuals.CreateTween().SetParallel();
            _style.TweenProperty(_visuals, "position", _down ? new Vector2(0, 4) : Vector2.Zero, 0.5)
                  .SetEase(Tween.EaseType.Out).SetTrans(_down ? Tween.TransitionType.Cubic : Tween.TransitionType.Expo);
            _style.TweenMethod(Callable.From<float>(v => _hsv.SetShaderParameter("v", v)), (float)_hsv.GetShaderParameter("v"), 1f, 0.5)
                  .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Expo);
        }
    }

    private static void Place(bool appearing)
    {
        var button = _ping!.Root;
        var screen = button.GetViewportRect().Size;
        var s = screen / new Vector2(1920f, 1080f);
        float scale = ButtonScale * Math.Min(s.X, s.Y);
        var list = UnderPlayerList(scale);
        bool fight = FightInFront;
        // In a fight the Ping button sits by End Turn and Chat takes its usual place under the list; elsewhere they share that row.
        Move(_ping, fight ? FightAt * s : list, scale, appearing, ref _movePing);
        Move(_chat!, fight ? list : list + new Vector2((Size.X + ChatGap) * scale, 0), scale, appearing, ref _moveChat);
    }

    private static Tween? _movePing, _moveChat;
    private const float ChatGap = 14f;

    // Glides there, never while the pointer is on it.
    private static void Move(GameButton b, Vector2 at, float scale, bool appearing, ref Tween? move)
    {
        var button = b.Root;
        button.Scale = new Vector2(scale, scale);
        if (appearing || button.Position.DistanceTo(at) <= 2f) { move?.Kill(); move = null; button.Position = at; return; }
        if (move is not null && move.IsValid() && move.IsRunning() || button.GetGlobalRect().HasPoint(button.GetGlobalMousePosition())) return;
        move = button.CreateTween();
        move.TweenProperty(button, "position", at, 0.3).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Expo);
    }

    // Under the last visible portrait in the player list, whatever the number of players.
    private static Vector2 UnderPlayerList(float scale)
    {
        var list = (NRun.Instance!.GlobalUi?.MultiplayerPlayerContainer?.GetChildren() ?? [])
            .OfType<NMultiplayerPlayerState>().Where(p => p.IsVisibleInTree()).ToList();
        if (list.Count == 0) return ListFallback * scale / ButtonScale;
        var bottom = list.Max(p => p.GetGlobalRect().End.Y);
        var left = list.Min(p => p.GetGlobalRect().Position.X);
        return new Vector2(Math.Max(left, 8f), bottom + ListGap * scale / ButtonScale);
    }

    internal static Rect2? Rect => _layer is { Visible: true } && _ping is not null && GodotObject.IsInstanceValid(_ping.Root) ? _ping.Root.GetGlobalRect() : null;
    internal static Rect2? ChatRect => _layer is { Visible: true } && _chat is not null && GodotObject.IsInstanceValid(_chat.Root) && _chat.Root.Visible ? _chat.Root.GetGlobalRect() : null;

    /// <summary>Off the fight: the bottom of the Ping and Chat row on screen, where the chat panel starts.</summary>
    internal static float? RowBottom
    {
        get
        {
            if (FightInFront || _ping is null || !GodotObject.IsInstanceValid(_ping.Root)) return null;
            var v = _ping.Root.GetViewportRect().Size;
            float scale = ButtonScale * Math.Min(v.X / 1920f, v.Y / 1080f);
            return UnderPlayerList(scale).Y + Size.Y * scale;
        }
    }
}

/// <summary>The game's own Ping button stays hidden while the Comm Wheel is on: ours is in its place.</summary>
[HarmonyPatch(typeof(NPingButton), "SetState")]
internal static class HideGamePing
{
    [HarmonyPostfix]
    private static void After(NPingButton __instance)
    {
        if (ModMenuPage.On) __instance.Visible = false;
        else if (!__instance.Visible) __instance.Visible = true;
    }
}
