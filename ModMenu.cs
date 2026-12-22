// ModMenu.cs, level 4. Optional: copy this file into your mod as it is if your ModMenuPage needs any of it.
// SSMM (Slay the Spire Mod Menu) reads these attributes by name, so your mod doesn't reference SSMM and runs the same
// without it. Keep the namespace and the names.
// Guide: https://github.com/JackOtsig/ssmm/blob/main/docs/MOD-PAGES.md
#nullable enable
namespace ModMenu
{
    /// <summary>Extras for a setting: a public static property of your ModMenuPage class, or a public field or
    /// property of a class named with [SettingsIn].</summary>
    [System.AttributeUsage(System.AttributeTargets.Property | System.AttributeTargets.Field)]
    internal sealed class SettingAttribute : System.Attribute
    {
        /// <summary>How far a [Range] slider moves at a time, counted from its minimum. Without it, 1 for an int and a
        /// hundredth of the range for a float or double.</summary>
        public double Step { get; set; }

        /// <summary>When a change is felt. SSMM tells the player; making it true is your mod's job.</summary>
        public Applies Applies { get; set; }

        /// <summary>In co-op the host's value is used. SSMM tells the player; sending the value is your mod's job.</summary>
        public bool HostDecides { get; set; }

        /// <summary>Level 4. Its choices (an enum, [AllowedValues] or Choices) in a dropdown instead of a button each:
        /// for more than a few. An older SSMM shows the buttons.</summary>
        public bool Dropdown { get; set; }

        /// <summary>nameof a static method in the same class, <c>string? Name()</c>. While it returns text, the setting
        /// can't be changed and the text is shown as the reason.</summary>
        public string? BlockedBy { get; set; }

        /// <summary>For a HashSet&lt;string&gt; (a checklist of the ticked ones) or a string (the one picked): nameof a
        /// static method in the same class that returns what there is to choose from,
        /// <c>IEnumerable&lt;(string Value, string Label, string Group)&gt; Name()</c>. Group is the heading it's under,
        /// with " / " between a heading and one below it, or "".</summary>
        public string? Choices { get; set; }

        /// <summary>For a checklist: nameof a static method in the same class, <c>string? Name(HashSet&lt;string&gt; next)</c>.
        /// When it returns text, the change is refused and the text is shown as the reason.</summary>
        public string? Check { get; set; }
    }

    /// <summary>Level 3. On a public static property of your ModMenuPage class that returns typeof(a class of yours) or
    /// one of your objects: every public field and property in it is a setting. With [JsonIgnore] next to it, your mod
    /// keeps the values and SSMM saves none of them: save them in <c>static void SaveSettings()</c> on the page.</summary>
    [System.AttributeUsage(System.AttributeTargets.Property)]
    internal sealed class SettingsInAttribute : System.Attribute
    {
    }

    /// <summary>Extras for an action: a public static method of your ModMenuPage class with a [DisplayName].</summary>
    [System.AttributeUsage(System.AttributeTargets.Method)]
    internal sealed class ActionAttribute : System.Attribute
    {
        /// <summary>Asked before the action runs, with Run and Cancel. Say what is replaced or lost.</summary>
        public string? Confirm { get; set; }

        /// <summary>nameof a static method on the page, <c>string? Name()</c>. While it returns text, the action can't be
        /// run and the text is shown as the reason.</summary>
        public string? BlockedBy { get; set; }
    }

    /// <summary>SSMM goes by the numbers: don't change them.</summary>
    internal enum Applies
    {
        /// <summary>Straight away.</summary>
        Now = 0,
        /// <summary>From the next run started.</summary>
        NextRun = 1,
        /// <summary>After the game is restarted.</summary>
        Restart = 2,
    }
}
