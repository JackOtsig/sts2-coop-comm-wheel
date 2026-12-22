using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.Fonts;

namespace Sts2Ui;

internal enum Kind { Normal, Primary, Cancel }

/// <summary>
/// One look for every mod's popups, panels, buttons and messages: the game's own. Compiled into each mod
/// (Directory.Build.props adds src/Shared/*.cs), so mods don't depend on each other. It loads the game's fonts and art
/// by res:// path (the generic popup's slate stone frame and its green, blue and red cloth banners), recolours the art
/// the way the game's hsv shader does, and hands everything out as one Godot Theme. Set <see cref="Theme"/> on the root
/// of a mod screen and plain Labels, Buttons, LineEdits, CheckBoxes, sliders and PanelContainers take the look.
/// Missing art (a game update moved it) falls back to flat boxes, so nothing breaks.
/// </summary>
internal static class Ui
{
    // The game's palette (StsColors) and type sizes (popup title 32, popup body 26, tooltip 22, settings rows 28).
    internal static readonly Color Cream = new("FFF6E2"), Muted = new("E8DCBE"), Gold = new("EFC851"), Red = new("FF5555"),
        Green = new("7FFF00"), Blue = new("87CEEB");
    internal const int TitleSize = 32, BodySize = 24, SmallSize = 20, ButtonSize = 26, Gap = 16;
    internal static Color TextColor => Cream;
    internal static Color TitleColor => Gold;
    internal static readonly Color Backdrop = new(0, 0, 0, 0.8f); // StsColors.screenBackdrop

    static string Lang { get { try { return LocManager.Instance?.Language ?? "eng"; } catch { return "eng"; } } }

    static Font? GameFont(FontType type, string kreon)
    {
        try { if (Lang is "zhs" or "zht" && FontManager.GetSubstituteFont(Lang, type) is { } zh) return zh; } catch { }
        return ResourceLoader.Exists(kreon) ? GD.Load<Font>(kreon) : null;
    }
    internal static Font? Regular => GameFont(FontType.Regular, "res://themes/kreon_regular_glyph_space_one.tres");
    internal static Font? Bold => GameFont(FontType.Bold, "res://themes/kreon_bold_glyph_space_two.tres");

    // ---- art

    static readonly Dictionary<string, Texture2D?> _tex = new();

    /// <summary>A game texture, recoloured like hsv.gdshader with h, s, v (1, 1, 1 = unchanged), and optionally resized.</summary>
    static Texture2D? Tex(string path, float h = 1, float sat = 1, float v = 1, int size = 0)
    {
        var key = $"{path}|{h}|{sat}|{v}|{size}";
        if (_tex.TryGetValue(key, out var hit)) return hit;
        Texture2D? result = null;
        try
        {
            if (ResourceLoader.Exists(path) && GD.Load<Texture2D>(path) is { } t)
            {
                if (h == 1 && sat == 1 && v == 1 && size == 0) result = t;
                else
                {
                    // An atlas region can't be cut from a GPU-compressed atlas, so decompress the atlas once and cut it here.
                    var img = t is AtlasTexture at && at.Atlas is { } atlas ? Plain(atlas).GetRegion((Rect2I)at.Region) : Plain(t);
                    img = (Image)img.Duplicate();
                    if (h != 1 || sat != 1 || v != 1) img = Recolour(img, h, sat, v);
                    if (size > 0) img.Resize(size, size * img.GetHeight() / img.GetWidth(), Image.Interpolation.Lanczos);
                    result = ImageTexture.CreateFromImage(img);
                }
            }
        }
        catch (Exception e) { GD.PushWarning($"[Sts2Ui] {path}: {e.Message}"); }
        return _tex[key] = result;
    }

    static readonly Dictionary<ulong, Image> _plain = new();
    static Image Plain(Texture2D t)
    {
        if (_plain.TryGetValue(t.GetInstanceId(), out var hit)) return hit;
        var img = t.GetImage();
        if (img.IsCompressed()) img.Decompress();
        img.Convert(Image.Format.Rgba8);
        return _plain[t.GetInstanceId()] = img;
    }

    // Same maths as res://shaders/hsv.gdshader: rotate the hue in YIQ space, scale the chroma, scale the brightness.
    static Image Recolour(Image img, float h, float sat, float v)
    {
        var d = img.GetData();
        float a = (1f - h) * Mathf.Tau, c = Mathf.Cos(a), sn = Mathf.Sin(a);
        for (int i = 0; i < d.Length; i += 4)
        {
            float r = d[i] / 255f, g = d[i + 1] / 255f, b = d[i + 2] / 255f;
            float y = 0.2989f * r + 0.587f * g + 0.114f * b, ii = 0.5959f * r - 0.2774f * g - 0.3216f * b, q = 0.2115f * r - 0.5229f * g + 0.3114f * b;
            float i2 = (ii * c - q * sn) * sat * v, q2 = (ii * sn + q * c) * sat * v; y *= v;
            d[i] = (byte)Mathf.Clamp((y + 0.956f * i2 + 0.621f * q2) * 255f, 0, 255);
            d[i + 1] = (byte)Mathf.Clamp((y - 0.272f * i2 - 0.647f * q2) * 255f, 0, 255);
            d[i + 2] = (byte)Mathf.Clamp((y - 1.106f * i2 + 1.703f * q2) * 255f, 0, 255);
        }
        return Image.CreateFromData(img.GetWidth(), img.GetHeight(), false, Image.Format.Rgba8, d);
    }

    const string PopupArt = "res://images/atlases/ui_atlas.sprites/popup_vertical.tres",
        TipArt = "res://images/ui/hover_tip.png",
        BannerArt = "res://images/atlases/ui_atlas.sprites/popup_confirm_button.tres",
        CancelArt = "res://images/atlases/ui_atlas.sprites/popup_cancel_button.tres";

    static StyleBox Nine(Texture2D? t, int l, int top, int r, int b, float cl, float ct, float cr, float cb, StyleBox fallback)
    {
        if (t is null) return fallback;
        var sb = new StyleBoxTexture { Texture = t, TextureMarginLeft = l, TextureMarginTop = top, TextureMarginRight = r, TextureMarginBottom = b };
        sb.ContentMarginLeft = cl; sb.ContentMarginTop = ct; sb.ContentMarginRight = cr; sb.ContentMarginBottom = cb;
        return sb;
    }

    static StyleBoxFlat Flat(Color bg, Color border, int borderWidth, int radius, float margin)
    {
        var sb = new StyleBoxFlat { BgColor = bg, BorderColor = border };
        sb.SetBorderWidthAll(borderWidth); sb.SetCornerRadiusAll(radius); sb.SetContentMarginAll(margin);
        return sb;
    }

    /// <summary>The panel behind dialogs, banners, toasts and mod screens: the generic popup's stone, tinted slate like the game does.</summary>
    internal static StyleBox Frame() =>
        Nine(Tex(PopupArt, 0.505f, 1f, 0.75f), 80, 80, 80, 80, 56, 48, 56, 52, Flat(new Color(0.15f, 0.22f, 0.26f, 0.97f), new Color(Gold, 0.5f), 2, 10, 32));

    // A button's cloth banner in one state: 0 normal, 1 hover, 2 pressed, 3 disabled. The popup's tints: green for
    // yes (h 0.75), red for no; ordinary buttons keep the art's own blue so a main action and a chosen tab stand out.
    // Hover and press follow NPopupYesNoButton (saturation and brightness +0.25 on hover, -0.1 when pressed).
    // Compact buttons (list rows, small tools) use the same banner scaled to 60%.
    static StyleBox ButtonBox(Kind kind, int state, bool compact = false)
    {
        float ds = state switch { 1 => 0.25f, 2 => -0.1f, 3 => -0.7f, _ => 0f }, dv = state switch { 1 => 0.25f, 2 => -0.1f, 3 => -0.35f, _ => 0f };
        var (art, h, s, v) = kind switch
        {
            Kind.Cancel => (CancelArt, 1f, 0.75f, 1.2f),
            Kind.Primary => (BannerArt, 0.75f, 1.2f, 1.1f),
            _ => (BannerArt, 1f, 1f, 1.05f),
        };
        var fallback = Flat(kind switch { Kind.Cancel => new Color("8A2A20"), Kind.Primary => new Color("3C7A22"), _ => new Color("3C5A83") }, new Color(0, 0, 0, 0.5f), 2, 6, 14);
        return compact
            ? Nine(Tex(art, h, s + ds, v + dv, size: 116), 24, 13, 24, 13, 18, 5, 18, 8, fallback)
            : Nine(Tex(art, h, s + ds, v + dv), 40, 22, 40, 22, 30, 10, 30, 14, fallback);
    }

    // Keyboard and controller focus: a 3 px gold ring just outside the control (the game's own reticle is gold too).
    static StyleBoxFlat FocusRing()
    {
        var sb = Flat(Colors.Transparent, Gold, 3, 8, 0); sb.DrawCenter = false; sb.SetExpandMarginAll(5);
        return sb;
    }

    // ---- the theme

    static Theme? _theme; static string? _themeLang;

    /// <summary>The look as a Godot Theme. Rebuilt if the language changes (Chinese needs other fonts).</summary>
    internal static Theme Theme
    {
        get
        {
            if (_theme is null || _themeLang != Lang) { _themeLang = Lang; _theme = BuildTheme(); }
            return _theme;
        }
    }

    static Theme BuildTheme()
    {
        var t = new Theme { DefaultFontSize = BodySize };
        if (Regular is { } reg) t.DefaultFont = reg;
        var bold = Bold;
        var shadow = new Color(0, 0, 0, 0.3f);

        t.SetColor("font_color", "Label", Cream);
        t.SetColor("font_shadow_color", "Label", shadow);
        t.SetConstant("shadow_offset_x", "Label", 3); t.SetConstant("shadow_offset_y", "Label", 2);
        t.SetConstant("line_spacing", "Label", 4);

        t.SetTypeVariation("Sts2Title", "Label");
        if (bold is not null) t.SetFont("font", "Sts2Title", bold);
        t.SetFontSize("font_size", "Sts2Title", TitleSize);
        t.SetColor("font_color", "Sts2Title", Gold);
        t.SetColor("font_outline_color", "Sts2Title", new Color(0.33f, 0.25f, 0f));
        t.SetConstant("outline_size", "Sts2Title", 10);

        t.SetTypeVariation("Sts2Small", "Label");
        t.SetFontSize("font_size", "Sts2Small", SmallSize);
        t.SetColor("font_color", "Sts2Small", new Color(Cream, 0.82f));

        t.SetColor("default_color", "RichTextLabel", Cream);
        t.SetColor("font_shadow_color", "RichTextLabel", shadow);
        t.SetConstant("shadow_offset_x", "RichTextLabel", 3); t.SetConstant("shadow_offset_y", "RichTextLabel", 2);
        t.SetConstant("line_separation", "RichTextLabel", 4);
        if (bold is not null) t.SetFont("bold_font", "RichTextLabel", bold);
        foreach (var f in new[] { "normal_font_size", "bold_font_size", "italics_font_size", "bold_italics_font_size", "mono_font_size" })
            t.SetFontSize(f, "RichTextLabel", BodySize);

        foreach (var compact in new[] { false, true })
            foreach (var (kind, outline) in new[]
            {
                (Kind.Normal, new Color(0.08f, 0.14f, 0.28f)),
                (Kind.Primary, new Color(0.12f, 0.28f, 0f)),
                (Kind.Cancel, new Color(0.35f, 0.07f, 0f)),
            })
            {
                var type = Variation(kind, compact);
                if (type != "Button") t.SetTypeVariation(type, "Button");
                t.SetStylebox("normal", type, ButtonBox(kind, 0, compact)); t.SetStylebox("hover", type, ButtonBox(kind, 1, compact));
                t.SetStylebox("pressed", type, ButtonBox(kind, 2, compact)); t.SetStylebox("disabled", type, ButtonBox(kind, 3, compact));
                t.SetStylebox("hover_pressed", type, ButtonBox(kind, 1, compact));
                t.SetColor("font_outline_color", type, outline);
                if (compact) { t.SetFontSize("font_size", type, SmallSize); t.SetConstant("outline_size", type, 7); }
            }
        t.SetStylebox("focus", "Button", FocusRing());
        if (bold is not null) t.SetFont("font", "Button", bold);
        t.SetFontSize("font_size", "Button", ButtonSize);
        foreach (var c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color" }) t.SetColor(c, "Button", Cream);
        t.SetColor("font_disabled_color", "Button", new Color(Cream, 0.5f));
        t.SetConstant("outline_size", "Button", 10);

        t.SetStylebox("panel", "PanelContainer", Frame());
        t.SetStylebox("panel", "TooltipPanel", Nine(Tex(TipArt), 55, 43, 91, 32, 22, 16, 40, 24, Frame()));
        t.SetColor("font_color", "TooltipLabel", Cream);
        t.SetFontSize("font_size", "TooltipLabel", 22);

        var field = Flat(new Color(0, 0, 0, 0.4f), new Color(Muted, 0.5f), 2, 4, 10);
        var fieldFocus = (StyleBoxFlat)field.Duplicate(); fieldFocus.BorderColor = Gold; fieldFocus.SetBorderWidthAll(3);
        t.SetStylebox("normal", "LineEdit", field); t.SetStylebox("focus", "LineEdit", fieldFocus); t.SetStylebox("read_only", "LineEdit", field);
        t.SetColor("font_color", "LineEdit", Cream);
        t.SetColor("font_placeholder_color", "LineEdit", new Color(Cream, 0.55f));
        t.SetColor("caret_color", "LineEdit", Cream);

        if (Tex("res://images/atlases/ui_atlas.sprites/checkbox_ticked.tres", size: 40) is { } on) t.SetIcon("checked", "CheckBox", on);
        if (Tex("res://images/atlases/ui_atlas.sprites/checkbox_unticked.tres", size: 40) is { } off) t.SetIcon("unchecked", "CheckBox", off);
        var empty = new StyleBoxEmpty();
        foreach (var st in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" }) t.SetStylebox(st, "CheckBox", empty);
        t.SetStylebox("focus", "CheckBox", FocusRing());
        t.SetColor("font_color", "CheckBox", Cream); t.SetColor("font_hover_color", "CheckBox", Gold);
        t.SetColor("font_pressed_color", "CheckBox", Cream); t.SetColor("font_hover_pressed_color", "CheckBox", Gold);
        t.SetColor("font_outline_color", "CheckBox", Colors.Transparent);
        t.SetConstant("h_separation", "CheckBox", 12);

        var track = Flat(new Color(0.16f, 0.29f, 0.32f), Colors.Transparent, 0, 4, 0); // the game's scrollbar track colour
        track.ContentMarginTop = track.ContentMarginBottom = 4;
        var filled = (StyleBoxFlat)track.Duplicate(); filled.BgColor = new Color(Gold, 0.85f);
        t.SetStylebox("slider", "HSlider", track); t.SetStylebox("grabber_area", "HSlider", filled); t.SetStylebox("grabber_area_highlight", "HSlider", filled);
        if (Tex("res://images/atlases/ui_atlas.sprites/scrollbar_train_large.tres", size: 26) is { } gem) { t.SetIcon("grabber", "HSlider", gem); t.SetIcon("grabber_highlight", "HSlider", gem); }

        var bar = Flat(new Color(0, 0, 0, 0.3f), Colors.Transparent, 0, 5, 0); bar.ContentMarginLeft = bar.ContentMarginRight = 5;
        var grab = Flat(new Color(Gold, 0.7f), Colors.Transparent, 0, 5, 0);
        var grabHi = (StyleBoxFlat)grab.Duplicate(); grabHi.BgColor = Gold;
        t.SetStylebox("scroll", "VScrollBar", bar); t.SetStylebox("grabber", "VScrollBar", grab);
        t.SetStylebox("grabber_highlight", "VScrollBar", grabHi); t.SetStylebox("grabber_pressed", "VScrollBar", grabHi);

        var line = new StyleBoxLine { Color = new Color(Muted, 0.25f), Thickness = 2 }; // the settings screen's divider
        t.SetStylebox("separator", "HSeparator", line); t.SetConstant("separation", "HSeparator", Gap);
        return t;
    }

    // ---- building blocks

    internal static Label Title(string text) => new() { Text = text, ThemeTypeVariation = "Sts2Title", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
    internal static Label Text(string text, bool small = false) => new() { Text = text, ThemeTypeVariation = small ? "Sts2Small" : "", AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, HorizontalAlignment = HorizontalAlignment.Center };

    /// <summary>A body paragraph that understands the game's [gold], [red], [green] and [blue] tags.</summary>
    internal static RichTextLabel Body(string bbcode) => new()
    {
        BbcodeEnabled = true, FitContent = true, ScrollActive = false, AutowrapMode = TextServer.AutowrapMode.WordSmart,
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, HorizontalAlignment = HorizontalAlignment.Center,
        Text = bbcode.Replace("[gold]", $"[color=#{Gold.ToHtml(false)}]").Replace("[/gold]", "[/color]")
            .Replace("[red]", $"[color=#{Red.ToHtml(false)}]").Replace("[/red]", "[/color]")
            .Replace("[green]", $"[color=#{Green.ToHtml(false)}]").Replace("[/green]", "[/color]")
            .Replace("[blue]", $"[color=#{Blue.ToHtml(false)}]").Replace("[/blue]", "[/color]"),
    };

    /// <summary>The theme type variation for a button of this kind: "", "Sts2Primary", "Sts2Cancel", and "Sts2Compact..." for compact ones.</summary>
    internal static string Variation(Kind kind, bool compact = false) =>
        (compact, kind) switch
        {
            (false, Kind.Normal) => "Button",
            (false, _) => "Sts2" + kind,
            (true, Kind.Normal) => "Sts2Compact",
            (true, _) => "Sts2Compact" + kind,
        };

    /// <summary>A themed button that grows a little on hover and focus and shrinks when pressed, like the game's.
    /// Compact ones are smaller (20 px text, 44 px tall) for list rows and small tools.</summary>
    internal static Button Button(string text, Action onPressed, Kind kind = Kind.Normal, bool compact = false)
    {
        var b = new Button
        {
            Text = text, ThemeTypeVariation = Variation(kind, compact) is "Button" ? "" : Variation(kind, compact),
            CustomMinimumSize = compact ? new Vector2(96, 44) : new Vector2(180, 64), FocusMode = Control.FocusModeEnum.All, MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        b.Pressed += onPressed;
        b.Resized += () => b.PivotOffset = b.Size / 2;
        void To(float scale, double secs) => b.CreateTween().TweenProperty(b, "scale", Vector2.One * scale, secs).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Expo);
        b.MouseEntered += () => To(1.025f, 0.05); b.FocusEntered += () => To(1.025f, 0.05);
        b.MouseExited += () => { if (!b.HasFocus()) To(1f, 0.5); };
        b.FocusExited += () => To(1f, 0.5);
        b.ButtonDown += () => To(0.975f, 0.5); b.ButtonUp += () => To(1.025f, 0.05);
        return b;
    }

    /// <summary>Makes Escape and the controller's back button press this button.</summary>
    internal static void BackOn(Button b)
    {
        var sc = new Shortcut();
        sc.Events.Add(new InputEventKey { Keycode = Key.Escape });
        sc.Events.Add(new InputEventAction { Action = "ui_cancel" });
        b.Shortcut = sc; b.ShortcutInTooltip = false;
    }

    /// <summary>A panel with the frame. Width 0 lets it size to its content.</summary>
    internal static PanelContainer Panel(float width = 0) => new() { CustomMinimumSize = new Vector2(width, 0), Theme = Theme };

    // ---- dialogs, banners, toasts

    /// <summary>
    /// A popup in the middle of the screen over a dimmed backdrop: title, body, any extra content, then a row of
    /// buttons with cancel on the left, like the game's. Escape presses the cancel button. Focus starts on the safe
    /// button (cancel if there is one). With modal false and top true it's a banner near the top that doesn't dim.
    /// </summary>
    internal sealed class Dialog
    {
        readonly CanvasLayer _layer;
        internal readonly VBoxContainer Content = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        internal readonly HBoxContainer Buttons = new() { Alignment = BoxContainer.AlignmentMode.Center };
        internal readonly PanelContainer Frame;
        Button? _safe;

        internal Dialog(Node host, string title, string body, float width = 720, int layer = 100, bool modal = true, bool top = false)
        {
            _layer = new CanvasLayer { Layer = layer, Name = "Sts2UiDialog" };
            var root = new Control { Theme = Theme, MouseFilter = modal ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Ignore };
            root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _layer.AddChild(root);
            if (modal)
            {
                var dim = new ColorRect { Color = Backdrop, MouseFilter = Control.MouseFilterEnum.Stop };
                dim.SetAnchorsPreset(Control.LayoutPreset.FullRect); root.AddChild(dim);
            }
            Frame = new PanelContainer { CustomMinimumSize = new Vector2(width, 0) };
            var box = new VBoxContainer();
            box.AddThemeConstantOverride("separation", Gap);
            Frame.AddChild(box);
            if (!string.IsNullOrEmpty(title)) box.AddChild(Ui.Title(title));
            if (!string.IsNullOrEmpty(body)) box.AddChild(Body(body));
            box.AddChild(Content);
            Buttons.AddThemeConstantOverride("separation", 24);
            box.AddChild(Buttons);

            var place = new CenterContainer();
            place.SetAnchorsPreset(top ? Control.LayoutPreset.TopWide : Control.LayoutPreset.FullRect);
            if (top) place.OffsetTop = 96;
            place.MouseFilter = Control.MouseFilterEnum.Ignore;
            place.AddChild(Frame); root.AddChild(place);
            host.AddChild(_layer);
            _ = FocusLater();
        }

        internal Button Add(string text, Action onPressed, Kind kind = Kind.Normal)
        {
            var b = Button(text, onPressed, kind);
            Buttons.AddChild(b);
            if (kind == Kind.Cancel) { BackOn(b); Buttons.MoveChild(b, 0); _safe = b; }
            else _safe ??= b;
            return b;
        }

        // A new list isn't laid out for a few frames; grabbing focus earlier scrolls to the wrong place.
        async Task FocusLater()
        {
            for (int i = 0; i < 3; i++) await _layer.ToSignal(_layer.GetTree(), SceneTree.SignalName.ProcessFrame);
            if (GodotObject.IsInstanceValid(_safe) && _safe!.IsInsideTree()) _safe.GrabFocus();
        }

        internal bool IsOpen => GodotObject.IsInstanceValid(_layer) && _layer.IsInsideTree();

        internal void Close()
        {
            if (!GodotObject.IsInstanceValid(_layer)) return;
            _layer.GetParent()?.RemoveChild(_layer);
            _layer.QueueFree();
        }
    }

    /// <summary>A short message at the top of the screen that fades after a few seconds. Never takes clicks.</summary>
    internal static void Toast(Node host, string text, double seconds = 5)
    {
        var layer = new CanvasLayer { Layer = 120, Name = "Sts2UiToast" };
        var place = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Theme };
        place.SetAnchorsPreset(Control.LayoutPreset.TopWide); place.OffsetTop = 96;
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(480, 0) };
        var label = Text(text); label.CustomMinimumSize = new Vector2(0, 0); label.MouseFilter = Control.MouseFilterEnum.Ignore;
        label.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter; label.AutowrapMode = TextServer.AutowrapMode.Off;
        panel.AddChild(label); place.AddChild(panel); layer.AddChild(place); host.AddChild(layer);
        var tw = place.CreateTween();
        tw.TweenInterval(seconds); tw.TweenProperty(place, "modulate:a", 0f, 0.6); tw.TweenCallback(Callable.From(layer.QueueFree));
    }
}
