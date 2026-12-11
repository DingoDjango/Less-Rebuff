using System;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace LessRebuff
{
    /// <summary>
    /// The settings page (Options > Mod settings > Less Rebuff): preset buttons, then a table with one row per romance
    /// event and its mood and opinion limits. A change applies to the game at once.
    /// </summary>
    public static class SettingsWindow
    {
        private const float RowHeight = 30f;
        private const float ButtonSize = 24f;
        private const float NumberWidth = 40f;
        private const float EventColumnShare = 0.44f;

        /// <summary>Draws the page in <paramref name="inRect"/>.</summary>
        /// <returns>The height the page used, which the in-game tests compare with the window's.</returns>
        public static float Draw(Rect inRect, LessRebuffSettings settings)
        {
            RomanceThoughts.FindDefs();
            bool changed = false;
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(inRect);

            listing.Label("LessRebuff_Intro".Translate());
            listing.Gap(6f);

            Rect presetRow = listing.GetRect(32f);
            LessRebuffSettings.Preset[] presets = { LessRebuffSettings.Preset.Vanilla, LessRebuffSettings.Preset.LessRebuff, LessRebuffSettings.Preset.LessRebuffOpinion };
            const float gap = 10f;
            float buttonWidth = (presetRow.width - gap * (presets.Length - 1)) / presets.Length;
            for (int p = 0; p < presets.Length; p++)
            {
                Rect button = new Rect(presetRow.x + p * (buttonWidth + gap), presetRow.y, buttonWidth, presetRow.height);
                string key = PresetKey(presets[p]);
                if (Widgets.ButtonText(button, key.Translate()))
                {
                    settings.ApplyPreset(presets[p]);
                    changed = true;
                }
                TooltipHandler.TipRegion(button, (key + "_Desc").Translate());
            }
            LessRebuffSettings.Preset? current = settings.CurrentPreset();
            listing.Gap(4f);
            listing.Label("LessRebuff_Current".Translate(current.HasValue ? PresetKey(current.Value).Translate() : "LessRebuff_Custom".Translate()));
            listing.GapLine();

            Rect header = listing.GetRect(RowHeight);
            Columns(header, out Rect eventColumn, out Rect moodColumn, out Rect opinionColumn);
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(eventColumn, "LessRebuff_ColumnEvent".Translate());
            Widgets.Label(moodColumn, "LessRebuff_ColumnMood".Translate());
            Widgets.Label(opinionColumn, "LessRebuff_ColumnOpinion".Translate());
            Text.Anchor = TextAnchor.UpperLeft;
            TooltipHandler.TipRegion(moodColumn, "LessRebuff_ColumnMood_Desc".Translate());
            TooltipHandler.TipRegion(opinionColumn, "LessRebuff_ColumnOpinion_Desc".Translate());

            for (int i = 0; i < RomanceThoughts.All.Length; i++)
            {
                RomanceThought t = RomanceThoughts.All[i];
                Rect row = listing.GetRect(RowHeight);
                Widgets.DrawHighlightIfMouseover(row);
                Columns(row, out eventColumn, out moodColumn, out opinionColumn);
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(eventColumn, ("LessRebuff_Event_" + t.key).Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                TooltipHandler.TipRegion(eventColumn, EventTip(t));
                if (LimitCell(moodColumn, t.moodDef != null, settings.MoodLimit(i), t.vanillaMoodLimit, out int mood))
                {
                    settings.SetMoodLimit(i, mood);
                    changed = true;
                }
                if (LimitCell(opinionColumn, t.opinionDef != null, settings.OpinionLimit(i), t.vanillaOpinionLimit, out int opinion))
                {
                    settings.SetOpinionLimit(i, opinion);
                    changed = true;
                }
            }

            listing.GapLine();
            GUI.color = Color.gray;
            listing.Label("LessRebuff_Footnote".Translate());
            GUI.color = Color.white;

            float used = listing.CurHeight;
            listing.End();
            if (changed)
            {
                RomanceThoughts.Apply(settings);
            }
            return used;
        }

        private static string PresetKey(LessRebuffSettings.Preset preset) => "LessRebuff_Preset_" + preset;

        private static void Columns(Rect row, out Rect eventColumn, out Rect moodColumn, out Rect opinionColumn)
        {
            float eventWidth = row.width * EventColumnShare;
            float limitWidth = (row.width - eventWidth) / 2f;
            eventColumn = new Rect(row.x + 4f, row.y, eventWidth - 8f, row.height);
            moodColumn = new Rect(row.x + eventWidth, row.y, limitWidth, row.height);
            opinionColumn = new Rect(moodColumn.xMax, row.y, limitWidth, row.height);
        }

        /// <summary>Draws one limit as "[-] 3 [+] (vanilla 5)".</summary>
        /// <returns>Whether a button changed the limit, which is then in <paramref name="newLimit"/>.</returns>
        private static bool LimitCell(Rect cell, bool available, int limit, int vanilla, out int newLimit)
        {
            newLimit = limit;
            if (!available)
            {
                GUI.color = Color.gray;
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(cell, "LessRebuff_NotInGame".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                return false;
            }

            // Another mod may have set the game's own limit to none (below 1).
            bool noLimit = limit < LessRebuffSettings.Lowest;
            int highest = Math.Max(LessRebuffSettings.Highest, vanilla);
            float buttonY = cell.y + (cell.height - ButtonSize) / 2f;
            Rect minus = new Rect(cell.x, buttonY, ButtonSize, ButtonSize);
            Rect number = new Rect(minus.xMax, cell.y, NumberWidth, cell.height);
            Rect plus = new Rect(number.xMax, buttonY, ButtonSize, ButtonSize);
            Rect vanillaLabel = new Rect(plus.xMax + 8f, cell.y, Math.Max(0f, cell.xMax - plus.xMax - 8f), cell.height);

            if (Widgets.ButtonText(minus, "-", active: noLimit || limit > LessRebuffSettings.Lowest))
            {
                newLimit = noLimit ? highest : limit - 1;
            }
            if (Widgets.ButtonText(plus, "+", active: !noLimit && limit < highest))
            {
                newLimit = limit + 1;
            }

            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(number, noLimit ? "LessRebuff_NoLimit".Translate().ToString() : limit.ToString());
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = Color.gray;
            string vanillaText = vanilla < LessRebuffSettings.Lowest ? "LessRebuff_NoLimit".Translate().ToString() : vanilla.ToString();
            Widgets.Label(vanillaLabel, "LessRebuff_Vanilla".Translate(vanillaText));
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            return newLimit != limit;
        }

        /// <summary>The event's description, then its two thoughts as the game defines them.</summary>
        private static string EventTip(RomanceThought t)
        {
            StringBuilder tip = new StringBuilder(("LessRebuff_Event_" + t.key + "_Desc").Translate());
            if (t.moodDef != null && !t.moodDef.stages.NullOrEmpty())
            {
                ThoughtStage stage = t.moodDef.stages[0];
                tip.Append("\n\n").Append("LessRebuff_MoodTip".Translate(StageLabel(stage), stage.baseMoodEffect.ToString("0.#"), t.moodDef.durationDays.ToString("0.#")));
            }
            if (t.opinionDef != null && !t.opinionDef.stages.NullOrEmpty())
            {
                ThoughtStage stage = t.opinionDef.stages[0];
                tip.Append("\n").Append("LessRebuff_OpinionTip".Translate(StageLabel(stage), stage.baseOpinionOffset.ToString("0.#"), t.opinionDef.durationDays.ToString("0.#")));
            }
            return tip.ToString();
        }

        /// <summary>The thought's label, such as "rebuffed by ...", with "..." for the other pawn.</summary>
        private static string StageLabel(ThoughtStage stage) => (stage.label ?? "").Replace("{0}", "...");
    }
}
