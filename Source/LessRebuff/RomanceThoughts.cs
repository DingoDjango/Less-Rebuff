using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace LessRebuff
{
    /// <summary>
    /// One romance event and the two thoughts a colonist gets from it: a mood penalty, and an opinion penalty about the
    /// other pawn.
    /// </summary>
    public sealed class RomanceThought
    {
        /// <summary>Names the event in the settings file and in its translation keys (LessRebuff_Event_{key}).</summary>
        public readonly string key;

        public readonly string moodDefName;
        public readonly string opinionDefName;

        // The next four are set by RomanceThoughts.FindDefs on each load; other code can only read them.

        /// <summary>The mood thought, found once the game has loaded its defs; null if the game has none.</summary>
        public ThoughtDef MoodDef { get; internal set; }

        /// <summary>The opinion thought, found once the game has loaded its defs; null if the game has none.</summary>
        public ThoughtDef OpinionDef { get; internal set; }

        /// <summary>
        /// The mood thought's <see cref="ThoughtDef.stackLimit"/> as the game loaded it, with any change other mods made
        /// as the game started, before this mod changed it.
        /// </summary>
        public int VanillaMoodLimit { get; internal set; }

        /// <summary>
        /// The opinion thought's <see cref="ThoughtDef.stackLimitForSameOtherPawn"/> as the game loaded it, with any change
        /// other mods made as the game started, before this mod changed it.
        /// </summary>
        public int VanillaOpinionLimit { get; internal set; }

        public RomanceThought(string key, string moodDefName, string opinionDefName)
        {
            this.key = key;
            this.moodDefName = moodDefName;
            this.opinionDefName = opinionDefName;
        }
    }

    /// <summary>
    /// The romance events this mod changes, and how it changes them.
    /// </summary>
    /// <remarks>
    /// A mood thought's <see cref="ThoughtDef.stackLimit"/> caps how many of it a colonist can have at once, from anyone.
    /// An opinion thought's <see cref="ThoughtDef.stackLimitForSameOtherPawn"/> caps how many of it a colonist can have
    /// about one pawn, which is all that pawn's opinion counts. Its <see cref="ThoughtDef.stackLimit"/> (300) counts
    /// across everyone, so it is left alone: lowering it would make a colonist forget one pawn's penalty when another
    /// pawn gave the same one. The game reads both limits each time a colonist gains the thought, so a change applies at
    /// once, in a game in progress too.
    /// </remarks>
    public static class RomanceThoughts
    {
        /// <summary>The events, in the order of the settings page; a limit's index in the settings is its index here.</summary>
        public static readonly IReadOnlyList<RomanceThought> All = new[]
        {
            new RomanceThought("Rebuffed", "RebuffedMyRomanceAttemptMood", "RebuffedMyRomanceAttempt"),
            new RomanceThought("HadToRebuff", "FailedRomanceAttemptOnMeLowOpinionMood", "FailedRomanceAttemptOnMe"),
            new RomanceThought("BrokeUp", "BrokeUpWithMeMood", "BrokeUpWithMe"),
            new RomanceThought("CheatedOn", "CheatedOnMeMood", "CheatedOnMe"),
            new RomanceThought("Divorced", "DivorcedMeMood", "DivorcedMe"),
            new RomanceThought("ProposalRejected", "RejectedMyProposalMood", "RejectedMyProposal")
        };

        private static bool defsFound;

        // Set each time the game resolves its defs, cleared once the mod has applied its limits to them.
        private static bool applyPending;

        /// <summary>
        /// Finds the thoughts and records their limits as they are, before this mod changes them. Does nothing
        /// until the game has finished loading its defs, so a call made earlier can't leave the mod without them; then
        /// runs once per load (see <see cref="OnDefsLoaded"/>).
        /// </summary>
        public static void FindDefs()
        {
            if (defsFound || !PlayDataLoader.Loaded)
            {
                return;
            }
            defsFound = true;
            foreach (RomanceThought t in All)
            {
                t.MoodDef = DefDatabase<ThoughtDef>.GetNamedSilentFail(t.moodDefName);
                t.OpinionDef = DefDatabase<ThoughtDef>.GetNamedSilentFail(t.opinionDefName);
                if (t.MoodDef != null)
                {
                    t.VanillaMoodLimit = t.MoodDef.stackLimit;
                }
                else
                {
                    Log.Warning("[Less Rebuff] The game has no thought " + t.moodDefName + ", so its mood setting does nothing.");
                }
                if (t.OpinionDef != null)
                {
                    t.VanillaOpinionLimit = t.OpinionDef.stackLimitForSameOtherPawn;
                }
                else
                {
                    Log.Warning("[Less Rebuff] The game has no thought " + t.opinionDefName + ", so its opinion setting does nothing.");
                }
            }
        }

        /// <summary>
        /// Called by <see cref="LessRebuffDef"/> each time the game resolves its defs, while it loads them: at startup,
        /// and on a change of language or a hot reload, which replace every thought. Has <see cref="OnDefsLoaded"/> run
        /// once the load, and what other mods do right after it, are done.
        /// </summary>
        internal static void QueueOnDefsLoaded()
        {
            applyPending = true;
            // When a load ends, the game runs the callbacks queued with ExecuteWhenFinished in one pass, and a callback
            // queued during the pass joins its end. The game runs every mod's startup code in that pass, and anything that
            // code defers this way runs later in it. Queued from the pass after the startup code, as the second callback
            // here is, a long event runs once the pass is done, and after any long event that code queued. Until then the
            // game is paused, and with no text, the event shows nothing.
            LongEventHandler.ExecuteWhenFinished(() => LongEventHandler.ExecuteWhenFinished(() =>
                LongEventHandler.QueueLongEvent(OnDefsLoaded, null, false, null, showExtraUIInfo: false, forceHideUI: true)));
        }

        /// <summary>
        /// Run after each load (see <see cref="QueueOnDefsLoaded"/>). Finds the thoughts the game loaded, records their
        /// limits, other mods' changes included, and gives them the settings' limits.
        /// </summary>
        internal static void OnDefsLoaded()
        {
            // Two loads in a row, such as a change of language that startup code asks for, queue two of these, which both
            // run after the second load. Only the first does anything: the second would record the mod's own limits as
            // the game's.
            if (!applyPending)
            {
                return;
            }
            applyPending = false;
            defsFound = false;
            if (LessRebuffMod.Settings == null)
            {
                Log.Error("[Less Rebuff] The mod's settings weren't loaded, so the game's own limits are left as they are.");
                return;
            }
            Apply(LessRebuffMod.Settings);
        }

        /// <summary>Sets every thought's limit from the settings.</summary>
        public static void Apply(LessRebuffSettings settings)
        {
            ArgumentNullException.ThrowIfNull(settings);
            FindDefs();
            for (int i = 0; i < All.Count; i++)
            {
                RomanceThought t = All[i];
                if (t.MoodDef != null)
                {
                    t.MoodDef.stackLimit = settings.MoodLimit(i);
                }
                if (t.OpinionDef != null)
                {
                    t.OpinionDef.stackLimitForSameOtherPawn = settings.OpinionLimit(i);
                }
            }
        }
    }
}
