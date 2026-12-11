# In-game tests

These tests run the mod in RimWorld 1.7 itself. A small test mod, the harness (`Harness/`, `packageId` `lrtest.harness`), starts a quick-test colony with `-quicktest` (or, for `language`, from the main menu), generates four adult colonists and checks the mod's settings and the game's stacking. It logs each check to the game's log and then quits the game. `run.sh` does the setup, runs each scenario and reads the results.

## Running them

Requirements: macOS, RimWorld 1.7 from Steam in its default place (or set `RIMWORLD_DIR`), the .NET 10 SDK, and GNU `timeout` (`brew install coreutils`). RimWorld must not be running.

From the repository root:

```bash
Tests/InGame/run.sh
```

The game opens in a 1280 × 800 window three times, for about 30 seconds each (`language`, which loads the game twice, takes about a minute). To keep the window from coming up, add `--headless`, which skips the eleven checks that need a window, and the screenshot (the settings window opens and is saved as a screenshot, and its page draws without an exception, fits, shows every limit in full, still draws when a thought's first stage is null, builds no tooltips while the mouse is off it, still offers every event's tooltip, and puts back the caller's text alignment, colour and font):

```bash
Tests/InGame/run.sh --headless
```

The script prints every check, then `PASSED` or `FAILED` for each scenario, and exits with 1 if any failed. A scenario passes only when the game's log is from that launch, the game quit by itself with status 0, the harness logged `RESULT PASS`, and the log has no `ERROR`, `FATAL` or `CRITICAL` record after the game logged its command line. The engine sometimes logs an error from `Prefs.UIScale` in its first GUI frame, before the game starts and loads any mod: the script reports errors from before that point but doesn't fail the run for them. Each scenario's log is kept in `$TMPDIR/lessrebuff-ingame-tests/results/player-<scenario>.log`. With a window, `main` also saves a screenshot of the settings window there, `settings-window.png`, with the default settings, for things no check can see, such as how a [-] or [+] that can't change its limit is dimmed; the script prints its path.

## Scenarios

| Scenario | Checks |
| --- | --- |
| `main` | Starts with no settings file. The mod is loaded with its DLL and found all twelve thoughts, with the game's limits, and logged no warnings, though the harness asked it for the thoughts while the game was still creating mods, before any defs were loaded; all translation keys exist. The tests list the game's limits for every thought, and new settings have a limit for every thought, at the defaults. The defaults (Less Rebuff) are applied at startup: the newest of three mood penalties replaces the others, a repeat from the same person doesn't stack, and opinion stacks as in the game. Vanilla restores every limit, and mood penalties from three people count in full while three from the same person count less. Less Rebuff + opinion keeps one opinion penalty per person, without removing one about someone else. Presets keep their values when the game's own limits change, as a later version or another mod might change them: Vanilla follows the game, and a preset's 1 stays 1, also in the settings file. Setting a limit below 1 stores what loading it would. A custom limit of 3 lets three break-ups stack. The [-] and [+] buttons step through the limits, including a game limit of 0 or no limit, which only another mod would set, and every limit they offer leads back to the game's own. Each event's tooltip reads right, also when another mod has changed its thoughts: a null first stage, a `labelSocial`, or no mood thought. The settings window opens, with the default settings, and a screenshot of it is saved; its page draws and fits, and every limit fits its space, "no limit" and 0 included. With the mouse off the page, drawing it allocates less than building the six event tooltips would, so it builds none; the log gives both figures. With the game's debug view "draw tooltip edges" on, the page still offers each event's tooltip, with its text, and the first preset's: this engine takes the mouse position inside the page from the real cursor, so a test can't move it there. Drawn with another text alignment, colour and font than the game's defaults, the page looks the same and puts all three back. The page's list of presets has every preset once. The settings file holds only changed limits, with a limit equal to the game's own saved as vanilla, and loads back; limits below 1 in a hand-edited file load as 1. Leaves the settings file for `reload`. 92 checks (81 with `--headless`) |
| `reload` | Starts with the settings file from `main`: the game applied it at startup, and colonists stack as it says. It repeats the startup checks. 23 checks |
| `language` | Starts at the main menu with the settings file from `main`, and changes the language to English again, as choosing it in the options would: the game clears every def and loads new ones without restarting. A few seconds later it starts a quick-test colony. The game loaded new thoughts, the mod and its settings page use them, it recorded the game's own limits from them again, and then the `reload` checks pass on them. The few seconds matter: starting the game the moment the reload ended once stopped the engine with a fatal error ("stalled cross-thread pipe"), which a player can't do. 27 checks |

## What it changes, and puts back

- It builds the mod (`Less Rebuff/1.7/Assemblies/LessRebuff.dll`) and the harness (`Harness/bin/`).
- It copies the mod and the harness into RimWorld's `Mods` folder as `LRTest_LessRebuff` and `LRTest_Harness`, because `-mod=` loads only mods there, and removes them afterwards. If either is there when it starts, from a run that didn't finish, it stops and asks you to delete it.
- Any other copy of the mod in `Mods`, such as `LessRebuff-Configurable` from the build's `DeployToRimWorld` option, has the same `packageId` as the test copy, and the game would load only one of them. It is moved into `$TMPDIR/lessrebuff-ingame-tests/parked-mods` for the run and moved back afterwards. If a run is killed before it can move it back, the next run stops until you've moved it back to `Mods` and deleted that folder. macOS clears old files from `$TMPDIR` after a few days; if that happens, deploy the mod again.
- Every launch of the game rotates `Player.log` into `Player-prev.log`. Both are backed up first and put back afterwards. If they can't be put back, the backup stays in `$TMPDIR/lessrebuff-ingame-tests/log-backup`, and the next run stops until you've copied them back and deleted it.
- The game runs with a throwaway save-data folder (`-savedatafolder`), so your saves, mod list, settings and options aren't touched. Its `Prefs.xml`, written before each launch, gives a window instead of full screen, no sound, dev mode (without it, the game logs an error that the window is too small at a Retina display's UI scale) and running in the background (without it, a game window that isn't in front stops loading).

Environment variables: `RIMWORLD_DIR` and `LOG_DIR` for other install places, `LR_TEST_DIR` for the work folder, `LR_TEST_TIMEOUT` (seconds per scenario, default 300).
