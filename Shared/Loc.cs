using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.Fonts;

namespace Sts2Loc;

/// <summary>
/// The mods' own text in the player's language. Compiled into every mod (Directory.Build.props
/// adds src/Shared/*.cs), so each assembly has its own internal copy.
///
/// The English text IS the key: <c>L.T("Cancel")</c>, <c>L.F("Sell {0} for {1} gold?", name, price)</c>.
/// Each mod lists its translations in Strings.zhs.cs (a partial of this class). A missing entry
/// just shows the English, so nothing breaks; tools/check-loc.py lists anything untranslated.
///
/// The language is the game's own setting (LocManager.Language, three-letter codes). The game
/// offers "zhs", Simplified Chinese (简体中文), and since game 0.111.1 "zht", Traditional Chinese
/// (繁體中文). Strings.zht.cs is GENERATED from Strings.zhs.cs by tools/gen-zht.py; edit zhs only.
///
/// FONTS. The game's default theme font has no Chinese glyphs; its own labels (MegaLabel,
/// MegaRichTextLabel, its line edits) swap in a Chinese font when they're created. Plain Godot
/// Label/Button/LineEdit/RichTextLabel nodes made by a mod don't, so call <see cref="Font"/> on them.
/// </summary>
internal static partial class L
{
    /// <summary>The game's language code ("eng", "zhs", ...). "eng" if the game hasn't set one up yet.</summary>
    internal static string Lang
    {
        get
        {
            try { return LocManager.Instance?.Language ?? "eng"; }
            catch { return "eng"; }
        }
    }

    internal static bool IsChinese => Lang is "zhs" or "zht";

    /// <summary>The translation of <paramref name="english"/>, or the English itself.</summary>
    internal static string T(string english)
    {
        if (string.IsNullOrEmpty(english)) return english;
        return Lang switch
        {
            "zhs" when Zhs.TryGetValue(english, out var zh) => zh,
            "zht" when Zht.TryGetValue(english, out var tw) => tw,
            _ => english,
        };
    }

    /// <summary>Translate a template with {0}-style slots, then fill them.</summary>
    internal static string F(string englishTemplate, params object?[] args)
    {
        try { return string.Format(T(englishTemplate), args); }
        catch (FormatException) { return string.Format(englishTemplate, args); }
    }

    /// <summary>
    /// Gives a mod-made plain Godot control (and its children) the game's font for the current
    /// language. Does nothing for English and other languages the default font covers.
    /// </summary>
    internal static T Font<T>(T control) where T : Control
    {
        try
        {
            switch (control)
            {
                case RichTextLabel:
                    control.ApplyLocaleFontSubstitution(FontType.Regular, "normal_font");
                    control.ApplyLocaleFontSubstitution(FontType.Bold, "bold_font");
                    control.ApplyLocaleFontSubstitution(FontType.Italic, "italics_font");
                    break;
                case Label or Button or LineEdit or TextEdit:
                    control.ApplyLocaleFontSubstitution(FontType.Regular, "font");
                    break;
            }
            foreach (var child in control.GetChildren())
                if (child is Control c) Font(c);
        }
        catch { /* cosmetic */ }
        return control;
    }
}
