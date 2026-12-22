using System.Reflection;
using System.Text.RegularExpressions;
using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Events;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Potions;
using MegaCrit.Sts2.Core.Nodes.Relics;
using MegaCrit.Sts2.Core.Nodes.RestSite;
using MegaCrit.Sts2.Core.Nodes.Rewards;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Runs;
using Sts2Loc;
using Sts2Ui;

namespace Sts2CommWheel;

/// <summary>
/// Slots that point at something: pick the slot, then what you mean.
///
/// IN A FIGHT: the game's own targeting arrow (NTargetManager, the one cards and potions use), enemies only. The
/// game shows your arrow to the others while you aim. When you click, the enemy's name goes into {target} and its
/// combat id travels with the message, so everyone sees your character's map marker over it (Show.Marker).
///
/// ELSEWHERE: the next click picks a card, relic, potion, reward, map node, event option or rest site option. A
/// gold frame shows what's under the pointer; nothing underneath gets the click. On the map, the game's own map
/// ping goes out too, so players without the mod see where. Other players' screens show different cards and
/// rewards, so there's no marker outside fights: the message names the thing.
///
/// Escape or a right-click cancels. A controller aims the fight arrow the game's way; outside fights the slot is
/// sent without a target ("that one").
/// </summary>
internal static class Pointing
{
    private const string LayerName = "Sts2CommWheelPointing";
    private static CanvasLayer? _layer;
    private static Control? _root, _frame;
    private static Label? _hint;
    private static Slot? _slot;
    private static List<(Control Node, Rect2 Rect)> _things = new();
    private static double _nextScan;

    /// <summary>Only the in-game probe sets this, to photograph pick mode without moving the real pointer.</summary>
    internal static Vector2? ProbePointer = null;

    internal static bool Active => _layer is not null && GodotObject.IsInstanceValid(_layer) && _layer.Visible;

    internal static void Start(Slot slot, bool controller)
    {
        ChatBox.Close(auto: false);
        if (CommButton.InFight && NCombatRoom.Instance is { } room && ActiveScreenContext.Instance.GetCurrentScreen() == room)
            _ = AimInFight(slot, controller);
        else if (controller)
        {
            // What the controller has focus on, if it's something that can be pointed at; else nothing is sent.
            for (Node? n = (Engine.GetMainLoop() as SceneTree)?.Root.GuiGetFocusOwner(); n is not null; n = n.GetParent())
                if (n is Control c && Pickable.Any(t => t.IsInstanceOfType(c)))
                {
                    if (c is NMapPoint { Point: { } point }) RunManager.Instance.FlavorSynchronizer.SendMapPing(point.coord);
                    Send.Pointed(slot, c);
                    return;
                }
            if (NRun.Instance is { } run) Ui.Toast(run, L.T("Select a card, reward, option or map node first."), 3);
        }
        else Pick(slot);
    }

    // ------------------------------------------------------------------ fights

    private static async Task AimInFight(Slot slot, bool controller)
    {
        var tm = NTargetManager.Instance;
        if (tm is null || tm.IsInSelection) return;      // the game is already aiming something: nothing to point with
        // The arrow starts at this player's character, as a card's starts at the card.
        var me = Dynamic.Me?.Creature;
        var from = NCombatRoom.Instance?.CreatureNodes.FirstOrDefault(c => c.Entity == me)?.Hitbox.GetGlobalRect().GetCenter()
                   ?? (Engine.GetMainLoop() as SceneTree)!.Root.GetMousePosition();
        // With the button still held (a held-key wheel let go over the slot never holds it), the game's card rule:
        // release over the enemy. Otherwise the next click picks it.
        var mode = controller ? TargetMode.Controller
                 : Input.IsMouseButtonPressed(MouseButton.Left) ? TargetMode.ReleaseMouseToTarget : TargetMode.ClickMouseToTarget;
        tm.StartTargeting(MegaCrit.Sts2.Core.Entities.Cards.TargetType.AnyEnemy, from, mode, () => !CommButton.InFight, null);
        var room = NCombatRoom.Instance;
        if (controller && room is not null)
        {
            // As the game's potions do it: only enemies can take focus, and the first one has it.
            var enemies = room.CreatureNodes.Where(c => c.Entity.IsEnemy && c.Entity.IsAlive).ToList();
            room.RestrictControllerNavigation(enemies.Select(c => c.Hitbox));
            enemies.FirstOrDefault()?.Hitbox.TryGrabFocus();
        }
        Node? node;
        try { node = await tm.SelectionFinished(); }
        finally { if (controller) room?.EnableControllerNavigation(); }
        if (node is NCreature { Entity: { } enemy }) Send.Pointed(slot, enemy);
    }

    // ------------------------------------------------------------------ everywhere else

    private static void Pick(Slot slot)
    {
        if (NRun.Instance is null || !Ensure()) return;
        _slot = slot;
        _nextScan = 0;
        _layer!.Visible = true;
        Frame();
    }

    internal static void Cancel()
    {
        if (Active) _layer!.Visible = false;
        _slot = null;
    }

    /// <summary>Each frame while picking: what's under the pointer gets the frame.</summary>
    internal static void Frame()
    {
        if (!Active) return;
        if (!CommButton.Usable) { Cancel(); return; }
        double now = Time.GetTicksMsec() / 1000.0;
        if (now >= _nextScan) { _things = Things(); _nextScan = now + 0.5; }
        var mouse = ProbePointer ?? _root!.GetGlobalMousePosition();
        var under = Under(mouse);
        _frame!.Visible = under is not null;
        if (under is { } u) { _frame.Position = u.Rect.Position - new Vector2(10, 10); _frame.Size = u.Rect.Size + new Vector2(20, 20); }
        // Beside the pointer, kept on screen.
        var screen = _root!.GetViewportRect().Size;
        var size = _hint!.GetCombinedMinimumSize();
        // Under the frame when there is one, beside the pointer otherwise.
        var at = under is { } f ? new Vector2(f.Rect.GetCenter().X - size.X / 2f, f.Rect.End.Y + 20) : mouse + new Vector2(24, 18);
        _hint.Position = new Vector2(Math.Clamp(at.X, 12, screen.X - size.X - 12), Math.Clamp(at.Y, 12, screen.Y - size.Y - 12));
    }

    private static (Control Node, Rect2 Rect)? Under(Vector2 at)
    {
        (Control, Rect2)? best = null;
        foreach (var t in _things)
            if (t.Rect.HasPoint(at) && (best is null || t.Rect.Area < best.Value.Item2.Area)) best = t;
        return best;
    }

    private static readonly Type[] Pickable =
    [
        typeof(NCardHolder), typeof(NMerchantSlot), typeof(NRelicBasicHolder), typeof(NPotionHolder), typeof(NRewardButton),
        typeof(NNormalMapPoint), typeof(NEventOptionButton), typeof(NRestSiteButton),
    ];

    // Only what's on the screen in front: the map's nodes, not the event behind the map; the rewards, not the hand
    // behind them.
    private static List<(Control, Rect2)> Things()
    {
        var list = new List<(Control, Rect2)>();
        if (ActiveScreenContext.Instance.GetCurrentScreen() is not Node screen) return list;
        foreach (var n in screen.FindChildren("*", "", true, false))
        {
            if (n is not Control c || !c.IsVisibleInTree() || !Pickable.Any(t => t.IsInstanceOfType(c))) continue;
            var hit = c.GetType().GetProperty("Hitbox", BindingFlags.Instance | BindingFlags.Public)?.GetValue(c) as Control;
            var rect = (hit is { } h && h.IsVisibleInTree() ? h : c).GetGlobalRect();
            if (rect.Area > 4f) list.Add((c, rect));
        }
        return list;
    }

    private static void OnInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } mb) return;
        _root!.AcceptEvent();
        if (mb.ButtonIndex == MouseButton.Right) { Cancel(); return; }
        if (mb.ButtonIndex != MouseButton.Left || _slot is not { } slot) return;
        if (Under(ProbePointer ?? _root.GetGlobalMousePosition()) is not { } u) return;   // a click on nothing: keep picking
        Cancel();
        if (u.Node is NMapPoint { Point: { } point })
            RunManager.Instance.FlavorSynchronizer.SendMapPing(point.coord);   // everyone sees where, with or without the mod
        Send.Pointed(slot, u.Node);
    }

    private static bool Ensure()
    {
        var run = NRun.Instance!;
        if (_layer is not null && GodotObject.IsInstanceValid(_layer) && _layer.GetParent() == run) return true;
        _layer = new CanvasLayer { Layer = 110, Name = LayerName, Visible = false };
        _root = new Control { MouseFilter = Control.MouseFilterEnum.Stop, Theme = Ui.Theme, MouseDefaultCursorShape = Control.CursorShape.Cross };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.GuiInput += OnInput;
        var back = new Button { Flat = true, FocusMode = Control.FocusModeEnum.None, MouseFilter = Control.MouseFilterEnum.Ignore,
                                Modulate = new Color(1, 1, 1, 0), Size = Vector2.One };
        Ui.BackOn(back);
        back.Pressed += Cancel;
        _root.AddChild(back);
        // The game's selection reticle: four gold corners (images/ui/combat/combat_reticle.png, 48x48).
        _frame = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        var corner = ResourceLoader.Exists("res://images/ui/combat/combat_reticle.png") ? GD.Load<Texture2D>("res://images/ui/combat/combat_reticle.png") : null;
        foreach (var (h, v, turn) in new[] { (0f, 0f, 0f), (1f, 0f, 90f), (1f, 1f, 180f), (0f, 1f, 270f) })
        {
            var c = new TextureRect
            {
                Texture = corner, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, Size = new Vector2(48, 48),
                PivotOffset = new Vector2(24, 24), RotationDegrees = turn, MouseFilter = Control.MouseFilterEnum.Ignore,
                AnchorLeft = h, AnchorRight = h, AnchorTop = v, AnchorBottom = v,
                OffsetLeft = -24 * (2 * h), OffsetTop = -24 * (2 * v), OffsetRight = 48 - 48 * h, OffsetBottom = 48 - 48 * v,
            };
            _frame.AddChild(c);
        }
        _root.AddChild(_frame);
        _hint = Ui.Text(L.T("Click what you mean. Right-click or Esc to cancel."), small: true);
        _hint.AutowrapMode = TextServer.AutowrapMode.Off;
        _hint.MouseFilter = Control.MouseFilterEnum.Ignore;
        _hint.AddThemeColorOverride("font_outline_color", new Color(0.0756f, 0.12084f, 0.18f));
        _hint.AddThemeConstantOverride("outline_size", 8);
        L.Font(_hint);
        _root.AddChild(_hint);
        _layer.AddChild(_root);
        run.AddChild(_layer);
        return true;
    }
}

/// <summary>The name of a thing a player pointed at, in their language: an enemy, card, relic, potion, map node...</summary>
internal static partial class Names
{
    [GeneratedRegex(@"\[[^\]]*\]")]
    private static partial Regex Tags();

    internal static string? Of(object? thing)
    {
        try
        {
            switch (thing)
            {
                case Creature c: return Title(c.Monster) ?? (c.Player is { } p ? Comm.NameOf(p.NetId) : null);
                case NCreature n: return Of(n.Entity);
                case NNormalMapPoint m: return MapWords(m.Point.PointType);
                case NRewardButton { Reward: { } reward }:
                    // "19 Gold", "Skill Potion"; a card reward's text is a sentence, so it gets a name of its own.
                    if (reward.GetType().Name.Contains("Card")) return L.T("the card reward");
                    return Clean.Text(Tags().Replace(reward.Description.GetFormattedText(), "")).TrimEnd('.');
                case Control node:
                    // Card holders, shop slots, relic and potion holders, rewards and options keep their model a level or two down.
                    foreach (var name in new[] { "Model", "CardNode", "Relic", "Potion", "Option", "Entry", "_cardNode" })
                        if (Get(node, name) is { } inner && (Title(inner) ?? Title(Get(inner, "Model"))) is { } t) return t;
                    return null;
            }
        }
        catch { /* a name is a nicety */ }
        return null;
    }

    private static object? Get(object? o, string name) => o is null ? null
        : name.StartsWith('_') ? o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(o)
        : o.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public)?.GetValue(o);

    internal static string? TitleOf(object? model) => Title(model);

    private static string? Title(object? model)
    {
        object? t = Get(model, "Title");
        string? text = t switch { string s => s, LocString l => l.GetFormattedText(), _ => null };
        text = text is null ? null : Clean.Text(Tags().Replace(text, ""));
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static string MapWords(MapPointType type) => type switch
    {
        MapPointType.Elite => L.T("this elite"),
        MapPointType.RestSite => L.T("this rest site"),
        MapPointType.Shop => L.T("this shop"),
        MapPointType.Treasure => L.T("this chest"),
        MapPointType.Unknown => L.T("this ? room"),
        MapPointType.Boss => L.T("the boss"),
        _ => L.T("this fight"),
    };
}
