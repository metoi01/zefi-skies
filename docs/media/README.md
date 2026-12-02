# Gameplay media

Silent clips, stills and character poses of Zefi Skies, recorded from the real game (the `Level` and `Menu` scenes running the real game logic). Nothing here is a mock-up or a drawn image. Every clip is a frame-by-frame capture at a fixed time step, played by a scripted bot, not a screen recording of a person.

Frames are 540 x 960 (portrait). The game renders 180 x 320 internally and the recorder scales it x3 with nearest-neighbour, so the pixel look is kept; the UI is drawn on top at the same size. MP4s are H.264 at 30 fps; GIFs are 360 px wide.

## Clips

| Clip | Files | What it shows |
|---|---|---|
| Hero | `hero.gif` `hero.mp4` | A run that builds a near-miss multiplier and then goes into Fever. |
| Run and combo | `run-combo.gif` `.mp4` `_poster.png` | Morning biome: coin chains and the near-miss multiplier climbing in the HUD. |
| Fever | `fever.gif` `.mp4` `_poster.png` | Flow bar fills, then Fever starts: rainbow ribbon, "FEVER xN" in the HUD and the score multiplier rising from x2 to x4. |
| Wagon | `wagon.gif` `.mp4` `_poster.png` | The first wagon in the Mint biome: ramp up, coins on the deck, drop off the open end. |
| Biome tour | `biome-tour.gif` `.mp4` `_poster.png` | Cuts of about 1.6 s of all five biomes: Morning, Mint, Sunset, Dusk, Night. |
| Menu and run start | `menu-run-start.mp4` `_poster.png` | The title screen, Play, and the first seconds of a run. |
| Slide and dive | `slide-dive.mp4` `_poster.png` | A slide, and a jump into a mid-air dive. |
| Plane drop | `plane-drop.mp4` `_poster.png` | A carrier plane drops cargo: warning ring, falling crate, landing (Sunset biome). |
| Grumbo | `grumbo.mp4` `_poster.png` | A stumble, then Grumbo closing in from behind. |
| Character | `character.mp4` `_poster.png` | Studio clip of Zefi: idle, run, jump, slide, dive, stagger. |

## Character

- `character/` has one 1080 x 1920 still per pose: `idle`, `run`, `jump`, `slide`, `dive`, `stagger`. They are rendered at 270 x 480 internal pixels (x4), a finer grid than the 180 x 320 used in play, so the face is readable.
- `contact_sheet_character.png` shows the six poses side by side on a neutral background, same ground line, no labels.

The small JPEG copies used in the README gallery are in [`../img`](../img).

## How the clips are made

- The game runs in fixed 1/60 s steps and every second frame is kept, so playback is real time at 30 fps. Audio is muted.
- A deterministic bot with fixed seeds plays. If it dies, the scenario is recorded again with another seed (up to six tries), so no clip ends in a game over.
- Only triggers are sped up, never rules: coin events are streamed quickly to fill the Flow bar for the Fever clips (Fever, speed and score then follow the real code path); the near-miss multiplier is credited when the bot passes an obstacle in the next lane (the real sensor needs a gap of 0.6 m or less, which a safe bot rarely gives); slide and dive inputs are given on an empty stretch of road; the Grumbo clip puts one block at the edge of the lane to force a stumble; the wagon, plane, Sunset and biome clips start the run at the right distance so the theme matches. Power-up pickups are switched off while recording so their name banners stay out of the shot. No clip uses invincibility, hidden obstacles in view or edited frames.

## Regenerate

Windows with the Unity editor version in `ProjectSettings/ProjectVersion.txt` (installed through Unity Hub) and ffmpeg (on `PATH`). Close the editor first if it has the project open. Run from the project root:

```powershell
# 1. Record frames (Unity in graphics mode, PlayMode; takes a while and writes a few GB)
powershell -NoProfile -ExecutionPolicy Bypass -File tools\capture-media.ps1
# 2. Encode GIF, MP4, posters, gallery JPEGs and character stills
powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-videos.ps1
```

Useful options:

- `capture-media.ps1 -Tests Fever,BiomeTour` records only some scenarios (`Hero`, `MenuAndRunStart`, `MorningCombo`, `Fever`, `SlideAndDive`, `PlaneDrop`, `Wagon`, `Grumbo`, `BiomeTour`, `Character`).
- `capture-media.ps1 -UnityPath "<path to Unity.exe>"` uses a specific editor; by default the Hub install matching `ProjectVersion.txt` is used.
- `make-videos.ps1 -FfmpegPath "<path to ffmpeg.exe>"` uses a specific ffmpeg; by default `PATH` is searched.
- Both scripts take `-Project` (default: the folder above `tools`) and a frame folder (`-FramesDir` / `-Frames`, or the `MEDIA_FRAMES` environment variable). Frames go to `Logs/media-frames` inside the project by default; `Logs/` is git-ignored, so frames never enter the repository.

The recorder is `Assets/Tests/PlayMode/Marketing/` (PlayMode tests marked `[Explicit]`: they only run when selected, never in a normal test run).

## Sizes

| Clip | MP4 | GIF | Poster |
|---|---|---|---|
| `hero` | 1.48 MB | 1.61 MB | 33 KB |
| `run-combo` | 1.59 MB | 1.86 MB | 31 KB |
| `fever` | 1.73 MB | 1.81 MB | 33 KB |
| `wagon` | 950 KB | 1.10 MB | 19 KB |
| `biome-tour` | 1.80 MB | 1.68 MB | 19 KB |
| `menu-run-start` | 1.29 MB | - | 19 KB |
| `slide-dive` | 2.27 MB | - | 18 KB |
| `plane-drop` | 1.33 MB | - | 18 KB |
| `grumbo` | 1.67 MB | - | 20 KB |
| `character` | 610 KB | - | 6 KB |

Character stills and contact sheet: 415 KB. `docs/media` in total: 23.4 MB (33 files); the largest single file is 2.27 MB.
