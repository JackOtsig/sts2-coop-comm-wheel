using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;
using Sts2Loc;
using Sts2Ui;

namespace Sts2CommWheel;

/// <summary>
/// Puts what someone said on screen. In a fight, with the fight in front: the game's own speech bubble
/// (NSpeechBubbleVfx) over the sender's character, in their character's colour, as the game's Ping does. Anywhere else
/// (map, rewards, shop...): a compact plate level with the sender's row in the player list at the top left, with their
/// map marker pointing at their portrait, so four players' messages sit in four rows and never cover each other or the
/// top bar. One message per player: a new one replaces their last. The slot's icon leads the text.
///
/// The text is cleaned (Clean.Text) and its square brackets escaped, so nothing in it is read as BBCode; the icon
/// tag is made here from the mod's own list, never from the packet.
/// </summary>
internal static class Show
{
    private const string LayerName = "Sts2CommWheelBubbles";
    private static readonly Dictionary<ulong, Control> _bubbles = new();
    private static CanvasLayer? _layer;
    private static bool _toldAlone;
    private static object? _toldFor;

    /// <summary>
    /// Every message is also logged, so a shared co-op log shows what was said and when. Typed text is not: logs
    /// travel with Log Share and the game's feedback reports, so only its length is.
    /// </summary>
    internal static void Say(ulong from, CommSayMessage say)
    {
        string name = Comm.NameOf(from);
        if (say.Typed)
            Main.Logger.Info($"{name} typed a message ({Clean.Letters(say.text)} letters)");
        else
        {
            string extra = (say.icon, say.pointedCreature) switch
            {
                (0, 0) => "",
                _ => $" (icon {say.icon}, creature {say.pointedCreature})",
            } + (say.auto ? " (auto)" : "");
            Main.Logger.Info($"{name} said: {say.text}{extra}");
        }
        if (from != Comm.Me && (say.auto ? !ModMenuPage.ShowOthersAuto : say.Typed && !ModMenuPage.ShowOthersTyped)) return;
        Chat.Add(from, name, say.text, say.Typed, say.auto);
        if (TestMode.IsOn) return;
        if (say.hurry) HurryPatch.WordsArrived(from);
        try { Bubble(from, say); }
        catch (Exception ex) { Main.Logger.Warn($"Couldn't show a Comm Wheel message: {ex.Message}"); }
    }

    private static void Bubble(ulong from, CommSayMessage say)
    {
        var run = RunManager.Instance.DebugOnlyGetState();
        var player = run?.Players.FirstOrDefault(p => p.NetId == from);
        if (player is null || NRun.Instance is null) return;

        string text = Clean.ForBbcode(say.text);
        // Long typed lines get time to be read: a second per 25 letters past 25, at most 3 more.
        double seconds = ModMenuPage.MessageSeconds + Math.Clamp((Clean.Letters(say.text) - 25) / 25.0, 0, 3);

        if (_bubbles.TryGetValue(from, out var old) && GodotObject.IsInstanceValid(old)) old.QueueFree();
        Control? shown = null;
        var combat = NCombatRoom.Instance;
        if (combat is not null && CommButton.FightInFront)
        {
            // About three lines at most, so a bubble stays under the chat panel and inside the game's bubble art; the list has it whole.
            text = Clean.ForBbcode(Fit(say.text, Ui.Regular, 22, BubbleMax));
            if (Icons.Path(say.icon) is { } icon) text = $"[img=40x40]{icon}[/img] {text}";
            shown = NSpeechBubbleVfx.Create(text, player.Creature, seconds, player.Character.SpeechBubbleColor);
            if (shown is not null) combat.CombatVfxContainer.AddChild(shown);
        }
        else if (Row(player) is { } row)
        {
            shown = Plate(player, say.text, say.icon, row, seconds);
        }
        if (shown is not null) _bubbles[from] = shown;
        if (say.pointedCreature != 0) Marker(player, say.pointedCreature, seconds);
    }

    /// <summary>
    /// The sender's map marker (the arrow their character has on the map and in the wheel) over the enemy they pointed
    /// at, bobbing, for as long as the bubble lasts. Only in a fight, with the fight in front.
    /// </summary>
    private static readonly List<(Control Marker, NCreature Enemy)> _markers = new();

    /// <summary>Each frame: a marker goes as soon as its enemy dies or the fight is no longer on screen; a plate under the
    /// pointer turns see-through, so it never hides a map point.</summary>
    internal static void Pump()
    {
        foreach (var shown in _bubbles.Values)
            if (shown is PanelContainer plate && GodotObject.IsInstanceValid(plate) && plate.GetChildCount() > 0)
            {
                float a = plate.GetGlobalRect().HasPoint(plate.GetGlobalMousePosition()) ? 0.2f : 1f;
                plate.SelfModulate = new Color(1, 1, 1, a);
                if (plate.GetChild(0) is CanvasItem inside) inside.Modulate = new Color(1, 1, 1, a);
            }
        for (int i = _markers.Count - 1; i >= 0; i--)
        {
            var (m, enemy) = _markers[i];
            bool gone = !GodotObject.IsInstanceValid(m);
            if (!gone && (!GodotObject.IsInstanceValid(enemy) || enemy.Entity.IsDead || !CommButton.FightInFront)) { m.QueueFree(); gone = true; }
            if (gone) _markers.RemoveAt(i);
        }
    }

    private static void Marker(Player player, uint combatId, double seconds)
    {
        var combat = NCombatRoom.Instance;
        if (combat is null || ActiveScreenContext.Instance.GetCurrentScreen() != combat) return;
        var enemy = combat.CreatureNodes.FirstOrDefault(c => c.Entity.CombatId == combatId);
        string path = $"res://images/packed/map/icons/map_marker_{player.Character.Id.Entry.ToLowerInvariant()}.png";
        if (enemy is null || !ResourceLoader.Exists(path)) return;
        // Above the enemy's intents, never on them; below the top bar.
        var hit = enemy.Hitbox.GetGlobalRect();
        float top = hit.Position.Y;
        if (enemy.IntentContainer is { } intents && intents.IsVisibleInTree()) top = Math.Min(top, intents.GetGlobalRect().Position.Y);
        var size = new Vector2(64, 64);
        var at = new Vector2(hit.GetCenter().X - size.X / 2f, Math.Max(96f, top - size.Y - 12f));
        var marker = new TextureRect
        {
            Texture = GD.Load<Texture2D>(path), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Size = size, Position = at - new Vector2(0, 30),
            MouseFilter = Control.MouseFilterEnum.Ignore, Modulate = new Color(1, 1, 1, 0),
        };
        Layer().AddChild(marker);
        _markers.Add((marker, enemy));
        var tw = marker.CreateTween();
        tw.TweenProperty(marker, "modulate:a", 1f, 0.15);
        tw.Parallel().TweenProperty(marker, "position", at, 0.35).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Bounce);
        for (int i = 0; i < (int)(seconds / 0.8); i++)
        {
            tw.TweenProperty(marker, "position", at - new Vector2(0, 10), 0.4).SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Sine);
            tw.TweenProperty(marker, "position", at, 0.4).SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Sine);
        }
        tw.TweenProperty(marker, "modulate:a", 0f, 0.3);
        tw.TweenCallback(Callable.From(marker.QueueFree));
    }

    /// <summary>The player's row in the list at the top left.</summary>
    private static Rect2? Row(Player player)
    {
        var entry = NRun.Instance!.FindChildren("*", "", true, false).OfType<NMultiplayerPlayerState>()
            .FirstOrDefault(s => s.Player == player && s.IsVisibleInTree());
        return entry?.GetGlobalRect();
    }

    internal static readonly Color PlateBack = new(0.05f, 0.07f, 0.11f, 0.92f), Outline = new(0.0756f, 0.12084f, 0.18f);

    /// <summary>
    /// A one-line plate, 48 px tall, starting just right of the row: the sender's map marker pointing left at their
    /// portrait, the slot's icon, then the words (Kreon 22, cream). It slides in from the left and fades out. At most
    /// 640 px wide: longer words end in "…" (the chat's list has them whole).
    /// </summary>
    private static Control Plate(Player player, string text, byte icon, Rect2 row, double seconds)
    {
        const float Height = 48f;
        var box = new StyleBoxFlat { BgColor = PlateBack, BorderColor = new Color(Ui.Gold, 0.75f), AntiAliasing = true };
        box.SetBorderWidthAll(2);
        box.SetCornerRadiusAll(12);
        box.ContentMarginLeft = 8; box.ContentMarginRight = 14; box.ContentMarginTop = 4; box.ContentMarginBottom = 4;
        var plate = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, Height) };
        plate.AddThemeStyleboxOverride("panel", box);
        var line = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Begin };
        line.AddThemeConstantOverride("separation", 8);
        string marker = $"res://images/packed/map/icons/map_marker_{player.Character.Id.Entry.ToLowerInvariant()}.png";
        if (ResourceLoader.Exists(marker))
        {
            // In a plain holder: a container resets its children's rotation, and the marker has to point left.
            var holder = new Control { CustomMinimumSize = new Vector2(28, 28), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                                       MouseFilter = Control.MouseFilterEnum.Ignore };
            holder.AddChild(new TextureRect
            {
                Texture = GD.Load<Texture2D>(marker), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Size = new Vector2(28, 28),
                PivotOffset = new Vector2(14, 14), Rotation = (float)(Math.PI / 2), MouseFilter = Control.MouseFilterEnum.Ignore,
            });
            line.AddChild(holder);
        }
        if (Icons.Texture(icon) is { } art)
            line.AddChild(new TextureRect
            {
                Texture = art, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(34, 34), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        var words = new RichTextLabel
        {
            BbcodeEnabled = true, FitContent = true, AutowrapMode = TextServer.AutowrapMode.Off, ScrollActive = false,
            MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        if (Ui.Regular is { } regular) words.AddThemeFontOverride("normal_font", regular);
        words.AddThemeFontSizeOverride("normal_font_size", 22);
        words.AddThemeColorOverride("default_color", Ui.Cream);
        words.AddThemeColorOverride("font_outline_color", Outline);
        words.AddThemeConstantOverride("outline_size", 6);
        L.Font(words);
        string fitted = Fit(text, words.GetThemeFont("normal_font"), 22, WordsMax);
        words.Text = Clean.ForBbcode(fitted);
        // Room for the outline past the last glyph, so a closing "…" isn't clipped.
        if (words.GetThemeFont("normal_font") is { } font) words.CustomMinimumSize = new Vector2(font.GetStringSize(fitted, HorizontalAlignment.Left, -1, 22).X + 10, 0);
        line.AddChild(words);
        plate.AddChild(line);

        // The row's own art ends about 250 px in; its box reaches further.
        var at = new Vector2(row.Position.X + Math.Min(row.Size.X, 250f) + 10f, row.Position.Y + row.Size.Y / 2f - Height / 2f);
        plate.Position = at - new Vector2(24, 0);
        plate.Modulate = new Color(1, 1, 1, 0);
        Layer().AddChild(plate);
        var tw = plate.CreateTween();
        tw.TweenProperty(plate, "modulate:a", 1f, 0.15);
        tw.Parallel().TweenProperty(plate, "position", at, 0.3).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Expo);
        tw.TweenInterval(seconds);
        tw.TweenProperty(plate, "modulate:a", 0f, 0.3);
        tw.TweenCallback(Callable.From(plate.QueueFree));
        return plate;
    }

    /// <summary>The plate's 640 px less its margins, marker and icon.</summary>
    private const float WordsMax = 540f;
    /// <summary>About three lines of the game's speech bubble.</summary>
    private const float BubbleMax = 720f;

    /// <summary>The text, cut with "…" so it is no wider than <paramref name="max"/> in this font.</summary>
    internal static string Fit(string text, Font? font, int size, float max)
    {
        if (font is null || font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X <= max) return text;
        int lo = 0, hi = Clean.Letters(text);
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (font.GetStringSize(Clean.Cut(text, mid) + "…", HorizontalAlignment.Left, -1, size).X <= max) lo = mid; else hi = mid - 1;
        }
        return Clean.Cut(text, lo) + "…";
    }

    // Above the map and the run's screens, under the wheel. Parented to NRun, so it goes with the run.
    private static Node Layer()
    {
        var run = NRun.Instance!;
        if (_layer is null || !GodotObject.IsInstanceValid(_layer) || _layer.GetParent() != run)
        {
            _layer = new CanvasLayer { Layer = 105, Name = LayerName };
            run.AddChild(_layer);
        }
        return _layer;
    }

    /// <summary>Once per co-op game: what you send only shows for you when nobody else has the mod.</summary>
    internal static void TellIfAlone()
    {
        var service = RunManager.Instance?.NetService;
        if (!ReferenceEquals(service, _toldFor)) { _toldFor = service; _toldAlone = false; }
        // Not in the first seconds: the host's hello may not have arrived yet.
        if (_toldAlone || Comm.Connected || Comm.ConnectedFor < 7 || NRun.Instance is null || TestMode.IsOn) return;
        _toldAlone = true;
        // After this player's own bubble has gone: the notice sits where the bubble rises to.
        var run = NRun.Instance;
        var timer = run.GetTree().CreateTimer(ModMenuPage.MessageSeconds + 0.3);
        timer.Timeout += () =>
        {
            if (GodotObject.IsInstanceValid(run) && run.IsInsideTree())
                Ui.Toast(run, L.T("Nobody else here has Co-op Comm Wheel, so only you see these messages."), 7);
        };
    }
}
