using Verse;

namespace LessRebuff
{
    /// <summary>
    /// How many of each romance penalty a colonist can have at once. Kept in RimWorld's Config folder, not in saves.
    /// </summary>
    public class LessRebuffSettings : ModSettings
    {
        /// <summary>A limit that follows the game's own value, whatever the game version sets it to.</summary>
        public const int Vanilla = -1;

        /// <summary>The lowest limit the settings page offers.</summary>
        public const int Lowest = 1;

        /// <summary>The highest limit the settings page offers, unless the game's own value is higher.</summary>
        public const int Highest = 10;

        public enum Preset
        {
            /// <summary>Every limit as the game sets it.</summary>
            Vanilla,

            /// <summary>Less Rebuff's original behaviour: mood penalties don't stack, opinion penalties stack as in the game.</summary>
            LessRebuff,

            /// <summary>Neither mood nor opinion penalties stack.</summary>
            LessRebuffOpinion,
        }

        // Indexed like RomanceThoughts.All. The defaults are the LessRebuff preset, so a player updating from the original
        // mod sees no change. A limit equal to the game's own is kept as Vanilla.
        private readonly int[] moodLimits = { 1, 1, 1, 1, 1, 1 };
        private readonly int[] opinionLimits = { Vanilla, Vanilla, Vanilla, Vanilla, Vanilla, Vanilla };

        private const int DefaultMoodLimit = 1;
        private const int DefaultOpinionLimit = Vanilla;

        /// <summary>The mood limit in effect for <see cref="RomanceThoughts.All"/>[i].</summary>
        public int MoodLimit(int i)
        {
            RomanceThoughts.FindDefs();
            return moodLimits[i] == Vanilla ? RomanceThoughts.All[i].vanillaMoodLimit : moodLimits[i];
        }

        /// <summary>The per-person opinion limit in effect for <see cref="RomanceThoughts.All"/>[i].</summary>
        public int OpinionLimit(int i)
        {
            RomanceThoughts.FindDefs();
            return opinionLimits[i] == Vanilla ? RomanceThoughts.All[i].vanillaOpinionLimit : opinionLimits[i];
        }

        public void SetMoodLimit(int i, int limit)
        {
            RomanceThoughts.FindDefs();
            moodLimits[i] = limit == RomanceThoughts.All[i].vanillaMoodLimit ? Vanilla : limit;
        }

        public void SetOpinionLimit(int i, int limit)
        {
            RomanceThoughts.FindDefs();
            opinionLimits[i] = limit == RomanceThoughts.All[i].vanillaOpinionLimit ? Vanilla : limit;
        }

        public void ApplyPreset(Preset preset)
        {
            RomanceThoughts.FindDefs();
            for (int i = 0; i < RomanceThoughts.All.Length; i++)
            {
                RomanceThought t = RomanceThoughts.All[i];
                SetMoodLimit(i, preset == Preset.Vanilla ? t.vanillaMoodLimit : 1);
                SetOpinionLimit(i, preset == Preset.LessRebuffOpinion ? 1 : t.vanillaOpinionLimit);
            }
        }

        /// <summary>The preset whose limits are all in effect now, or null if the settings match none.</summary>
        public Preset? CurrentPreset()
        {
            RomanceThoughts.FindDefs();
            foreach (Preset preset in new[] { Preset.Vanilla, Preset.LessRebuff, Preset.LessRebuffOpinion })
            {
                bool matches = true;
                for (int i = 0; i < RomanceThoughts.All.Length && matches; i++)
                {
                    RomanceThought t = RomanceThoughts.All[i];
                    int mood = preset == Preset.Vanilla ? t.vanillaMoodLimit : 1;
                    int opinion = preset == Preset.LessRebuffOpinion ? 1 : t.vanillaOpinionLimit;
                    matches = (t.moodDef == null || MoodLimit(i) == mood) && (t.opinionDef == null || OpinionLimit(i) == opinion);
                }
                if (matches)
                {
                    return preset;
                }
            }
            return null;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            // Only limits that differ from the defaults are written.
            for (int i = 0; i < RomanceThoughts.All.Length; i++)
            {
                string key = RomanceThoughts.All[i].key;
                Scribe_Values.Look(ref moodLimits[i], "mood_" + key, DefaultMoodLimit);
                Scribe_Values.Look(ref opinionLimits[i], "opinion_" + key, DefaultOpinionLimit);
                if (Scribe.mode == LoadSaveMode.LoadingVars)
                {
                    // A limit of 0 or less, from a hand-edited file, would make the game drop the thought as soon as a
                    // colonist gained it.
                    moodLimits[i] = Sanitized(moodLimits[i]);
                    opinionLimits[i] = Sanitized(opinionLimits[i]);
                }
            }
        }

        private static int Sanitized(int limit) => limit == Vanilla || limit >= Lowest ? limit : Lowest;
    }
}
