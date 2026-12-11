using UnityEngine;
using Verse;

namespace LessRebuff
{
    public class LessRebuffMod : Mod
    {
        /// <summary>The settings, loaded when the game creates the mod, before it loads its defs.</summary>
        public static LessRebuffSettings Settings { get; private set; }

        public LessRebuffMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<LessRebuffSettings>();
        }

        public override string SettingsCategory() => "Less Rebuff";

        public override void DoSettingsWindowContents(Rect inRect) => SettingsWindow.Draw(inRect, Settings);

        /// <summary>Called when the settings window closes.</summary>
        public override void WriteSettings()
        {
            base.WriteSettings();
            RomanceThoughts.Apply(Settings);
        }
    }

    /// <summary>Applies the settings once the game has loaded its defs.</summary>
    [StaticConstructorOnStartup]
    internal static class LessRebuffStartup
    {
        static LessRebuffStartup()
        {
            RomanceThoughts.Apply(LessRebuffMod.Settings);
        }
    }
}
