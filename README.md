# Nijiiro Score Mod

[한국어 README](README.ko.md)

Nijiiro-style scoring for the Steam version of **Taiko no Tatsujin: Rhythm Festival**.

# Patch Note

## v1.0.2

### Bug fix
- Fixed the results screen showing the score twice after skipping the results animation. The localized Score label is now preserved and the Nijiiro score is displayed using the game's native score renderer.

## v1.0.1

### New feature
- The selected song card now shows each difficulty's best Nijiiro score rank icon below the crown icon.

### Bug fix
- Fixed gameplay rank icons appearing over the pause menu. Rank animations pause with the game.
- Fixed the results rank icon's reveal animation so it scales and fades with the crown on runs that award one.

## Requirements

[BepInEx 6 (IL2CPP)](https://docs.bepinex.dev/master/articles/user_guide/installation/unity_il2cpp.html)

## Install and run

1. Start the game once with BepInEx to generate the interop assemblies.
2. Copy the release DLL to `BepInEx/plugins/NijiiroScoreMod/`. When upgrading, remove the previous DLL from the plugins folder and keep your JSON record files.

The mod creates `BepInEx/config/com.RF.NijiiroScore.cfg`. On first launch, it imports settings if the new config is missing and exactly one older config is found.


## In-game behavior

### All score modes

- Switch between Normal, Shinuchi, and Nijiiro in the play options on the difficulty selection screen.

  ![Nijiiro score setting in Play Options](docs/images/play-options.png)

- Normal, Shinuchi, and Nijiiro **keep separate scores** and share crown records.
- The **My Best dashboard** in song selection stays on the selected mode. Difficulty selection shows that mode’s best score and judgment counts.
- The personal-best alert compares your current score with the best for the selected mode.

### Nijiiro mode

- Nijiiro scoring is available in offline single-player play.
- In Nijiiro mode, song selection shows the **Donder-hiroba dashboard** and a **score-rank icon** in the selected song’s My Best panel.

  ![Oni and Ura dashboard and My Best rank in song selection](docs/images/song-selection.png)

- On the selected song card, each difficulty with a ranked Nijiiro best score shows a rank icon below its 1P crown, at the same size as the crown. In local 2P, that space is reserved for the second player's crown.
- Difficulty selection shows a score-rank icon next to the best score details.

  ![Best score details and rank in difficulty selection](docs/images/difficulty-selection.png)

- Score-rank icons appear during Nijiiro play.

  ![Score-rank icon during Nijiiro play](docs/images/gameplay.png)

- On the results screen, the crown icon is smaller and the score-rank icon is shown at the same size.

  ![Crown and score rank on the results screen](docs/images/results.png)

- The Nijiiro option name and description follow the game language. Supported languages include all of official languages.
### Nijiiro scoring and records

- In Nijiiro mode, a Good judgment earns the full calculated note value. An OK judgment earns half, rounded down to a multiple of ten. Small and big notes use the same note value.
- With `SingleHitBigNotes` enabled, a single-side strike counts for a big note during Nijiiro play.
- Scoring hits on drumrolls, balloons, and kusudamas earn 100 points each. Combo, Go-Go Time, and balloon completion award zero bonus points.
- The mod estimates the note value and rank reference from the chart, using 17 hits per second for yellow drumrolls. To override a song’s note value, edit `BepInEx/plugins/NijiiroScoreMod/note-scores.json`. Difficulty keys are `Easy`, `Normal`, `Hard`, `Oni`, and `Ura`.
- For balloons and kusudamas, the estimate uses the lower of the required hit count and the time-based estimate. To calculate the time-based estimate, add one twelfth of a beat to the hit window, divide by 25 ms, and round to the nearest integer.
- Rank icons use 50, 60, 70, 80, 90, 95, and 100 percent of the reference score. They appear in song selection and My Best, during play, and on the results screen.

## Saved records

- Nijiiro best scores are saved in `BepInEx/plugins/NijiiroScoreMod/nijiiro-best-scores-v1.json`. All three modes share one RF crown per song and difficulty, including custom songs loaded through TekaTeka.
- When you open song selection after upgrading, a legacy Nijiiro crown is imported if it improves the crown in the matching RF slot. If several slots share the song ID, the mod first looks for a single slot with play history for that difficulty, then for a single default candidate. Ambiguous matches are skipped.
- Oni and Ura ranks and million-point counts use Nijiiro scores. Crown totals use the shared RF records. The dashboard export is saved in `BepInEx/plugins/NijiiroScoreMod/latest-records.json`.

## Settings

| Section | Key | Default | Purpose |
| --- | --- | --- | --- |
| Scoring | `EnableNijiiro` | `false` | Stores the in-game Score selection. |
| Scoring | `SingleHitBigNotes` | `true` | Enables single-side big-note hits during Nijiiro play. |
| Rank | `ShowDuringPlay` | `true` | Shows rank milestones during play. |
| Dashboard | `Enabled` | `true` | Shows the rank and crown dashboard in song selection. |
| Diagnostics | `LogEndCounters` | `true` | Logs scoring and hit counts to `BepInEx/LogOutput.log`. |

### Using TnTRFMod alongside this mod

For each Nijiiro option you enable below, set the corresponding `[General]` option to `false` in `TnTRFMod/config.toml` under the game installation folder, then restart the game.

| Enable in Nijiiro Score Mod | Disable in TnTRFMod | Why |
| --- | --- | --- |
| `[Scoring] SingleHitBigNotes = true` | `EnableBetterBigHitPatch = false` | Both options let a single-side hit count for a big note. Disabling the TnTRFMod option limits this behavior to Nijiiro play. |
| `[Rank] ShowDuringPlay = true` | `EnableScoreRankIcon = false` | Both mods can display a score-rank icon during play. |

`[Dashboard] Enabled` controls the song-selection dashboard. TnTRFMod’s in-play hit stats panel (`EnableHitStatsPanelPatch`) can be used alongside both options.

## Build from source

From the repository root, use PowerShell and the .NET 6 SDK. Point `GameDir` at a local game installation containing `BepInEx/core` and `BepInEx/interop`.

```powershell
.\Build.ps1 -GameDir 'C:\path\to\Taiko no Tatsujin Rhythm Festival' -Version 1.0.2
```

The command above saves `builds/v1.0.2/NijiiroScoreMod-v1.0.2.dll`. If `-Version` is omitted, a fresh checkout uses the version in `src/NijiiroScoreMod.csproj`. If the latest archived build is at that version or newer, the script increments its patch version. The source includes the required UI images and references game and BepInEx assemblies from the local installation.

## Repository layout

- [src/](src/) C# source and project file
- [src/Resources/](src/Resources/) UI images embedded in the DLL
- [docs/images/](docs/images/) README screenshots


## AI-Assisted Development
This mod was developed with the assistance of generative AI (OpenAI Codex)
