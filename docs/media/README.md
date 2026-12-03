# Gameplay media

Silent clips, stills and character poses of Zefi Skies, recorded from the real game (the `Level` and `Menu` scenes running the real game logic). Nothing here is a mock-up or a drawn image. Every clip is a frame-by-frame capture at a fixed time step, played by a scripted bot, not a screen recording of a person.

Frames are 540 x 960 (portrait). The game renders 180 x 320 internally and the recorder scales it x3 with nearest-neighbour, so the pixel look is kept; the UI is drawn on top at the same size. MP4s are H.264 at 30 fps; GIFs are 360 px wide (shown at 320 px in the README), 15 fps, at most about 2 MB.

## Clips

| Clip | Files | What it shows |
|---|---|---|
| Hero | `hero.gif` `.mp4` `_poster.png` | 6.2 s inside Fever level 3 (sky, HUD and speed stay the same). The seam is cross-faded over 8 frames, so the clip loops without a jump. |
| Run and combo | `run-combo.gif` `.mp4` `_poster.png` | Morning biome: coin chains and the near-miss multiplier climbing in the HUD. |
| Fever | `fever.mp4` `_poster.png` | 7.4 s: Flow bar fills, then Fever starts: rainbow ribbon, "FEVER xN" in the HUD and the score multiplier rising from x2 to x4. |
| Wagon | `wagon.gif` `.mp4` `_poster.png` | 7.2 s, the first wagon in the Mint biome: the player comes along a side lane, changes into the wagon lane, climbs the ramp, runs 1.5 s along the deck over the coins and drops off the open end. The seam is cross-faded over 8 frames, so the clip loops without a jump. |
| Biome tour | `biome-tour.gif` `.mp4` `_poster.png` | Cuts of about 1.6 s of all five biomes: Morning, Mint, Sunset, Dusk, Night. |
| Menu and run start | `menu-run-start.mp4` `_poster.png` | 9.0 s: the title screen, a tap on Play (pointer down, the button springs to its pressed scale, release) and 6 s of running. |
| Slide and dive | `slide-dive.mp4` `_poster.png` | A slide, and a jump into a mid-air dive. |
| Plane drop | `plane-drop.mp4` `_poster.png` | A carrier plane drops cargo: warning ring, falling crate, landing (Sunset biome). |
| Grumbo | `grumbo.gif` `.mp4` `_poster.png` | 7.6 s: a stumble against a block, then Grumbo closing in from behind, fully in view. |
| Character | `character.mp4` `_poster.png` | Studio clip of Zefi: idle, run, jump, slide, dive, stagger. |

## Character

- `character/` has one 1080 x 1920 still per pose: `idle`, `run`, `jump`, `slide`, `dive`, `stagger`. They are rendered at 270 x 480 internal pixels (x4), a finer grid than the 180 x 320 used in play, so the face is readable.
- The `run` and `stagger` stills are the frames, within the run and the stagger, that differ most from `idle` (widest stride, deepest lean); the recorder logs the mean pixel difference (about 19 for run and 34 for stagger, 0 to 255 inside the silhouettes) and the test requires at least 6. The framing leaves room above a jump so the hair tuft stays in the picture (the test checks the margins).
- `contact_sheet_character.png` shows the six poses side by side on a neutral background, same ground line, no labels.

The small JPEG copies used in the README gallery are in [`../img`](../img).

## How the clips are made

- The game runs in fixed 1/60 s steps and every second frame is kept, so playback is real time at 30 fps. Audio is muted.
- A deterministic bot with fixed seeds plays. If it dies, the scenario is recorded again with another seed (up to six tries, sixteen for the wagon), so no clip ends in a game over.
- Only triggers are sped up, never rules: coin events are streamed quickly to fill the Flow bar for the Fever clips (Fever, speed and score then follow the real code path); the near-miss multiplier is credited when the bot passes an obstacle in the next lane (the real sensor needs a gap of 0.6 m or less, which a safe bot rarely gives); slide and dive inputs are given on an empty stretch of road; the Grumbo clip puts one block at the edge of the lane to force a stumble; the wagon, plane, Sunset and biome clips start the run at the right distance so the theme matches. Power-up pickups are switched off while recording so their name banners stay out of the shot. No clip uses invincibility, hidden obstacles in view or edited frames. Two things are done at the recording stage only: the Grumbo clip renders the world with the picture shifted up by 17 % of the frame height (a lens shift applied while a frame is written; the game itself keeps its normal camera), because in play the cloud peeks in from the bottom edge and would be cut off; and the Hero clip gets an 8-frame cross-fade at its loop seam when it is encoded (`tools/make-videos.ps1`). The wagon clip changes nothing in the game: it only picks the start lane and timing (the bot plays until a side lane is clear, holds it, and changes into the wagon lane 1.1 s before the ramp).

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
| `hero` | 1.68 MB | 1.91 MB | 33 KB |
| `run-combo` | 1.67 MB | 1.95 MB | 32 KB |
| `fever` | 1.81 MB | - | 34 KB |
| `wagon` | 1.33 MB | 1.60 MB | 20 KB |
| `biome-tour` | 1.89 MB | 1.76 MB | 20 KB |
| `menu-run-start` | 1.48 MB | - | 19 KB |
| `slide-dive` | 2.39 MB | - | 19 KB |
| `plane-drop` | 1.40 MB | - | 19 KB |
| `grumbo` | 1.79 MB | 1.89 MB | 19 KB |
| `character` | 530 KB | - | 6 KB |

Character stills and contact sheet: 391 KB. `docs/media` in total: 25.67 MB (32 files, `README.md` not counted); the largest single file is 2.39 MB.
