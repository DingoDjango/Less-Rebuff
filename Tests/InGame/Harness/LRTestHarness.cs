using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LessRebuff;
using RimWorld;
using UnityEngine;
using Verse;

namespace LRTest
{
    /// <summary>
    /// In-game tests for Less Rebuff. Inert unless the game is started with -lrtest=main, reload or language.
    /// main starts with no settings file and leaves one for reload, which checks that the game applied it at startup.
    /// language checks the same after a change of language, which makes the game load all its defs again (see
    /// <see cref="LRLanguageSwitch"/>).
    /// Each check is logged as "[LRTEST] PASS ..." or, as a warning, "[LRTEST] FAIL ...", then one "[LRTEST] RESULT"
    /// line, and the game quits. Started with -Headless, the game draws no UI, so main skips the settings window checks.
    /// </summary>
    public class LRTestComponent : GameComponent
    {
        private const string P = "[LRTEST] ";

        // The game's own limits in RimWorld 1.7, indexed like RomanceThoughts.All.
        private static readonly int[] VanillaMood = { 5, 5, 2, 2, 2, 5 };
        private static readonly int[] VanillaOpinion = { 5, 5, 1, 1, 1, 1 };
        // The thoughts the tests pick out, by their index in RomanceThoughts.All; StartupChecks checks they still match.
        internal const int Rebuffed = 0, HadToRebuff = 1, BrokeUp = 2, Divorced = 4;

        // Dialog_ModSettings: a 900 x 700 window with an 18 margin gives the mod 864 x 584 below its title.
        private static readonly Rect SettingsRect = new Rect(0f, 40f, 864f, 584f);

        private readonly string scenario;
        private readonly bool active;
        private readonly bool headless;
        private int step, frames;
        private int checks, failures, errorsBefore;
        private Dialog_ModSettings dialog;
        private bool drawPending;
        private float drawnHeight = -1f;
        private string drawException;
        private bool drawFitted, belowOneShown, belowOneFitted;
        private string nullStageDraw = "not drawn";
        private long tipsAwayBytes = -1, sixTipsBytes = -1;
        private int tipsShown = -1;
        private string tipsDetail = "not drawn";
        private bool stateKept;
        private string shotPath, longShotPath;
        private string[] shotKeys, shotOriginals;
        private float longHeight = -1f, longBaseHeight = -2f;
        private bool longShortened, longRestored;
        private int longTips = -1, longTexts = -1;
        private string longDetail = "not drawn";
        private string stateDetail = "not drawn";
        private bool longNumberFits;
        private string longNumberDetail = "not drawn";
        private Pawn a, b, c, d;

        private static LessRebuffSettings Settings => LessRebuffMod.Settings;

        public LRTestComponent(Game game)
        {
            active = GenCommandLine.TryGetCommandLineArg("lrtest", out scenario) && (scenario == "main" || scenario == "reload" || scenario == "language");
            headless = GenCommandLine.CommandLineArgPassed("headless");
        }

        public override void GameComponentUpdate()
        {
            if (!active)
            {
                return;
            }
            try
            {
                switch (step)
                {
                    case 0:
                        if (Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null || LongEventHandler.ShouldWaitForEvent)
                        {
                            return;
                        }
                        GenCommandLine.TryGetCommandLineArg("lrtestrun", out string run);
                        Log.Message(P + "start scenario=" + scenario + " run=" + run + (headless ? " headless" : ""));
                        // Errors from here on are the tests'. run.sh checks the whole log, startup included.
                        errorsBefore = ErrorCount();
                        StartupChecks();
                        MakePawns();
                        if (scenario == "main")
                        {
                            MainChecks();
                            step = 1;
                            if (headless)
                            {
                                Log.Message(P + "SKIP the settings window checks: a headless game draws no UI");
                                PersistenceChecks();
                                step = 9;
                            }
                        }
                        else
                        {
                            if (scenario == "language")
                            {
                                LanguageChecks();
                            }
                            ReloadChecks();
                            step = 9;
                        }
                        return;
                    case 1:
                        // The default settings, so the screenshot below shows the same page each run. With them, no mood
                        // row's [-] can lower its limit of 1, while its [+] can raise it.
                        Settings.ApplyPreset(LessRebuffSettings.Preset.LessRebuff);
                        RomanceThoughts.Apply(Settings);
                        dialog = new Dialog_ModSettings(LoadedModManager.GetMod<LessRebuffMod>());
                        Find.WindowStack.Add(dialog);
                        frames = 0;
                        step = 2;
                        return;
                    case 2:
                        // A screenshot of the window for a person to look at, such as how buttons that can't change a
                        // limit look, which no check here can see. run.sh asks for it with -lrtestshots=<folder>.
                        // A second one shows it with the texts made too long, as in LongTextChecks, for a few frames.
                        if (++frames == 20 && GenCommandLine.TryGetCommandLineArg("lrtestshots", out string shots))
                        {
                            shotPath = Path.Combine(shots, "settings-window.png");
                            longShotPath = Path.Combine(shots, "settings-window-long-texts.png");
                            ScreenCapture.CaptureScreenshot(shotPath);
                            Log.Message(P + "screenshot of the settings window: " + shotPath);
                        }
                        else if (frames == 22 && longShotPath != null)
                        {
                            shotKeys = LongTextKeys().Append(NoLimitKey).ToArray();
                            shotOriginals = MakeTextsLong(shotKeys);
                        }
                        else if (frames == 24 && longShotPath != null)
                        {
                            ScreenCapture.CaptureScreenshot(longShotPath);
                            Log.Message(P + "screenshot of the settings window with texts too long for their space: " + longShotPath);
                        }
                        else if (frames == 26 && shotKeys != null)
                        {
                            RestoreTexts(shotKeys, shotOriginals);
                        }
                        if (frames < 30)
                        {
                            return;
                        }
                        Check(Find.WindowStack.IsOpen(dialog), "the settings window opened and stayed open for 30 frames");
                        if (shotKeys != null)
                        {
                            Check(shotKeys.Select((k, i) => k.Translate() == shotOriginals[i]).All(x => x),
                                "after the second screenshot, the page's texts are the language's own again");
                        }
                        dialog.Close(doCloseSound: false);
                        drawPending = true;
                        step = 3;
                        return;
                    case 3:
                        if (drawPending)
                        {
                            return;
                        }
                        if (shotPath != null)
                        {
                            Check(File.Exists(shotPath) && File.Exists(longShotPath), "both screenshots of the settings window were saved", shotPath + ", " + longShotPath);
                        }
                        Check(drawException == null, "the settings page draws without an exception", drawException);
                        Check(drawnHeight > 0f && drawnHeight <= SettingsRect.height, "the settings page fits the settings window",
                            "used " + drawnHeight + " of " + SettingsRect.height);
                        Check(drawFitted, "every one-line text on the settings page fits its space: preset names, column headers, event names and limits");
                        Check(belowOneShown && belowOneFitted, "with game limits below 1, the page shows \"" + SettingsWindow.LimitText(-1) + "\" and 0, and they fit",
                            "shown " + belowOneShown + ", fitted " + belowOneFitted);
                        Check(nullStageDraw == "drawn", "with a null first stage, the settings page still draws", nullStageDraw);
                        Check(tipsAwayBytes >= 0 && tipsAwayBytes < sixTipsBytes,
                            "with the mouse off the page, drawing it builds no tooltips: it allocates less than the six event tooltips do",
                            "drawing allocated " + tipsAwayBytes + " bytes, the six tooltips " + sixTipsBytes);
                        Check(longBaseHeight > 0f && longHeight == longBaseHeight && longShortened,
                            "with texts too long for their space, as a translation might have, the page keeps its height and shortens them",
                            "height " + longHeight + " (" + longBaseHeight + " as usual), shortened " + longShortened);
                        Check(longTips == longTexts, "each of the " + longTexts + " shortened texts has a tooltip that starts with its full text", longDetail);
                        Check(longRestored, "after that, the page's texts are the language's own again");
                        Check(longNumberFits, "with \"no limit\" far too long, the [-] and [+] buttons and the number between them stay within their column", longNumberDetail);
                        Check(stateKept, "drawn with another text alignment, color and font, and word wrap off, the page looks the same and puts all four back", stateDetail);
                        Check(tipsShown == RomanceThoughts.All.Count + 1, "the page still offers each event's tooltip, with its text, and the first preset's", tipsDetail);
                        RomanceThought first = RomanceThoughts.All[Rebuffed];
                        Check(first.VanillaMoodLimit == VanillaMood[Rebuffed] && first.VanillaOpinionLimit == VanillaOpinion[Rebuffed]
                            && first.MoodDef.stackLimit == Settings.MoodLimit(Rebuffed) && first.OpinionDef.stackLimitForSameOtherPawn == Settings.OpinionLimit(Rebuffed)
                            && first.MoodDef.stages[0] != null,
                            "after that, the real game limits and stages are back and the game still has the settings' limits");
                        PersistenceChecks();
                        step = 9;
                        return;
                    case 9:
                        Finish(null);
                        return;
                    case 10:
                        if (++frames == 30)
                        {
                            Root.Shutdown();
                        }
                        return;
                }
            }
            catch (Exception e)
            {
                Finish("exception: " + e);
            }
        }

        public override void GameComponentOnGUI()
        {
            if (!active || !drawPending || Event.current.type != EventType.Repaint)
            {
                return;
            }
            try
            {
                drawnHeight = SettingsWindow.Draw(SettingsRect, Settings);
                drawFitted = SettingsWindow.LastDrawFitted;

                // Again, with game limits below 1 on the first row, as another mod might set them: none for mood, 0 for
                // opinion. Nothing is clicked, so the page doesn't apply them to the game. Everything is put back after.
                RomanceThought t = RomanceThoughts.All[Rebuffed];
                int mood = Settings.MoodLimit(Rebuffed), opinion = Settings.OpinionLimit(Rebuffed);
                int vanillaMood = t.VanillaMoodLimit, vanillaOpinion = t.VanillaOpinionLimit;
                try
                {
                    t.VanillaMoodLimit = -1;
                    t.VanillaOpinionLimit = 0;
                    Settings.SetMoodLimit(Rebuffed, -1);
                    Settings.SetOpinionLimit(Rebuffed, 0);
                    belowOneShown = Settings.MoodLimit(Rebuffed) == -1 && Settings.OpinionLimit(Rebuffed) == 0;
                    SettingsWindow.Draw(SettingsRect, Settings);
                    belowOneFitted = SettingsWindow.LastDrawFitted;
                }
                finally
                {
                    t.VanillaMoodLimit = vanillaMood;
                    t.VanillaOpinionLimit = vanillaOpinion;
                    Settings.SetMoodLimit(Rebuffed, mood);
                    Settings.SetOpinionLimit(Rebuffed, opinion);
                }

                // And with a null first stage, which the game allows: the whole page must still draw.
                ThoughtStage moodStage = t.MoodDef.stages[0];
                try
                {
                    t.MoodDef.stages[0] = null;
                    SettingsWindow.Draw(SettingsRect, Settings);
                    nullStageDraw = "drawn";
                }
                catch (Exception e)
                {
                    nullStageDraw = "threw " + e.GetType().Name + ": " + e.Message;
                }
                finally
                {
                    t.MoodDef.stages[0] = moodStage;
                }

                TooltipChecks();
                GuiStateChecks();
                LongTextChecks();
            }
            catch (Exception e)
            {
                drawException = e.ToString();
            }
            drawPending = false;
        }

        // Tooltips are built only for the cell under the mouse. First with the mouse off the page: drawing it must allocate
        // less than building the six event tooltips does. Then each event's tooltip, with its text, and the first preset's
        // must still be offered. This engine takes the mouse position inside the page's GUI group from the real cursor, not
        // from one set here, so that uses the game's debug view "draw tooltip edges", with which the game, and the page,
        // offer every tooltip whatever the mouse does. Reads the game's private list of active tooltips, where each is kept
        // under an id from its text. The mouse position and the debug view are put back after.
        private void TooltipChecks()
        {
            Vector2 mouse = Event.current.mousePosition;
            bool edges = DebugViewSettings.drawTooltipEdges;
            try
            {
                Event.current.mousePosition = new Vector2(-10000f, -10000f);
                DebugViewSettings.drawTooltipEdges = false;
                SettingsWindow.Draw(SettingsRect, Settings);
                long before = GC.GetAllocatedBytesForCurrentThread();
                SettingsWindow.Draw(SettingsRect, Settings);
                tipsAwayBytes = GC.GetAllocatedBytesForCurrentThread() - before;
                string[] tips = new string[RomanceThoughts.All.Count];
                before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < tips.Length; i++)
                {
                    tips[i] = SettingsWindow.EventTip(RomanceThoughts.All[i]);
                }
                sixTipsBytes = GC.GetAllocatedBytesForCurrentThread() - before;
                Log.Message(P + "drawing the page with the mouse off it allocated " + tipsAwayBytes + " bytes; building the six event tooltips allocates " + sixTipsBytes);

                // The page gives every tooltip as a string: a TipSignal made from a TaggedString has another ID.
                int[] ids = tips.Select(tip => new TipSignal(tip).uniqueId)
                    .Append(new TipSignal("LessRebuff_Preset_Vanilla_Desc".Translate().Resolve()).uniqueId).ToArray();
                IDictionary activeTips = (IDictionary)typeof(TooltipHandler).GetField("activeTips", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
                foreach (int id in ids)
                {
                    activeTips.Remove(id);
                }
                DebugViewSettings.drawTooltipEdges = true;
                SettingsWindow.Draw(SettingsRect, Settings);
                bool[] shown = ids.Select(id => activeTips.Contains(id)).ToArray();
                tipsShown = shown.Count(x => x);
                tipsDetail = "missing: " + string.Join(", ", RomanceThoughts.All.Select(rt => rt.key).Append("the Vanilla preset").Where((_, i) => !shown[i]));
            }
            finally
            {
                DebugViewSettings.drawTooltipEdges = edges;
                Event.current.mousePosition = mouse;
            }
        }

        // The page is drawn with the caller's text alignment, color and font set to others than the game's defaults, and word
        // wrap off: it must look the same, so take the same height, and put all four back as they were. The real ones are
        // put back after.
        private void GuiStateChecks()
        {
            TextAnchor anchor = Text.Anchor;
            Color color = GUI.color;
            GameFont font = Text.Font;
            bool wrap = Text.WordWrap;
            try
            {
                Color tint = new Color(1f, 0.5f, 0.5f, 0.5f);
                Text.Anchor = TextAnchor.LowerRight;
                GUI.color = tint;
                Text.Font = GameFont.Tiny;
                Text.WordWrap = false;
                float height = SettingsWindow.Draw(SettingsRect, Settings);
                stateKept = height == drawnHeight && Text.Anchor == TextAnchor.LowerRight && GUI.color == tint && Text.Font == GameFont.Tiny && !Text.WordWrap;
                stateDetail = "height " + height + " (" + drawnHeight + " as usual), then " + Text.Anchor + ", " + GUI.color + ", " + Text.Font
                    + ", word wrap " + Text.WordWrap;
            }
            finally
            {
                Text.Anchor = anchor;
                GUI.color = color;
                Text.Font = font;
                Text.WordWrap = wrap;
            }
        }

        // Texts too long for their space, as a translation might have: the event names, the three column headers and the
        // preset names, each made far wider than its space in the active language for two draws. The page must keep its
        // height and shorten them, and each one's tooltip must start with the full text: shown with the game's debug view
        // "draw tooltip edges", as in TooltipChecks. One limit is set to 3, which no preset sets, so "Current settings"
        // says "Custom": a preset's long name there is a paragraph, which rightly grows. The language's own texts, the
        // settings and the debug view are put back after.
        private void LongTextChecks()
        {
            int[] moods = (int[])typeof(LessRebuffSettings).GetField("moodLimits", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(Settings);
            int[] savedMoods = (int[])moods.Clone();
            Dictionary<string, LoadedLanguage.KeyedReplacement> keyed = LanguageDatabase.activeLanguage.keyedReplacements;
            string[] keys = LongTextKeys();
            longTexts = keys.Length;
            string[] originals = null, noLimitOriginal = null;
            Vector2 mouse = Event.current.mousePosition;
            bool edges = DebugViewSettings.drawTooltipEdges;
            try
            {
                Settings.SetMoodLimit(Rebuffed, 3);
                Event.current.mousePosition = new Vector2(-10000f, -10000f);
                DebugViewSettings.drawTooltipEdges = false;
                longBaseHeight = Settings.CurrentPreset() == null ? SettingsWindow.Draw(SettingsRect, Settings) : -3f;
                originals = MakeTextsLong(keys);
                longHeight = SettingsWindow.Draw(SettingsRect, Settings);
                longShortened = !SettingsWindow.LastDrawFitted;

                string Long(string key) => keyed[key].value;
                string Desc(string key) => key.Translate().Resolve();
                string[] tips = RomanceThoughts.All.Select(t => Long("LessRebuff_Event_" + t.key) + "\n\n" + SettingsWindow.EventTip(t))
                    .Append(Long("LessRebuff_ColumnEvent"))
                    .Append(Long("LessRebuff_ColumnMood") + "\n\n" + Desc("LessRebuff_ColumnMood_Desc"))
                    .Append(Long("LessRebuff_ColumnOpinion") + "\n\n" + Desc("LessRebuff_ColumnOpinion_Desc"))
                    .Concat(LessRebuffSettings.AllPresets.Select(preset => Long("LessRebuff_Preset_" + preset) + "\n\n" + Desc("LessRebuff_Preset_" + preset + "_Desc")))
                    .ToArray();
                int[] ids = tips.Select(tip => new TipSignal(tip).uniqueId).ToArray();
                IDictionary activeTips = (IDictionary)typeof(TooltipHandler).GetField("activeTips", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
                foreach (int id in ids)
                {
                    activeTips.Remove(id);
                }
                DebugViewSettings.drawTooltipEdges = true;
                SettingsWindow.Draw(SettingsRect, Settings);
                bool[] shown = ids.Select(id => activeTips.Contains(id)).ToArray();
                longTips = shown.Count(x => x);
                longDetail = "missing: " + string.Join(", ", keys.Where((_, i) => !shown[i]));

                // "No limit" sets the width of every limit's number, shown or not, so a long one must not push the [+]
                // buttons out of their column.
                noLimitOriginal = MakeTextsLong(new[] { NoLimitKey });
                float column = SettingsWindow.LimitColumnWidth(SettingsRect.width);
                float number = SettingsWindow.NumberColumnWidth(column);
                longNumberFits = 2f * SettingsWindow.ButtonSize + number <= column;
                longNumberDetail = "buttons " + 2f * SettingsWindow.ButtonSize + " and number " + number + " in a column of " + column;
            }
            finally
            {
                if (originals != null)
                {
                    RestoreTexts(keys, originals);
                }
                if (noLimitOriginal != null)
                {
                    RestoreTexts(new[] { NoLimitKey }, noLimitOriginal);
                }
                Array.Copy(savedMoods, moods, moods.Length);
                DebugViewSettings.drawTooltipEdges = edges;
                Event.current.mousePosition = mouse;
            }
            longRestored = originals != null && keys.Select((k, i) => k.Translate() == originals[i]).All(x => x)
                && noLimitOriginal != null && NoLimitKey.Translate() == noLimitOriginal[0];
        }

        private const string NoLimitKey = "LessRebuff_NoLimit";

        // The keys of the page's one-line texts that the long-text checks and screenshot make too long.
        private static string[] LongTextKeys() => RomanceThoughts.All.Select(t => "LessRebuff_Event_" + t.key)
            .Concat(new[] { "LessRebuff_ColumnEvent", "LessRebuff_ColumnMood", "LessRebuff_ColumnOpinion" })
            .Concat(LessRebuffSettings.AllPresets.Select(preset => "LessRebuff_Preset_" + preset)).ToArray();

        // Repeats each text, in the active language, to at least 120 characters, far wider than its space on the page
        // (the widest is 372 pixels). Counted in characters, as the screenshot step runs outside the GUI pass.
        // Returns the language's own texts, for RestoreTexts.
        private static string[] MakeTextsLong(string[] keys)
        {
            Dictionary<string, LoadedLanguage.KeyedReplacement> keyed = LanguageDatabase.activeLanguage.keyedReplacements;
            string[] originals = keys.Select(k => keyed[k].value).ToArray();
            for (int i = 0; i < keys.Length; i++)
            {
                string text = originals[i];
                while (text.Length < 120)
                {
                    text += " " + originals[i];
                }
                keyed[keys[i]].value = text;
            }
            return originals;
        }

        private static void RestoreTexts(string[] keys, string[] originals)
        {
            Dictionary<string, LoadedLanguage.KeyedReplacement> keyed = LanguageDatabase.activeLanguage.keyedReplacements;
            for (int i = 0; i < keys.Length; i++)
            {
                keyed[keys[i]].value = originals[i];
            }
        }

        // Checks that hold in both scenarios: the mod is loaded and found the game's thoughts with their vanilla limits.
        private void StartupChecks()
        {
            ModContentPack mod = LoadedModManager.RunningModsListForReading.FirstOrDefault(m => m.PackageId == "githubcreaker.lessrebuff");
            if (!Check(mod != null, "Less Rebuff is among the running mods"))
            {
                throw new Exception("Less Rebuff is not loaded");
            }
            Log.Message(P + "mod root=" + mod.RootDir + " folders=" + string.Join(" | ", mod.foldersToLoadDescendingOrder)
                + " assemblies=" + string.Join(", ", mod.assemblies.loadedAssemblies.Select(x => x.GetName().Name + " " + x.ManifestModule.ModuleVersionId)));
            Check(mod.assemblies.loadedAssemblies.Any(x => x.GetName().Name == "LessRebuff"), "the game loaded LessRebuff.dll");
            Check(!Log.Messages.Any(m => m.text != null && m.text.Contains("[Less Rebuff]")), "the mod logged no warnings at startup, though the harness asked for the thoughts before the game loaded them");

            // Another mod can't change the mod's state by accident: no public type declares a public field that can be
            // written, a public setter, or a public array, whose items could be replaced. Enums are left out, as their
            // value field is public. The harness itself sets some of these through InternalsVisibleTo.
            Assembly lessRebuff = mod.assemblies.loadedAssemblies.First(x => x.GetName().Name == "LessRebuff");
            const BindingFlags declared = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            string[] writable = lessRebuff.GetExportedTypes().Where(type => !type.IsEnum).SelectMany(type =>
                type.GetFields(declared).Where(f => (!f.IsInitOnly && !f.IsLiteral) || f.FieldType.IsArray).Select(f => type.Name + "." + f.Name)
                    .Concat(type.GetProperties(declared).Where(p => (p.SetMethod != null && p.SetMethod.IsPublic) || p.PropertyType.IsArray)
                        .Select(p => type.Name + "." + p.Name)))
                .ToArray();
            Check(writable.Length == 0, "the mod's public types expose no state that other code can change: no writable public field, public setter or public array",
                "writable: " + string.Join(", ", writable));

            // The game's own limits below are listed per thought, so a thought added to the mod needs its limits here.
            if (!Check(VanillaMood.Length == RomanceThoughts.All.Count && VanillaOpinion.Length == RomanceThoughts.All.Count,
                "the tests list the game's own limits for each of the mod's " + RomanceThoughts.All.Count + " thoughts",
                VanillaMood.Length + " mood and " + VanillaOpinion.Length + " opinion limits listed"))
            {
                throw new Exception("add the game's own limits for each new thought to VanillaMood and VanillaOpinion");
            }

            // Each index the tests name is that of the thought with the same key, so a reordered list can't make a check
            // test the wrong thought.
            (int index, string key)[] named = { (Rebuffed, nameof(Rebuffed)), (HadToRebuff, nameof(HadToRebuff)), (BrokeUp, nameof(BrokeUp)), (Divorced, nameof(Divorced)) };
            string[] misnamed = named.Where(n => n.index >= RomanceThoughts.All.Count || RomanceThoughts.All[n.index].key != n.key)
                .Select(n => n.key + " = " + n.index + (n.index < RomanceThoughts.All.Count ? ", which is " + RomanceThoughts.All[n.index].key : "")).ToArray();
            Check(misnamed.Length == 0, "the thought indexes the tests name match the mod's thoughts", "wrong: " + string.Join("; ", misnamed));

            // Before anything below reads the game's limits: these checks put the game's own limits back afterward.
            if (scenario == "main")
            {
                LateChangeChecks();
            }

            // New settings, as for a player without a settings file: a limit for every thought, at the defaults.
            try
            {
                LessRebuffSettings settings = new LessRebuffSettings();
                string fresh = string.Join(", ", RomanceThoughts.All.Select((t, i) => t.key + " " + settings.MoodLimit(i) + "/" + settings.OpinionLimit(i)));
                Check(Enumerable.Range(0, RomanceThoughts.All.Count).All(i => settings.MoodLimit(i) == 1 && settings.OpinionLimit(i) == VanillaOpinion[i])
                    && settings.CurrentPreset() == LessRebuffSettings.Preset.LessRebuff,
                    "new settings have a limit for every thought, at the defaults: mood 1, opinion as in the game", fresh);
            }
            catch (Exception e)
            {
                Check(false, "new settings have a limit for every thought, at the defaults: mood 1, opinion as in the game", "threw " + e.GetType().Name + ": " + e.Message);
            }

            for (int i = 0; i < RomanceThoughts.All.Count; i++)
            {
                RomanceThought t = RomanceThoughts.All[i];
                Check(t.MoodDef != null && t.OpinionDef != null, t.key + ": both thoughts found");
                Check(t.VanillaMoodLimit == VanillaMood[i] && t.VanillaOpinionLimit == VanillaOpinion[i], t.key + ": vanilla limits recorded",
                    "mood " + t.VanillaMoodLimit + ", opinion " + t.VanillaOpinionLimit);
            }

            string[] keys = new[]
            {
                "Intro", "Current", "Custom", "ColumnEvent", "ColumnMood", "ColumnMood_Desc", "ColumnOpinion", "ColumnOpinion_Desc",
                "Vanilla", "NoLimit", "NotInGame", "MoodTip", "OpinionTip", "Footnote",
                "Preset_Vanilla", "Preset_Vanilla_Desc", "Preset_LessRebuff", "Preset_LessRebuff_Desc", "Preset_LessRebuffOpinion", "Preset_LessRebuffOpinion_Desc"
            }.Concat(RomanceThoughts.All.SelectMany(t => new[] { "Event_" + t.key, "Event_" + t.key + "_Desc" })).Select(k => "LessRebuff_" + k).ToArray();
            string[] missing = keys.Where(k => !k.CanTranslate()).ToArray();
            Check(missing.Length == 0, "all " + keys.Length + " translation keys exist", string.Join(", ", missing));
        }

        private void MainChecks()
        {
            Check(!File.Exists(SettingsPath()), "no settings file at startup");

            // Defaults: Less Rebuff's original behavior.
            CheckLimits("defaults applied at startup", new[] { 1, 1, 1, 1, 1, 1 }, VanillaOpinion);
            Check(Settings.CurrentPreset() == LessRebuffSettings.Preset.LessRebuff, "the defaults are the Less Rebuff preset");
            Check(LessRebuffSettings.AllPresets.OrderBy(x => x).SequenceEqual(Enum.GetValues<LessRebuffSettings.Preset>().OrderBy(x => x)),
                "the list of presets the page shows has every preset once", string.Join(", ", LessRebuffSettings.AllPresets));
            for (int i = 0; i < RomanceThoughts.All.Count; i++)
            {
                ThoughtDef mood = RomanceThoughts.All[i].MoodDef;
                ClearAll();
                Gain(mood, b, c, d);
                List<Thought_Memory> left = Memories(a, mood);
                Check(left.Count == 1 && left[0].otherPawn == d, RomanceThoughts.All[i].key + ": with the defaults, the newest of three mood penalties replaces the others",
                    Describe(left));
                ClearAll();
                Gain(mood, b, b);
                Check(Memories(a, mood).Count == 1, RomanceThoughts.All[i].key + ": with the defaults, a repeat from the same person doesn't stack");
            }
            OpinionStacking("with the defaults", Rebuffed, 3, 3);
            OpinionStacking("with the defaults", HadToRebuff, 3, 3);

            // Vanilla preset.
            Settings.ApplyPreset(LessRebuffSettings.Preset.Vanilla);
            RomanceThoughts.Apply(Settings);
            CheckLimits("Vanilla preset", VanillaMood, VanillaOpinion);
            Check(Settings.CurrentPreset() == LessRebuffSettings.Preset.Vanilla, "the Vanilla preset is recognized");
            for (int i = 0; i < RomanceThoughts.All.Count; i++)
            {
                ThoughtDef mood = RomanceThoughts.All[i].MoodDef;
                ClearAll();
                Gain(mood, b, c, d);
                int expected = Math.Min(3, VanillaMood[i]);
                Check(Memories(a, mood).Count == expected, RomanceThoughts.All[i].key + ": with Vanilla, three mood penalties from three people leave " + expected,
                    Describe(Memories(a, mood)));
            }
            // In the game, mood penalties about different people count in full; about the same person, less.
            ThoughtDef rebuffedMood = RomanceThoughts.All[Rebuffed].MoodDef;
            ClearAll();
            Gain(rebuffedMood, b);
            float one = MoodOffsetOf(a, rebuffedMood);
            ClearAll();
            Gain(rebuffedMood, b, c, d);
            float three = MoodOffsetOf(a, rebuffedMood);
            Check(one < 0f && Mathf.Approximately(three, 3f * one), "with Vanilla, rebuffs by three people count in full", "one " + one + ", three " + three);
            ClearAll();
            Gain(rebuffedMood, b, b, b);
            float same = MoodOffsetOf(a, rebuffedMood);
            float m = rebuffedMood.stackedEffectMultiplier;
            Check(Mathf.Approximately(same, one * (1f + m + m * m)), "with Vanilla, three rebuffs by the same person count less", "three " + same + ", one " + one);
            OpinionStacking("with Vanilla", Rebuffed, 5, 5);

            // Less Rebuff + opinion preset.
            Settings.ApplyPreset(LessRebuffSettings.Preset.LessRebuffOpinion);
            RomanceThoughts.Apply(Settings);
            CheckLimits("Less Rebuff + opinion preset", new[] { 1, 1, 1, 1, 1, 1 }, new[] { 1, 1, 1, 1, 1, 1 });
            Check(Settings.CurrentPreset() == LessRebuffSettings.Preset.LessRebuffOpinion, "the Less Rebuff + opinion preset is recognized");
            OpinionStacking("with Less Rebuff + opinion", Rebuffed, 3, 1);
            OpinionStacking("with Less Rebuff + opinion", HadToRebuff, 3, 1);
            // The limit is per person: a penalty about someone else doesn't remove this one.
            ThoughtDef rebuffedOpinion = RomanceThoughts.All[Rebuffed].OpinionDef;
            ClearAll();
            Gain(rebuffedOpinion, b, c);
            Check(Memories(a, rebuffedOpinion, b).Count == 1 && Memories(a, rebuffedOpinion, c).Count == 1,
                "with Less Rebuff + opinion, a penalty about one person stays when another person gives the same one", Describe(Memories(a, rebuffedOpinion)));

            PresetStorageChecks();

            // A custom limit above the game's own, and a limit set to the game's own value.
            Settings.ApplyPreset(LessRebuffSettings.Preset.LessRebuff);
            Settings.SetMoodLimit(BrokeUp, 3);
            RomanceThoughts.Apply(Settings);
            Check(RomanceThoughts.All[BrokeUp].MoodDef.stackLimit == 3, "a custom mood limit of 3 is applied");
            Check(Settings.CurrentPreset() == null, "custom settings match no preset");
            ClearAll();
            Gain(RomanceThoughts.All[BrokeUp].MoodDef, b, c, d);
            Check(Memories(a, RomanceThoughts.All[BrokeUp].MoodDef).Count == 3, "with a custom limit of 3, three break-ups stack (the game allows 2)");
            ClearAll();

            LimitStepChecks();
            EventTipChecks();
            NullArgumentChecks();
        }

        // Another mod calling the mod's public methods with null gets an ArgumentNullException that names the argument,
        // not a NullReferenceException from inside them, and nothing changes.
        private void NullArgumentChecks()
        {
            string Limits() => string.Join(" ", RomanceThoughts.All.Select(t => t.MoodDef?.stackLimit + "/" + t.OpinionDef?.stackLimitForSameOtherPawn));
            static string Thrown(Action call)
            {
                try
                {
                    call();
                    return "nothing";
                }
                catch (ArgumentNullException e)
                {
                    return "ArgumentNullException(" + e.ParamName + ")";
                }
                catch (Exception e)
                {
                    return e.GetType().Name;
                }
            }
            string before = Limits();
            string apply = Thrown(() => RomanceThoughts.Apply(null));
            string draw = Thrown(() => SettingsWindow.Draw(SettingsRect, null));
            string tip = Thrown(() => SettingsWindow.EventTip(null));
            string after = Limits();
            Check(apply == "ArgumentNullException(settings)" && draw == "ArgumentNullException(settings)" && tip == "ArgumentNullException(t)" && after == before,
                "the mod's public methods, given null, throw an ArgumentNullException that names the argument, and change nothing",
                "Apply: " + apply + ", Draw: " + draw + ", EventTip: " + tip + "; limits " + before + " then " + after);
        }

        /// <summary>
        /// Each event's tooltip, also for thoughts another mod might change: a null first stage, which the game allows; a
        /// <c>labelSocial</c>, which the Social tab shows in place of the label and which names people with
        /// <c>{OTHERPAWN_...}</c>; or no mood thought at all. Each change is put back right after.
        /// </summary>
        private void EventTipChecks()
        {
            RomanceThought t = RomanceThoughts.All[Rebuffed];
            ThoughtDef moodDef = t.MoodDef, opinionDef = t.OpinionDef;
            ThoughtStage moodStage = moodDef.stages[0], opinionStage = opinionDef.stages[0];
            string description = ("LessRebuff_Event_" + t.key + "_Desc").Translate();
            string moodLabel = moodStage.label.Replace("{0}", "...");
            string opinionLabel = opinionStage.label.Replace("{0}", "...");

            string[] lines = TipLines(t);
            Check(lines.Length == 4 && lines[0] == description && lines[1] == "" && lines[2].Quotes(moodLabel) && lines[3].Quotes(opinionLabel),
                "Rebuffed: the tooltip has the description, a blank line, then the mood and opinion lines", string.Join(" / ", lines));

            try
            {
                moodDef.stages[0] = null;
                lines = TipLines(t);
            }
            finally
            {
                moodDef.stages[0] = moodStage;
            }
            Check(lines.Length == 3 && lines[1] == "" && lines[2].Quotes(opinionLabel),
                "with a null first mood stage, the tooltip leaves the mood line out and keeps the blank line", string.Join(" / ", lines));

            try
            {
                opinionDef.stages[0] = null;
                lines = TipLines(t);
            }
            finally
            {
                opinionDef.stages[0] = opinionStage;
            }
            Check(lines.Length == 3 && lines[1] == "" && lines[2].Quotes(moodLabel),
                "with a null first opinion stage, the tooltip leaves the opinion line out", string.Join(" / ", lines));

            try
            {
                t.MoodDef = null;
                lines = TipLines(t);
            }
            finally
            {
                t.MoodDef = moodDef;
            }
            Check(lines.Length == 3 && lines[1] == "" && lines[2].Quotes(opinionLabel),
                "with no mood thought, the opinion line still follows a blank line", string.Join(" / ", lines));

            string labelSocial = opinionStage.labelSocial;
            try
            {
                opinionStage.labelSocial = "snubbed by {OTHERPAWN_labelShort}";
                lines = TipLines(t);
            }
            finally
            {
                opinionStage.labelSocial = labelSocial;
            }
            Check(lines.Length == 4 && lines[3].Quotes("snubbed by ..."),
                "with a labelSocial, the opinion line shows it, with \"...\" for the person", string.Join(" / ", lines));

            Check(t.MoodDef == moodDef && moodDef.stages[0] == moodStage && opinionDef.stages[0] == opinionStage && opinionStage.labelSocial == labelSocial,
                "after that, the thoughts are as the game loaded them");
        }

        // The event's tooltip, line by line, or the exception it threw.
        private static string[] TipLines(RomanceThought t)
        {
            try
            {
                return SettingsWindow.EventTip(t).Split('\n');
            }
            catch (Exception e)
            {
                return new[] { "threw " + e.GetType().Name + ": " + e.Message };
            }
        }

        // A preset keeps its values when the game's own limits change, as a later version or another mod might change them.
        // Only the values the mod recorded are changed here, each put back right after. Then the setters' out-of-range values.
        private void PresetStorageChecks()
        {
            RomanceThought t = RomanceThoughts.All[BrokeUp];
            int vanillaMood = t.VanillaMoodLimit, vanillaOpinion = t.VanillaOpinionLimit;
            int newMood = vanillaMood + 2, newOpinion = vanillaOpinion + 2;

            // { preset, its mood and opinion limits for BrokeUp once the game's own change }
            (LessRebuffSettings.Preset preset, int mood, int opinion)[] expected =
            {
                (LessRebuffSettings.Preset.Vanilla, newMood, newOpinion),
                (LessRebuffSettings.Preset.LessRebuff, 1, newOpinion),
                (LessRebuffSettings.Preset.LessRebuffOpinion, 1, 1)
            };
            foreach ((LessRebuffSettings.Preset preset, int mood, int opinion) in expected)
            {
                Settings.ApplyPreset(preset);
                int gotMood, gotOpinion;
                try
                {
                    t.VanillaMoodLimit = newMood;
                    t.VanillaOpinionLimit = newOpinion;
                    gotMood = Settings.MoodLimit(BrokeUp);
                    gotOpinion = Settings.OpinionLimit(BrokeUp);
                }
                finally
                {
                    t.VanillaMoodLimit = vanillaMood;
                    t.VanillaOpinionLimit = vanillaOpinion;
                }
                Check(gotMood == mood && gotOpinion == opinion,
                    preset + " preset: when the game's own BrokeUp limits change from " + vanillaMood + " and " + vanillaOpinion + " to " + newMood + " and " + newOpinion + ", its limits are " + mood + " and " + opinion,
                    "got " + gotMood + " and " + gotOpinion);
            }

            // Also a mood 1 picked while the game's own limit was 1 too.
            int moodAfter;
            try
            {
                t.VanillaMoodLimit = 1;
                Settings.ApplyPreset(LessRebuffSettings.Preset.LessRebuff);
                t.VanillaMoodLimit = newMood;
                moodAfter = Settings.MoodLimit(BrokeUp);
            }
            finally
            {
                t.VanillaMoodLimit = vanillaMood;
            }
            Check(moodAfter == 1, "Less Rebuff preset: a mood limit of 1 picked while the game's own was also 1 stays 1 when the game's changes", "got " + moodAfter);

            // The settings file keeps the preset's 1s, and they load back as 1s.
            LessRebuffMod mod = LoadedModManager.GetMod<LessRebuffMod>();
            Settings.ApplyPreset(LessRebuffSettings.Preset.LessRebuffOpinion);
            mod.WriteSettings();
            string xml = File.ReadAllText(SettingsPath());
            string[] alreadyOne = Enumerable.Range(0, RomanceThoughts.All.Count).Where(i => VanillaOpinion[i] == 1).Select(i => RomanceThoughts.All[i].key).ToArray();
            Check(alreadyOne.All(k => xml.Contains("<opinion_" + k + ">1</opinion_" + k + ">")),
                "Less Rebuff + opinion saves 1, not vanilla, for " + string.Join(", ", alreadyOne) + ", whose limit in the game is also 1", xml);
            LessRebuffSettings loaded = LoadedModManager.ReadModSettings<LessRebuffSettings>(mod.Content.FolderName, mod.GetType().Name);
            int loadedOpinion;
            try
            {
                t.VanillaOpinionLimit = newOpinion;
                loadedOpinion = loaded.OpinionLimit(BrokeUp);
            }
            finally
            {
                t.VanillaOpinionLimit = vanillaOpinion;
            }
            Check(loadedOpinion == 1, "loaded back, those 1s stay 1 when the game's own limit changes", "got " + loadedOpinion);

            // The setters store what loading the settings would: -1 (Vanilla) follows the game, anything else below 1 is 1.
            Settings.ApplyPreset(LessRebuffSettings.Preset.LessRebuff);
            Settings.SetMoodLimit(Rebuffed, 0);
            int zero = Settings.MoodLimit(Rebuffed);
            Settings.SetMoodLimit(Rebuffed, -5);
            int minusFive = Settings.MoodLimit(Rebuffed);
            Settings.SetOpinionLimit(Rebuffed, 0);
            int opinionZero = Settings.OpinionLimit(Rebuffed);
            Settings.SetMoodLimit(Rebuffed, LessRebuffSettings.Vanilla);
            int followsGame = Settings.MoodLimit(Rebuffed);
            Check(zero == 1 && minusFive == 1 && opinionZero == 1 && followsGame == VanillaMood[Rebuffed],
                "setting a limit of 0 or -5 stores 1, and -1 follows the game, as loading the settings would",
                "mood 0 -> " + zero + ", mood -5 -> " + minusFive + ", opinion 0 -> " + opinionZero + ", mood -1 -> " + followsGame);
            Check(t.VanillaMoodLimit == VanillaMood[BrokeUp] && t.VanillaOpinionLimit == VanillaOpinion[BrokeUp], "after that, the recorded game limits are as the game loaded them");
        }

        // The settings page's [-] and [+] buttons, also for a game limit below 1, which only another mod would set: 0
        // (the game drops the thought at once) comes below 1, and a negative limit (no limit) above the highest.
        private void LimitStepChecks()
        {
            // { the game's own limit, the limit now, [-] gives, [+] gives }
            int[][] cases =
            {
                new[] { 5, 1, 1, 2 }, new[] { 5, 5, 4, 6 }, new[] { 5, 10, 9, 10 },
                new[] { 12, 10, 9, 11 }, new[] { 12, 12, 11, 12 },
                new[] { -1, -1, 10, -1 }, new[] { -1, 10, 9, -1 }, new[] { -1, 1, 1, 2 },
                new[] { 0, 0, 0, 1 }, new[] { 0, 1, 0, 2 }, new[] { 0, 10, 9, 10 }
            };
            string wrong = string.Join("; ", cases
                .Where(x => LessRebuffSettings.StepLimit(x[1], x[0], -1) != x[2] || LessRebuffSettings.StepLimit(x[1], x[0], 1) != x[3])
                .Select(x => "game " + x[0] + ", limit " + x[1] + ": [-] " + LessRebuffSettings.StepLimit(x[1], x[0], -1) + ", [+] " + LessRebuffSettings.StepLimit(x[1], x[0], 1)));
            Check(wrong.Length == 0, "the [-] and [+] buttons give the expected limit in " + cases.Length + " cases", wrong);

            foreach (int vanilla in new[] { 5, 12, 0, -1 })
            {
                HashSet<int> offered = Reachable(vanilla, vanilla);
                HashSet<int> expected = new HashSet<int>(Enumerable.Range(1, Math.Max(LessRebuffSettings.Highest, vanilla))) { vanilla };
                int[] stuck = offered.Where(v => !Reachable(v, vanilla).Contains(vanilla)).OrderBy(v => v).ToArray();
                Check(offered.SetEquals(expected) && stuck.Length == 0,
                    "with the game's own limit at " + vanilla + ", the buttons offer " + (vanilla < 1 ? "it and " : "") + "1 to " + Math.Max(LessRebuffSettings.Highest, vanilla) + ", and every one leads back to it",
                    "offered " + string.Join(" ", offered.OrderBy(v => v)) + (stuck.Length > 0 ? "; no way back from " + string.Join(" ", stuck) : ""));
            }

            Check(SettingsWindow.LimitText(-1) == "LessRebuff_NoLimit".Translate().ToString() && SettingsWindow.LimitText(0) == "0" && SettingsWindow.LimitText(3) == "3",
                "the page shows a negative limit as \"" + SettingsWindow.LimitText(-1) + "\" and 0 as 0");
        }

        // Every limit the buttons can reach from start.
        private static HashSet<int> Reachable(int start, int vanilla)
        {
            HashSet<int> seen = new HashSet<int> { start };
            Queue<int> queue = new Queue<int>(seen);
            while (queue.Count > 0)
            {
                int limit = queue.Dequeue();
                foreach (int next in new[] { LessRebuffSettings.StepLimit(limit, vanilla, -1), LessRebuffSettings.StepLimit(limit, vanilla, 1) })
                {
                    if (seen.Add(next))
                    {
                        queue.Enqueue(next);
                    }
                }
            }
            return seen;
        }

        // Saves a mix of settings, reads the file and loads it back. Leaves the file for the reload scenario.
        private void PersistenceChecks()
        {
            LessRebuffMod mod = LoadedModManager.GetMod<LessRebuffMod>();
            Settings.ApplyPreset(LessRebuffSettings.Preset.LessRebuff);
            Settings.SetMoodLimit(Rebuffed, 5);
            Settings.SetMoodLimit(BrokeUp, 3);
            Settings.SetOpinionLimit(Rebuffed, 2);
            mod.WriteSettings();
            CheckLimits("settings applied when written", new[] { 5, 1, 3, 1, 1, 1 }, new[] { 2, 5, 1, 1, 1, 1 });

            string path = SettingsPath();
            string xml = File.Exists(path) ? File.ReadAllText(path) : "";
            Log.Message(P + "settings file " + path + ":\n" + xml);
            Check(xml.Contains("<mood_Rebuffed>-1</mood_Rebuffed>"), "a limit equal to the game's own is saved as vanilla (-1)");
            Check(xml.Contains("<mood_BrokeUp>3</mood_BrokeUp>") && xml.Contains("<opinion_Rebuffed>2</opinion_Rebuffed>"), "changed limits are saved");
            Check(!xml.Contains("mood_HadToRebuff") && !xml.Contains("opinion_BrokeUp"), "default limits aren't written");

            LessRebuffSettings loaded = LoadedModManager.ReadModSettings<LessRebuffSettings>(mod.Content.FolderName, mod.GetType().Name);
            Check(loaded.MoodLimit(Rebuffed) == 5 && loaded.MoodLimit(HadToRebuff) == 1 && loaded.MoodLimit(BrokeUp) == 3
                && loaded.OpinionLimit(Rebuffed) == 2 && loaded.OpinionLimit(HadToRebuff) == 5, "the saved settings load back");

            // A hand-edited limit below 1 loads as 1, not as a limit that would drop the thought at once.
            File.WriteAllText(path, xml.Replace("</ModSettings>", "<opinion_HadToRebuff>-5</opinion_HadToRebuff><mood_Divorced>0</mood_Divorced></ModSettings>"));
            LessRebuffSettings edited = LoadedModManager.ReadModSettings<LessRebuffSettings>(mod.Content.FolderName, mod.GetType().Name);
            Check(edited.OpinionLimit(HadToRebuff) == 1 && edited.MoodLimit(Divorced) == 1, "limits below 1 in the file load as 1",
                "opinion " + edited.OpinionLimit(HadToRebuff) + ", mood " + edited.MoodLimit(Divorced));
            File.WriteAllText(path, xml);
        }

        // The thoughts the game uses now, looked up by name: after a change of language they aren't the ones it loaded at
        // startup, which the mod may still hold.
        private static ThoughtDef LiveMood(int i) => DefDatabase<ThoughtDef>.GetNamed(RomanceThoughts.All[i].moodDefName);
        private static ThoughtDef LiveOpinion(int i) => DefDatabase<ThoughtDef>.GetNamed(RomanceThoughts.All[i].opinionDefName);

        /// <summary>
        /// From <see cref="LRLateChange"/>: as the game started, another mod changed the Rebuffed thoughts' limits after
        /// every mod's startup code had run. Less Rebuff must count the changes as the game's own limits, and its settings
        /// must still win: by default, mood 1, and opinion as in the game. The game's own limits and the default settings
        /// are put back afterward, for the checks that follow.
        /// </summary>
        private void LateChangeChecks()
        {
            RomanceThought t = RomanceThoughts.All[Rebuffed];
            ThoughtDef mood = LiveMood(Rebuffed), opinion = LiveOpinion(Rebuffed);
            try
            {
                Check(t.VanillaMoodLimit == LRLateChange.Mood && mood.stackLimit == 1,
                    "a mood limit another mod changes in a callback its startup code defers counts as the game's own, and the settings' limit applies after it",
                    "recorded " + t.VanillaMoodLimit + ", in effect " + mood.stackLimit + "; expected " + LRLateChange.Mood + " and 1");
                Check(t.VanillaOpinionLimit == LRLateChange.Opinion && opinion.stackLimitForSameOtherPawn == LRLateChange.Opinion,
                    "an opinion limit another mod changes in a long event its startup code queues counts as the game's own, and the settings, which follow it, keep it",
                    "recorded " + t.VanillaOpinionLimit + ", in effect " + opinion.stackLimitForSameOtherPawn + "; expected " + LRLateChange.Opinion + " for both");
                Settings.ApplyPreset(LessRebuffSettings.Preset.Vanilla);
                RomanceThoughts.Apply(Settings);
                Check(mood.stackLimit == LRLateChange.Mood && opinion.stackLimitForSameOtherPawn == LRLateChange.Opinion,
                    "the Vanilla preset then gives the limits the other mod set",
                    "mood " + mood.stackLimit + ", opinion " + opinion.stackLimitForSameOtherPawn);
            }
            finally
            {
                mood.stackLimit = VanillaMood[Rebuffed];
                opinion.stackLimitForSameOtherPawn = VanillaOpinion[Rebuffed];
                t.VanillaMoodLimit = VanillaMood[Rebuffed];
                t.VanillaOpinionLimit = VanillaOpinion[Rebuffed];
                Settings.ApplyPreset(LessRebuffSettings.Preset.LessRebuff);
                RomanceThoughts.Apply(Settings);
            }
        }

        // After reload, from the main menu: the language was changed, so the game loaded new thoughts. The mod must use
        // those, and have given them the settings' limits; ReloadChecks follows.
        private void LanguageChecks()
        {
            Check(LRLanguageSwitch.Switched, "the game was started after the change of language");
            Check(LRLanguageSwitch.DefsBefore != null && RomanceThoughts.All.Select((_, i) => LiveMood(i)).All(def => !LRLanguageSwitch.DefsBefore.Contains(def)),
                "the change of language made the game load new thoughts");
            string stale = string.Join(", ", RomanceThoughts.All.Where((t, i) => t.MoodDef != LiveMood(i) || t.OpinionDef != LiveOpinion(i)).Select(t => t.key));
            Check(stale.Length == 0, "the mod, and its settings page, use the thoughts the game loaded after the change", "still the old ones: " + stale);
            Check(RomanceThoughts.All.Select((t, i) => t.VanillaMoodLimit == VanillaMood[i] && t.VanillaOpinionLimit == VanillaOpinion[i]).All(x => x),
                "the game's own limits are recorded again from the new thoughts, not from the ones the mod changed",
                string.Join(", ", RomanceThoughts.All.Select(t => t.key + " " + t.VanillaMoodLimit + "/" + t.VanillaOpinionLimit)));
        }

        // After main: the game applied the saved settings at startup.
        private void ReloadChecks()
        {
            Check(File.Exists(SettingsPath()), "the settings file from the main scenario is there");
            CheckLimits("saved settings applied at startup", new[] { 5, 1, 3, 1, 1, 1 }, new[] { 2, 5, 1, 1, 1, 1 });
            Check(Settings.CurrentPreset() == null, "the saved settings match no preset");
            ClearAll();
            Gain(LiveMood(BrokeUp), b, c, d);
            Check(Memories(a, LiveMood(BrokeUp)).Count == 3, "three break-ups stack, as saved");
            OpinionStacking("as saved", Rebuffed, 3, 2);
            ClearAll();
        }

        private void CheckLimits(string what, int[] mood, int[] opinion)
        {
            int[] gotMood = RomanceThoughts.All.Select((_, i) => LiveMood(i).stackLimit).ToArray();
            int[] gotOpinion = RomanceThoughts.All.Select((_, i) => LiveOpinion(i).stackLimitForSameOtherPawn).ToArray();
            Check(gotMood.SequenceEqual(mood) && gotOpinion.SequenceEqual(opinion), what + ": the thoughts' limits",
                "mood [" + string.Join(",", gotMood) + "], opinion [" + string.Join(",", gotOpinion) + "]");
        }

        // The colonist gains the event's opinion penalty about b `times` times; `expected` of them should stay, and the
        // opinion they add up to should follow the game's stacking.
        private void OpinionStacking(string when, int index, int times, int expected)
        {
            ThoughtDef def = LiveOpinion(index);
            ClearAll();
            Gain(def, b);
            float one = ((ISocialThought)Memories(a, def, b)[0]).OpinionOffset();
            ClearAll();
            for (int i = 0; i < times; i++)
            {
                Gain(def, b);
            }
            List<Thought_Memory> left = Memories(a, def, b);
            float sum = 0f, factor = 1f;
            for (int i = 0; i < expected; i++)
            {
                sum += one * factor;
                factor *= def.stackedEffectMultiplier;
            }
            int opinion = left.Count > 0 ? a.needs.mood.thoughts.OpinionOffsetOfGroup((ISocialThought)left[0], b) : 0;
            Check(left.Count == expected && opinion == Mathf.RoundToInt(sum),
                RomanceThoughts.All[index].key + ": " + when + ", " + times + " opinion penalties about the same person leave " + expected,
                "left " + left.Count + ", opinion " + opinion + ", expected " + Mathf.RoundToInt(sum));
        }

        private void MakePawns()
        {
            Map map = Find.CurrentMap;
            List<ThoughtDef> defs = RomanceThoughts.All.SelectMany(t => new[] { t.MoodDef, t.OpinionDef }).ToList();
            Pawn Make()
            {
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    PawnGenerationRequest request = new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
                        forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowPregnant: false, allowAddictions: false,
                        fixedBiologicalAge: 30f, fixedChronologicalAge: 30f);
                    Pawn p = PawnGenerator.GeneratePawn(request);
                    // A trait or gene can stop a pawn from getting a thought; such a pawn can't take part.
                    if (defs.All(def => ThoughtUtility.CanGetThought(p, def)))
                    {
                        GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(map.Center, map, 10), map);
                        return p;
                    }
                }
                throw new Exception("no generated colonist could get all twelve thoughts");
            }
            a = Make();
            b = Make();
            c = Make();
            d = Make();
            Log.Message(P + "pawns: " + string.Join(", ", new[] { a, b, c, d }.Select(p => p.LabelShort)));
        }

        private void ClearAll()
        {
            foreach (RomanceThought t in RomanceThoughts.All)
            {
                a.needs.mood.thoughts.memories.RemoveMemoriesOfDef(t.MoodDef);
                a.needs.mood.thoughts.memories.RemoveMemoriesOfDef(t.OpinionDef);
            }
        }

        private void Gain(ThoughtDef def, params Pawn[] others)
        {
            foreach (Pawn other in others)
            {
                a.needs.mood.thoughts.memories.TryGainMemory(def, other);
            }
        }

        private static List<Thought_Memory> Memories(Pawn p, ThoughtDef def, Pawn about = null) =>
            p.needs.mood.thoughts.memories.Memories.Where(m => m.def == def && (about == null || m.otherPawn == about)).ToList();

        private static float MoodOffsetOf(Pawn p, ThoughtDef def)
        {
            List<Thought> groups = new List<Thought>();
            p.needs.mood.thoughts.GetDistinctMoodThoughtGroups(groups);
            return groups.Where(g => g.def == def).Sum(g => p.needs.mood.thoughts.MoodOffsetOfGroup(g));
        }

        private static string Describe(List<Thought_Memory> memories) =>
            memories.Count + " left: " + string.Join(", ", memories.Select(m => "about " + (m.otherPawn?.LabelShort ?? "nobody")));

        private static string SettingsPath()
        {
            LessRebuffMod mod = LoadedModManager.GetMod<LessRebuffMod>();
            return Path.Combine(GenFilePaths.ConfigFolderPath, GenText.SanitizeFilename("Mod_" + mod.Content.FolderName + "_" + mod.GetType().Name + ".xml"));
        }

        private static int ErrorCount() => Log.Messages.Count(m => m.type == LogMessageType.Error);

        private bool Check(bool ok, string what, string detail = null)
        {
            checks++;
            if (ok)
            {
                Log.Message(P + "PASS " + what);
            }
            else
            {
                failures++;
                Log.Warning(P + "FAIL " + what + (detail.NullOrEmpty() ? "" : " (" + detail + ")"));
            }
            return ok;
        }

        private void Finish(string abortReason)
        {
            int errors = ErrorCount() - errorsBefore;
            bool pass = abortReason == null && failures == 0 && errors == 0;
            Log.Message(P + "RESULT " + (pass ? "PASS" : "FAIL") + " scenario=" + scenario + " checks=" + checks + " failed=" + failures
                + " errors=" + errors + (abortReason == null ? "" : " aborted: " + abortReason));
            step = 10;
            frames = 0;
        }
    }

    /// <summary>
    /// An early caller, as another mod could be: it asks Less Rebuff for the thoughts while the game creates mods, before
    /// it has loaded any defs. The startup checks then find the thoughts and no warnings from Less Rebuff.
    /// </summary>
    public class LRTestMod : Mod
    {
        public LRTestMod(ModContentPack content) : base(content)
        {
            if (GenCommandLine.TryGetCommandLineArg("lrtest", out _))
            {
                Log.Message("[LRTEST] asking Less Rebuff for the thoughts before the game has loaded its defs");
                RomanceThoughts.FindDefs();
            }
        }
    }

    /// <summary>
    /// For -lrtest=main: changes the Rebuffed thoughts' limits late in startup, as another mod's startup code can: the
    /// mood limit in a callback it defers with ExecuteWhenFinished, the opinion limit in a long event it queues. Both
    /// run after every mod's startup code. LRTestComponent.LateChangeChecks checks what Less Rebuff makes of them.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class LRLateChange
    {
        /// <summary>Limits that are neither the game's own nor ones the default settings give.</summary>
        public const int Mood = 7, Opinion = 6;

        static LRLateChange()
        {
            if (!GenCommandLine.TryGetCommandLineArg("lrtest", out string scenario) || scenario != "main")
            {
                return;
            }
            RomanceThought t = RomanceThoughts.All[LRTestComponent.Rebuffed];
            ThoughtDef mood = DefDatabase<ThoughtDef>.GetNamed(t.moodDefName), opinion = DefDatabase<ThoughtDef>.GetNamed(t.opinionDefName);
            Log.Message("[LRTEST] changing " + t.key + "'s limits late in startup, as another mod's startup code can");
            LongEventHandler.ExecuteWhenFinished(() => mood.stackLimit = Mood);
            LongEventHandler.QueueLongEvent(() => opinion.stackLimitForSameOtherPawn = Opinion, null, false, null);
        }
    }

    /// <summary>
    /// For -lrtest=language, which starts the game without -quicktest, so it stops at the main menu. As the game finishes
    /// loading, this changes the language to the one in use, as choosing it in the options would: the game clears all its
    /// defs and loads them again, without restarting. A few seconds later it starts a quick test game, where
    /// LRTestComponent checks.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class LRLanguageSwitch
    {
        /// <summary>The mood thoughts the game loaded at startup, indexed like RomanceThoughts.All.</summary>
        public static ThoughtDef[] DefsBefore { get; }

        /// <summary>Whether the game in progress was started after the change of language.</summary>
        public static bool Switched { get; private set; }

        static LRLanguageSwitch()
        {
            if (!GenCommandLine.TryGetCommandLineArg("lrtest", out string scenario) || scenario != "language")
            {
                return;
            }
            DefsBefore = RomanceThoughts.All.Select(t => DefDatabase<ThoughtDef>.GetNamed(t.moodDefName)).ToArray();
            Log.Message("[LRTEST] changing the language to " + LanguageDatabase.activeLanguage.folderName + " again, which reloads the game's defs");
            // Queues the reload. The game runs events in order, so the ones below wait, then start the game.
            LanguageDatabase.SelectLanguage(LanguageDatabase.activeLanguage);
            // Starting the game the moment the reload ended once stopped RimWorld 1.7's engine with a fatal error ("stalled
            // cross-thread pipe"). A player can't start one that quickly, and a few seconds at the menu avoided it.
            LongEventHandler.QueueLongEvent(Wait(5f), "LoadingLongEvent");
            LongEventHandler.QueueLongEvent(() =>
            {
                Switched = true;
                Root_Play.SetupForQuickTestPlay();
                PageUtility.InitGameStart();
            }, "GeneratingMap", doAsynchronously: true, GameAndMapInitExceptionHandlers.ErrorWhileGeneratingMap);
        }

        private static IEnumerable Wait(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
            }
        }
    }

    internal static class TipText
    {
        /// <summary>
        /// Whether a tooltip line quotes the label. Case is ignored: the game capitalizes the start of each sentence
        /// when it fills in a translated line, which a quoted label is.
        /// </summary>
        public static bool Quotes(this string line, string label) => line.Contains("\"" + label + "\"", StringComparison.OrdinalIgnoreCase);
    }
}
