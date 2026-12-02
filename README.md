# Zefi Skies

A pastel, pixel-art endless runner for phones and the web: guide Zefi along a three-lane road that floats in the sky and bends toward the horizon.

**Status:** prototype, not published to any store. Built with Unity 6 (6000.3.29f1).

<p align="center">
  <img src="docs/img/menu.jpg" width="300" alt="Zefi Skies main menu: the title, Zefi standing on a pink striped tile, Play, Sound and Exit buttons">
</p>

## Gallery

| | | |
|---|---|---|
| ![Morning biome with a coin trail](docs/img/biome-morning.jpg) | ![Riding on top of a wagon in the Mint biome](docs/img/biome-mint-wagon.jpg) | ![Sunset biome](docs/img/biome-sunset.jpg) |
| Morning | Riding a wagon in Mint | Sunset |
| ![Dusk biome](docs/img/biome-dusk.jpg) | ![Night biome with moon and stars](docs/img/biome-night.jpg) | ![Fever level 2, multiplier x3 in the HUD](docs/img/fever-level2.jpg) |
| Dusk | Night | Fever level 2 (x3) |
| ![Fever level 3, multiplier x4 in the HUD](docs/img/fever-level3.jpg) | ![A plane drops an obstacle onto the road; its shadow marks the landing spot](docs/img/sky-drop.jpg) | ![Grumbo, a grumpy cloud, chasing Zefi](docs/img/grumbo-chase.jpg) |
| Fever level 3 (x4) | Obstacle dropped from a plane | Grumbo is close |
| ![Obstacles in the Morning biome](docs/img/obstacles-morning.jpg) | ![Obstacles in the Dusk biome](docs/img/obstacles-dusk.jpg) | ![Zefi sliding on its belly](docs/img/belly-slide.jpg) |
| Obstacles (Morning) | Obstacles (Dusk) | Belly slide |

## Features

- **Three-lane vertical endless runner.** Change lanes, jump and slide; speed rises over the run and the road bends further toward the horizon.
- **Five biomes:** Morning, Mint, Sunset, Dusk and Night, each with its own palette, horizon, decor and obstacle skins.
- **Wagons and high routes:** ramps lead onto wagons you can run along on top of, above the ground-level obstacles.
- **Fever boost with a stacking multiplier:** an unbroken coin streak fills the Flow meter; each fill raises the Fever level (up to 3) and the score multiplier (up to x4).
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

Building WebGL and Android: see [docs/build.md](docs/build.md).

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

Last full run (Unity 6000.3.29f1, Windows): EditMode 1039 tests, 1037 passed, 2 skipped (long simulations that only run when selected), 0 failed, about 2.5 minutes. PlayMode 566 tests, 524 passed, 42 skipped (screenshot and measurement tests that only run when selected), 0 failed, about 12 minutes.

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

Zefi Skies, gökyüzünde süzülen üç şeritli bir yolda koşulan, pastel renkli ve piksel görünümlü bir sonsuz koşu oyunudur (Unity 6). Beş biyom, vagon üstü rotalar, katlanan çarpanlı Fever, uçaktan düşen engeller ve Grumbo kovalaması içerir; sesler kodla üretilir. Proje bir prototiptir, hiçbir mağazada yayımlanmadı. Kod MIT lisanslıdır; üçüncü taraf ses ve yazı tipleri için CREDITS.md dosyasına bakın.
