# Less Rebuff (Configurable)

A RimWorld 1.7 mod that tones down the mood effects of failed romance, with settings for each penalty.

By default, each of these mood penalties applies once at most, instead of stacking:

- Failed to romance someone.
- Someone failed to romance me.
- Someone broke up with me.
- Someone cheated on me.
- Someone divorced me.
- Someone rejected my marriage proposal.

This continues [Less Rebuff](https://github.com/DingoDjango/Less-Rebuff) by KapTaiN_KaVerN and Dingo ([Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=774543761)), which does the same with an XML patch and has no settings. It replaces that mod (`Dingo.LessRebuff`), so don't run both.

## Settings

Options > Mod settings > Less Rebuff shows one row per event above, with two limits:

- **Mood: most at once**: how many of the event's mood penalty a colonist can have at once, from anyone.
- **Opinion: most per person**: how many of the event's opinion penalty a colonist can have about the same person.

Each limit shows the game's own value beside it, and each row's tooltip lists the event's mood and opinion effects as the game defines them. A name or header too long for its space, as a translation might have, is cut short with "...", and its tooltip starts with it in full. Three presets set every limit:

| Preset | Mood | Opinion |
| --- | --- | --- |
| Vanilla | as in the game | as in the game |
| Less Rebuff (the default) | 1 | as in the game |
| Less Rebuff + opinion | 1 | 1 |

In the game, the mood limits are 5, 5, 2, 2, 2 and 5 (in the order above). Only the first two events stack opinion, up to 5 times each about the same person (−10 and −15 each, up to −41 and −61). The others already allow one per person.

Changes apply at once, in a game in progress too. Lowering a limit doesn't take away penalties colonists already have: the extra ones go the next time the colonist gets the same penalty, or when they wear off. The settings are kept in RimWorld's `Config` folder, not in saves, so the mod is safe to add to or remove from a game in progress.

## How it works

The mod changes two fields of the game's thoughts each time the game has loaded them, and again whenever the settings change. The game loads them at startup, and again when you change language in the options, which replaces every thought without restarting; the mod finds the new ones then, through a def of its own (`1.7/Defs/LessRebuff.xml`) that the game calls on every load, so it needs no Harmony:

- A mood thought's `stackLimit` caps how many of it a colonist can have at once. Past the limit, the oldest goes.
- An opinion thought's `stackLimitForSameOtherPawn` caps how many of it a colonist can have about one person, which is all that person's opinion counts. Its `stackLimit` (300) counts across everyone and is left alone: lowering it would make a colonist forget one person's penalty when another gave the same one.

The game reads both each time a colonist gains the thought. The mod changes them once the game has loaded and every mod's startup code has run, what that code defers included. Before that, it records the values the thoughts have then, which the Vanilla preset and the "vanilla" values on the settings page use. So a change another mod makes as the game starts counts as the game's own limit, and your settings still apply after it. A limit you set to the game's own value is saved as "vanilla", so it follows the game if a later version or another mod changes it. The presets save what they say: Vanilla follows the game, as do Less Rebuff's opinion limits, and every 1 stays 1, even where the game's own limit is also 1.

## Building

The mod's DLL, `Less Rebuff/1.7/Assemblies/LessRebuff.dll`, is built from `Source/LessRebuff` with the .NET 10 SDK, against RimWorld 1.7's own `Assembly-CSharp.dll` and `UnityStubs.dll`:

```bash
dotnet build Source/LessRebuff -c Release
```

The project looks for RimWorld where Steam installs it by default:

- macOS: `~/Library/Application Support/Steam/steamapps/common/RimWorld`
- Windows: `C:\Program Files (x86)\Steam\steamapps\common\RimWorld`
- Linux: `~/.local/share/Steam/steamapps/common/RimWorld`, or else `~/.steam/steam/steamapps/common/RimWorld`

Only the macOS one is tested. RimWorld 1.7 keeps those DLLs beside the game's executable, no longer in a `Managed` folder: in `RimWorld.app/Contents/MacOS` on macOS, and in the install folder itself on Windows, as 1.7 mod templates use them. Linux is assumed to match Windows. For a game installed elsewhere, such as in another Steam library, pass its folder with `-p:RimWorldInstallDir="/path/to/RimWorld"`, or the folder that holds the DLLs with `-p:RimWorldManagedDir="/path/to/folder"`.

Only a Release build writes the mod's DLL. Any other build, such as a plain `dotnet build` or Rider's Build (Debug by default), goes to `Source/LessRebuff/bin/Debug/` and leaves the committed DLL alone.

To also copy the mod into the `Mods` folder of that install (as `Mods/LessRebuff-Configurable`), ready to try or to upload to the Steam Workshop:

```bash
dotnet build Source/LessRebuff -c Release -p:DeployToRimWorld=true
```

The copy mirrors the `Less Rebuff` folder, so it holds only the mod's files, and it needs `-c Release`: a deploy with any other build stops with an error. After the first Workshop upload, RimWorld writes `About/PublishedFileId.txt` into that copy, and the next deploy copies it back here, to be committed.

## Tests

`Tests/InGame/run.sh` builds the mod and runs it in RimWorld 1.7, unattended, and reports each check. It covers the defaults, every preset, real stacking with generated colonists, the settings page and saving and loading the settings. See [Tests/InGame/README.md](Tests/InGame/README.md).

## Checking the docs

[rumdl](https://github.com/rvben/rumdl) checks the Markdown's formatting. [Vale](https://vale.sh) checks the spelling and wording of the Markdown docs, the mod's name and description in `About/About.xml`, the strings in `Languages`, any text players see in `Defs` and the comments in the C# code. Install both (`brew install rumdl vale` on macOS), then run, from the repository root:

```bash
rumdl check .
python3 .vale/lint.py
```

rumdl's settings are in `.rumdl.toml`: its default rules except line length, as each paragraph and list item is kept on one line. `rumdl fmt` fixes what it can.

With no arguments, `.vale/lint.py` checks every Markdown, XML and C# file in the repository, new ones not yet added to git included, except what git ignores; name files to check only those. It prints one line per alert, `file:line:column: level: rule: message`, and exits 1 if any alert is an error. It needs Python 3 and no packages. The script reads the C# comments itself, because Vale on its own skips the rest of a line after a `<see/>` or `<paramref/>` tag and all of `<param>` and `<returns>`. On Markdown and XML files, plain `vale` (`vale README.md`) works the same. For XML, Vale runs `xsltproc`, which macOS includes.

Vale's settings are in `.vale.ini`, based on those of [`rimworld-same-room-lovin`](https://github.com/githubcreaker/rimworld-same-room-lovin). They use Vale's built-in rules and two of this repository's own, in `.vale/styles/LessRebuff`: quotes are straight, and spelling is American, as in RimWorld and its API. Vale's own spelling check accepts British forms too, so `AmericanSpelling.yml` lists the common ones (`colour`, `behaviour`, `-ise` and so on); add others as they turn up. Vale doesn't read string literals in the code, such as the test harness's check names, so check those by eye. Nothing is downloaded, so don't run `vale sync`. Add words Vale doesn't know to `.vale/styles/config/vocabularies/LessRebuff/accept.txt`, one per line. Vale then also holds the text to the case written there, so `GitHub` in that list flags `github` in the docs. Mark code names as code instead: backticks in Markdown and `//` comments, `<c>` in `///` doc comments.

## Checking the code

`.editorconfig` sets Rider's C# inspections as in [`rimworld-same-room-lovin`](https://github.com/githubcreaker/rimworld-same-room-lovin): the naming rules are off, as RimWorld's public fields are lowerCamelCase and the test harness's types start with `LR`, and so are suggestions that only change the code's style. Rider's allocation hints stay on. The test harness references the mod's project, not its built DLL, so Rider's solution-wide analysis counts the tests' uses of the mod's code and doesn't report members that only the tests use as unused. With these settings, Rider shows three findings, all in the test harness and on purpose: two exact comparisons of heights from the same computation, and the `Game` parameter that RimWorld's `GameComponent` constructor needs.

The same file turns off the .NET SDK analyzers' rules that clash with RimWorld's conventions, such as the one against public fields. A build with the recommended set then reports nothing, for the mod and for the harness; the mod's DLL comes out the same:

```bash
dotnet build Source/LessRebuff -c Release --no-incremental -p:AnalysisLevel=latest-recommended
dotnet build Tests/InGame/Harness -c Release --no-incremental -p:AnalysisLevel=latest-recommended
```

## Credits

- Original mod by KapTaiN_KaVerN and Dingo: <https://github.com/DingoDjango/Less-Rebuff>
