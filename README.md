# Zefi Skies

A pastel, pixel-art endless runner for phones and the web: guide Zefi along a three-lane road that floats in the sky and bends toward the horizon.

<p align="center">
  <a href="docs/media/hero.mp4"><img src="docs/media/hero.gif" width="320" alt="Zefi Skies gameplay: a run in Fever with the multiplier at its top level"></a>
</p>

**Status:** prototype, not published to any store. Built with Unity 6 (6000.3.29f1).

<p align="center">
  <img src="docs/img/menu.jpg" width="300" alt="Zefi Skies main menu: the title, Zefi standing on a pink striped tile, Play, Sound and Exit buttons">
</p>

## Gameplay clips

Recorded from the real game. Click a clip for the MP4 (sharper and smaller than the GIF).

<table>
  <tr>
    <td align="center" width="50%">
      <a href="docs/media/run-combo.mp4"><img src="docs/media/run-combo.gif" width="320" alt="Run and combo in the Morning biome"></a><br>
      <b>Run and combo</b><br>
      Coin chains and the near-miss multiplier climbing in the HUD (<a href="docs/media/run-combo.mp4">MP4</a>).
    </td>
    <td align="center" width="50%">
      <a href="docs/media/biome-tour.mp4"><img src="docs/media/biome-tour.gif" width="320" alt="Short cuts of all five biomes"></a><br>
      <b>Biome tour</b><br>
      Short cuts (about 1.6 s each) of Morning, Mint, Sunset, Dusk and Night (<a href="docs/media/biome-tour.mp4">MP4</a>).
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <a href="docs/media/wagon.mp4"><img src="docs/media/wagon.gif" width="320" alt="Zefi coming along a side lane, changing into the wagon lane, climbing the ramp, running along the deck and dropping off the end"></a><br>
      <b>Wagon</b><br>
      Up the wooden ramp, along the deck over the coins and off the open end in the Mint biome (<a href="docs/media/wagon.mp4">MP4</a>). The seam is cross-faded, so the GIF loops.
    </td>
    <td align="center" width="50%">
      <a href="docs/media/grumbo.mp4"><img src="docs/media/grumbo.gif" width="320" alt="Zefi stumbles against a block and Grumbo, a grumpy cloud, appears close behind"></a><br>
      <b>Grumbo</b><br>
      A stumble, then Grumbo closing in from behind (<a href="docs/media/grumbo.mp4">MP4</a>). Recorded with the picture shifted up a little so the whole cloud is in view; in play he peeks in from the bottom edge.
    </td>
  </tr>
</table>

More clips (MP4):

- [Fever](docs/media/fever.mp4): the Flow bar fills and Fever starts; the rainbow ribbon shows and the score multiplier rises from x2 to x4.
- [Menu and run start](docs/media/menu-run-start.mp4): the title screen, a tap on Play (the button presses in), and the first seconds of a run.
- [Slide and dive](docs/media/slide-dive.mp4): a slide, and a jump into a mid-air dive.
- [Plane drop](docs/media/plane-drop.mp4): a carrier plane drops cargo; warning ring, falling crate, landing.
- [Character](docs/media/character.mp4): studio clip of Zefi (idle, run, jump, slide, dive, stagger).

## Gallery

| | | | | |
|---|---|---|---|---|
| ![Morning biome with a coin trail](docs/img/morning.jpg) | ![Mint biome](docs/img/mint.jpg) | ![Sunset biome](docs/img/sunset.jpg) | ![Dusk biome](docs/img/dusk.jpg) | ![Night biome with moon and stars](docs/img/night.jpg) |
| Morning | Mint | Sunset | Dusk | Night |
| ![Coin chain and the near-miss multiplier in the HUD](docs/img/combo.jpg) | ![Fever with the multiplier at x4 in the HUD](docs/img/fever.jpg) | ![A plane drops an obstacle onto the road; a ring marks the landing spot](docs/img/plane-drop.jpg) | ![Grumbo, a grumpy cloud, chasing Zefi](docs/img/grumbo.jpg) | ![Zefi sliding toward a high obstacle](docs/img/slide.jpg) |
| Near-miss combo | Fever (x4) | Plane drop | Grumbo is close | Slide |
| ![Zefi on the road with the wagon's wooden ramp ahead, in the Mint biome](docs/img/wagon.jpg) | | | | |
| Wagon ahead | | | | |

## Character

<p align="center">
  <img src="docs/img/character-poses.jpg" width="720" alt="Zefi in six poses on a neutral background: idle, run, jump, slide, dive and stagger">
</p>

Six poses of Zefi, left to right: idle, run, jump, slide, dive and stagger, rendered at a finer pixel grid than the game uses so the face is readable. Full-size stills are in [docs/media/character](docs/media/character) and the larger sheet is [contact_sheet_character.png](docs/media/contact_sheet_character.png).

## How the clips are made

The clips were recorded with a scripted bot playing the real game, captured frame by frame at 30 fps with the game stepped at a fixed time step; they are silent. Fever is triggered faster than in normal play (coin events are streamed quickly to fill the Flow bar), and power-ups are switched off during capture so their banners stay out of the shot. Game rules are not changed. Details are in [docs/media/README.md](docs/media/README.md).

To regenerate them (Windows, Unity and ffmpeg installed):

```
powershell -NoProfile -ExecutionPolicy Bypass -File tools\capture-media.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-videos.ps1
```

## Features

- **Three-lane vertical endless runner.** Change lanes, jump and slide; speed rises over the run and the road bends further toward the horizon.
- **Five biomes:** Morning, Mint, Sunset, Dusk and Night, each with its own palette, horizon, decor and obstacle skins.
- **Wagons and high routes:** wooden ramps lead onto wagons you can run along on top of, above the ground-level obstacles; the ramp is as wide as the ground it covers, and the deck ends open, so you drop off the end.
- **Planned coin paths:** coins mark a route instead of lying in random rows. They follow the real jump arc over low obstacles, run in a low line under high ones (you pick them up by sliding), curve into the free lane beside a blocked one, and lead up the ramp and along a wagon deck. Collecting them is never required; the road is passable without them.
- **Fever boost with a stacking multiplier:** coins fill the Flow meter, which needs 75 coins for the first Fever, 110 for the second and 115 after that (it resets with a new run). Fever starts at 8 seconds and its multiplier climbs from x2 to x4 each time 44 coins in a row refill the meter, with 3 extra seconds per level up to a 20 second cap.
- **Sky drops:** a carrier plane crosses the sky and drops obstacles onto the road, with a shadow on the landing spot first.
- **Grumbo chase:** the first hit only stumbles Zefi and brings Grumbo, a grumpy cloud, close behind; a second hit while he is near ends the run.
- **Slide and dive:** slide under high obstacles, or press down in the air to dive straight into a slide.
- **Code-synthesized sound:** all sound effects are generated in C# at load time; the music is a CC0 loop that ducks under important sounds.
- **Spring-based motion:** character, camera and UI movement come from mass-spring-damper models rather than fixed tweens; motion effects are reduced when the system's reduced-motion setting is on.
- **Low-resolution pixel look:** the 3D scene renders to a 320 px tall target and is scaled up with nearest-neighbour filtering.
- Touch and keyboard controls, pause, best score and distance saved on the device. No ads, accounts or network requests.

## Running the project

1. Install Unity Hub and the editor **6000.3.29f1** (add WebGL and/or Android build support if you want to build).
2. Open this folder as a project in Unity Hub. The first import takes a few minutes.
3. Use the **Bendrunner** editor menu ("Bendrunner" is the project's earlier working title; see *Naming* below):
   - **Bendrunner > Build Scenes** generates `Menu` and `Level` (scenes are produced by code, not edited by hand).
   - **Bendrunner > Play Menu** or **Play Level** opens the scene and enters Play mode.
   - **Bendrunner > Game View > 9:16** sets a portrait Game view.

Building WebGL and Android: see [docs/build.md](docs/build.md). The WebGL build (uncompressed, as the build script produces it) is 34.42 MB in total, measured on 2026-12-03: 27.5 MB of WebAssembly, 6.5 MB of game data and under 0.5 MB of loader scripts (sizes in MiB, 36,094,336 bytes in all).

### Controls

| Action | Touch | Keyboard |
|---|---|---|
| Change lane | Swipe left / right | Left / Right arrows, A / D |
| Jump | Swipe up | Up arrow, W, Space |
| Slide (dive when in the air) | Swipe down | Down arrow, S |
| Start / retry | Tap | Space or Enter |
| Pause | On-screen button | Esc |
| Menu buttons | Tap | Tab / arrows to focus, Enter or Space to press |

Controls are mapped in `Assets/Scripts/Core/Input` (`SwipeRecognizer`, `KeyboardMapper`).

## Tests

In the editor: **Window > General > Test Runner**. From the command line:

```
Unity -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults Logs/editmode.xml
Unity -batchmode -projectPath . -runTests -testPlatform PlayMode -testResults Logs/playmode.xml
```

PlayMode tests render real frames, so they need a GPU (do not pass `-nographics`). `-runTests` exits by itself; do not add `-quit`.

Last full run (Unity 6000.3.29f1, Windows, 2026-12-03): EditMode 1077 tests, 1072 passed, 5 skipped (measurement, diagram and long scan tests that only run when selected), 0 failed. PlayMode 583 tests, 528 passed, 55 skipped (screenshot and measurement tests that only run when selected), 0 failed.

## Architecture

- **Pure C# cores** in `Assets/Scripts/Core` (`Chunks`, `Chase`, `Input`, `Motion`, `Score`, `Visual`): road-piece selection and passability rules, scoring, Flow/Fever, stumble rules, input recognition and the spring model. Almost all of it has no `UnityEngine` dependency and is tested in EditMode without a scene.
- **MonoBehaviour layer** (`World`, `Sky`, `Render`, `UI`, `Audio`, `Vfx`, `Chaser`, `Theme`, and the character in `Assets/Scripts/Pufo`) turns core decisions into meshes, materials, sound and HUD. `Assets/Scripts/Assembly/GameWiring.cs` connects the parts at startup.
- **Generated content:** scenes are built by `Bendrunner.EditorTools.SceneBuilder`; the character, islands, obstacles and decor are meshes built from code; sound effects are synthesized.
- **Assembly definitions:** one runtime assembly (`Bendrunner.Runtime`), editor-only tool assemblies, and per-area EditMode test assemblies plus one PlayMode test assembly.

## Development

Keep gameplay rules in `Assets/Scripts/Core` so they stay testable in EditMode, add a test for each bug fix, and check that the test fails when the fix is reverted. Editor shortcuts for play testing live under **Bendrunner > Debug** (time scale, jump to zone, reduced motion, force a stumble). Never commit keystores, passwords or other secrets.

## Process note

Zefi Skies was built with an AI-assisted workflow: a human set the direction and made the product decisions, and AI coding agents wrote most of the code, tests and documentation. Every change went through automated tests, an independent review pass and a look at real screenshots before it was merged.

## Naming

The game was developed under the working title **Bendrunner**, so the C# namespaces, assembly names, shader names and editor menu still use `Bendrunner`. The character's internal name is **Pufo** (for example `Assets/Scripts/Pufo`); players only ever see **Zefi**.

## License

Code: [MIT](LICENSE). Third-party assets (CC0 music and sound clips, OFL fonts) keep their own licenses; see [CREDITS.md](CREDITS.md).

## Türkçe özet

Zefi Skies, gökyüzünde süzülen üç şeritli bir yolda koşulan, pastel renkli ve piksel görünümlü bir sonsuz koşu oyunudur (Unity 6). Beş biyom, vagon üstü rotalar, planlı coin yolları, katlanan çarpanlı Fever, uçaktan düşen engeller ve Grumbo kovalaması içerir; sesler kodla üretilir. Proje bir prototiptir, hiçbir mağazada yayımlanmadı. Kod MIT lisanslıdır; üçüncü taraf ses ve yazı tipleri için CREDITS.md dosyasına bakın.
