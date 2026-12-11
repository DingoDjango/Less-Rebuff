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

The game reads both each time a colonist gains the thought. Before changing them, the mod records the values the game loaded, which the Vanilla preset and the "vanilla" values on the settings page use. A limit you set to the game's own value is saved as "vanilla", so it follows the game if a later version or another mod changes it. The presets save what they say: Vanilla follows the game, as do Less Rebuff's opinion limits, and every 1 stays 1, even where the game's own limit is also 1.

## Building

The mod's DLL, `Less Rebuff/1.7/Assemblies/LessRebuff.dll`, is built from `Source/LessRebuff` with the .NET 10 SDK, against RimWorld 1.7's own `Assembly-CSharp.dll` and `UnityStubs.dll`:

```bash
dotnet build Source/LessRebuff -c Release
```

On macOS the project finds RimWorld in Steam's default place. Elsewhere, pass the folder that holds those DLLs with `-p:RimWorldManagedDir="/path/to/folder"`.

To also copy the mod into RimWorld's `Mods` folder (as `Mods/LessRebuff-Configurable`), ready to try or to upload to the Steam Workshop:

```bash
dotnet build Source/LessRebuff -c Release -p:DeployToRimWorld=true
```

The copy mirrors the `Less Rebuff` folder, so it holds only the mod's files. After the first Workshop upload, RimWorld writes `About/PublishedFileId.txt` into that copy, and the next deploy copies it back here, to be committed.

## Tests

`Tests/InGame/run.sh` builds the mod and runs it in RimWorld 1.7, unattended, and reports each check. It covers the defaults, every preset, real stacking with generated colonists, the settings page and saving and loading the settings. See [Tests/InGame/README.md](Tests/InGame/README.md).

## Credits

- Original mod by KapTaiN_KaVerN and Dingo: https://github.com/DingoDjango/Less-Rebuff
