using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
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

        /// <summary>
        /// Whether every limit and "(vanilla ...)" label fitted its space in the last <see cref="Draw"/>. A label that
        /// doesn't fit, as a long translation might not, is cut short with "...". The in-game tests check this.
        /// </summary>
        public static bool LastDrawFitted { get; private set; }

        /// <summary>A limit as the page shows it: the number, or "no limit" for a negative limit.</summary>
        public static string LimitText(int limit) => limit < 0 ? "LessRebuff_NoLimit".Translate().ToString() : limit.ToString();

        /// <summary>
        /// Draws the page in <paramref name="inRect"/>, then puts back the caller's text alignment, colour and font.
        /// </summary>
        /// <returns>The height the page used, which the in-game tests compare with the window's.</returns>
        public static float Draw(Rect inRect, LessRebuffSettings settings)
        {
            // The page draws from the game's defaults, and it and the game's widgets set the text alignment, colour and
            // font as they go. The caller's are put back after, also if anything throws: the game's window catches the
            // exception, but would leave them for everything it draws next.
            TextAnchor anchor = Text.Anchor;
            Color color = GUI.color;
            GameFont font = Text.Font;
            try
            {
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                Text.Font = GameFont.Small;
                return DrawPage(inRect, settings);
            }
            finally
            {
                Text.Anchor = anchor;
                GUI.color = color;
                Text.Font = font;
            }
        }

        private static float DrawPage(Rect inRect, LessRebuffSettings settings)
        {
            RomanceThoughts.FindDefs();
            LastDrawFitted = true;
            bool changed = false;
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(inRect);

            listing.Label("LessRebuff_Intro".Translate());
            listing.Gap(6f);

            // The game draws the page several times a frame, so tooltips are built only for the cell under the mouse, as
            // TooltipHandler.TipRegionByKey does: building all of them each time was most of the page's work.
            Rect presetRow = listing.GetRect(32f);
            IReadOnlyList<LessRebuffSettings.Preset> presets = LessRebuffSettings.AllPresets;
            const float gap = 10f;
            float buttonWidth = (presetRow.width - gap * (presets.Count - 1)) / presets.Count;
            for (int p = 0; p < presets.Count; p++)
            {
                Rect button = new Rect(presetRow.x + p * (buttonWidth + gap), presetRow.y, buttonWidth, presetRow.height);
                string key = PresetKey(presets[p]);
                if (Widgets.ButtonText(button, key.Translate()))
                {
                    settings.ApplyPreset(presets[p]);
                    changed = true;
                }
                TooltipHandler.TipRegionByKey(button, key + "_Desc");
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
            TooltipHandler.TipRegionByKey(moodColumn, "LessRebuff_ColumnMood_Desc");
            TooltipHandler.TipRegionByKey(opinionColumn, "LessRebuff_ColumnOpinion_Desc");

            // Room for the widest limit text, which is "no limit" in English.
            float numberWidth = Math.Max(NumberWidth, Text.CalcSize(LimitText(-1)).x + 8f);

            for (int i = 0; i < RomanceThoughts.All.Length; i++)
            {
                RomanceThought t = RomanceThoughts.All[i];
                Rect row = listing.GetRect(RowHeight);
                Widgets.DrawHighlightIfMouseover(row);
                Columns(row, out eventColumn, out moodColumn, out opinionColumn);
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(eventColumn, ("LessRebuff_Event_" + t.key).Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                if (Mouse.IsOver(eventColumn) || DebugViewSettings.drawTooltipEdges)
                {
                    TooltipHandler.TipRegion(eventColumn, EventTip(t));
                }
                if (LimitCell(moodColumn, numberWidth, t.moodDef != null, settings.MoodLimit(i), t.vanillaMoodLimit, out int mood))
                {
                    settings.SetMoodLimit(i, mood);
                    changed = true;
                }
                if (LimitCell(opinionColumn, numberWidth, t.opinionDef != null, settings.OpinionLimit(i), t.vanillaOpinionLimit, out int opinion))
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
        private static bool LimitCell(Rect cell, float numberWidth, bool available, int limit, int vanilla, out int newLimit)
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

            float buttonY = cell.y + (cell.height - ButtonSize) / 2f;
            Rect minus = new Rect(cell.x, buttonY, ButtonSize, ButtonSize);
            Rect number = new Rect(minus.xMax, cell.y, numberWidth, cell.height);
            Rect plus = new Rect(number.xMax, buttonY, ButtonSize, ButtonSize);
            Rect vanillaLabel = new Rect(plus.xMax + 8f, cell.y, Math.Max(0f, cell.xMax - plus.xMax - 8f), cell.height);

            // The game's own limit may be below 1, set by another mod; StepLimit says where the page offers it.
            int down = LessRebuffSettings.StepLimit(limit, vanilla, -1);
            int up = LessRebuffSettings.StepLimit(limit, vanilla, 1);
            if (StepButton(minus, "-", down != limit))
            {
                newLimit = down;
            }
            if (StepButton(plus, "+", up != limit))
            {
                newLimit = up;
            }

            Text.Anchor = TextAnchor.MiddleCenter;
            FittedLabel(number, LimitText(limit));
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = Color.gray;
            FittedLabel(vanillaLabel, "LessRebuff_Vanilla".Translate(LimitText(vanilla)));
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            return newLimit != limit;
        }

        /// <summary>A one-line label, cut short with "..." (the whole text in a tooltip) if it is too wide.</summary>
        /// <summary>
        /// A [-] or [+] button, which is inactive where it can't change the limit. The game's own button, given
        /// active: false, only ignores the click: it still looks, lights up and sounds like an active one. So an inactive
        /// one is drawn here instead, dimmed with the colour of the game's disabled checkboxes, without any response to
        /// the mouse.
        /// </summary>
        private static bool StepButton(Rect rect, string label, bool active)
        {
            if (active)
            {
                return Widgets.ButtonText(rect, label);
            }
            Color color = GUI.color;
            TextAnchor anchor = Text.Anchor;
            GUI.color = Widgets.InactiveColor;
            Widgets.DrawAtlas(rect, Widgets.ButtonBGAtlas);
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(rect, label);
            Text.Anchor = anchor;
            GUI.color = color;
            return false;
        }

        private static void FittedLabel(Rect rect, string text)
        {
            if (Text.CalcSize(text).x <= rect.width)
            {
                Widgets.Label(rect, text);
                return;
            }
            LastDrawFitted = false;
            Widgets.Label(rect, text.Truncate(rect.width));
            TooltipHandler.TipRegion(rect, text);
        }

        /// <summary>
        /// An event's tooltip: its description, a blank line, then its mood and opinion thoughts as the game defines them.
        /// A thought that is missing, or whose first stage is, gets no line.
        /// </summary>
        public static string EventTip(RomanceThought t)
        {
            StringBuilder tip = new StringBuilder(("LessRebuff_Event_" + t.key + "_Desc").Translate());
            string separator = "\n\n";
            ThoughtStage mood = FirstStage(t.moodDef);
            if (mood != null)
            {
                tip.Append(separator).Append("LessRebuff_MoodTip".Translate(StageLabel(mood.label), mood.baseMoodEffect.ToString("0.#"), t.moodDef.durationDays.ToString("0.#")));
                separator = "\n";
            }
            ThoughtStage opinion = FirstStage(t.opinionDef);
            if (opinion != null)
            {
                // The Social tab shows a stage's labelSocial when it has one.
                tip.Append(separator).Append("LessRebuff_OpinionTip".Translate(StageLabel(opinion.labelSocial ?? opinion.label), opinion.baseOpinionOffset.ToString("0.#"), t.opinionDef.durationDays.ToString("0.#")));
            }
            return tip.ToString();
        }

        /// <summary>
        /// The stage colonists get: a memory thought's first, unless code forces another. Null if the thought is missing or
        /// its first stage is null, which the game allows (a colonist with such a thought gets no effect from it).
        /// </summary>
        private static ThoughtStage FirstStage(ThoughtDef def) => def == null || def.stages.NullOrEmpty() ? null : def.stages[0];

        // A label's placeholders for the people involved: {0} in a label, named ones such as {OTHERPAWN_labelShort} in a labelSocial.
        private static readonly Regex Placeholder = new Regex(@"\{[^{}]*\}");

        /// <summary>A thought's label, such as "rebuffed by ...", with "..." for each person.</summary>
        private static string StageLabel(string label) => Placeholder.Replace(label ?? "", "...");
    }
}
