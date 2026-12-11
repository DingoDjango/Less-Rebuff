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

    /// <summary>
    /// The mod's one def, in 1.7/Defs/LessRebuff.xml. It holds nothing: it is there because the game resolves every def
    /// each time it loads them. That is at startup, and again when the player changes language in the options, or uses
    /// dev mode's hot reload: both clear every def and load new ones, these thoughts included, without restarting, and
    /// the game doesn't run startup code (<see cref="StaticConstructorOnStartup"/>) a second time. So this is where the
    /// mod learns of each load, without needing Harmony, and has its limits applied once the load is done.
    /// </summary>
    public class LessRebuffDef : Def
    {
        public override void ResolveReferences()
        {
            base.ResolveReferences();
            RomanceThoughts.QueueOnDefsLoaded();
        }
    }
}
