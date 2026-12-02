# Credits

The source code is MIT licensed (see `LICENSE`). The third-party assets below keep their own licenses.

## Sound and music

In the game, sound effects are synthesized in code (`Assets/Scripts/Audio/SfxSynth.cs`, `CoinSynth.cs`, `ChaserSynth.cs`).
The only clip used in builds is the music loop. The sound-effect clips in `Assets/Audio/Sfx` are not referenced by
the game build; they are kept for tests and the editor preview tool.

Every file under `Assets/Audio` is listed here (`Assets/Tests/EditMode/Audio/CreditsTests.cs` checks that each file name
appears in this document). All of them are CC0 1.0 (public domain dedication); attribution is not required, but the
creators are credited with thanks. The project files are byte-identical to the downloaded originals.

| Project file | Original file | Creator | Source | License |
|---|---|---|---|---|
| `music_main.mp3` | 512340__mistermender__upbeat-loop.mp3 ("Upbeat loop") | mistermender | https://freesound.org/people/mistermender/sounds/512340/ | CC0 1.0 |
| `sfx_coin.wav` | 878311__qvantor__8-bit-bonus-pickup.wav | Qvantor | https://freesound.org/people/Qvantor/sounds/878311/ | CC0 1.0 |
| `sfx_gameover.wav` | 878327__qvantor__8-bit-game-over.wav | Qvantor | https://freesound.org/people/Qvantor/sounds/878327/ | CC0 1.0 |
| `sfx_fever_start.wav` | 878622__qvantor__secret-found.wav | Qvantor | https://freesound.org/people/Qvantor/sounds/878622/ | CC0 1.0 |
| `sfx_record.wav` | 878610__qvantor__win-jingle.wav | Qvantor | https://freesound.org/people/Qvantor/sounds/878610/ | CC0 1.0 |
| `sfx_whoosh.wav` | 449996__djt4nn3r__whoosh_short_mid.wav | DJT4NN3R | https://freesound.org/people/DJT4NN3R/sounds/449996/ | CC0 1.0 |
| `sfx_fever_end.ogg` | Digital Audio pack, `lowDown.ogg` | Kenney (kenney.nl) | https://kenney.nl/assets/digital-audio | CC0 1.0 |
| `sfx_powerup.ogg` | Digital Audio pack, `powerUp1.ogg` | Kenney (kenney.nl) | https://kenney.nl/assets/digital-audio | CC0 1.0 |
| `sfx_jump.ogg` | Digital Audio pack, `phaseJump1.ogg` | Kenney (kenney.nl) | https://kenney.nl/assets/digital-audio | CC0 1.0 |
| `sfx_click.ogg` | Interface Sounds pack (1.0), `click_001.ogg` | Kenney (kenney.nl) | https://kenney.nl/assets/interface-sounds | CC0 1.0 |

Note: some Kenney files carry older embedded title tags (for example `lowDown.ogg` is tagged "twobop" and
`phaseJump1.ogg` is tagged "jump1"). The files were matched to the pack by checksum, so the file names above are correct.

License text: https://creativecommons.org/publicdomain/zero/1.0/

## Fonts

| Font | Designer | Source | License |
|---|---|---|---|
| Pixelify Sans (`Assets/Fonts/Resources/PixelifySans.ttf`, Google Fonts variable version; **modified: Z and E glyphs**, all other glyphs unchanged; file renamed) | Stefie Justprince, The Pixelify Sans Project Authors (https://github.com/eifetx/Pixelify-Sans) | https://github.com/google/fonts/tree/main/ofl/pixelifysans | SIL Open Font License 1.1, no Reserved Font Name. Full text: `Assets/Fonts/Resources/OFL.txt` |
| Silkscreen (`Assets/Fonts/Resources/Silkscreen-Regular.ttf`, unmodified; used for score, coin and multiplier digits) | Jason Kottke, The Silkscreen Project Authors (https://github.com/googlefonts/silkscreen) | https://github.com/google/fonts/tree/main/ofl/silkscreen | SIL Open Font License 1.1, no Reserved Font Name. Full text: `Assets/Fonts/Resources/OFL-Silkscreen.txt` |

Pixelify Sans modification: the `Z` and `E` glyphs were redrawn on the font's 5x7 pixel grid so the menu title
"Zefi Skies" and the "Exit" button read clearly (the original `Z` looked like the digit `2`, the original `E` like `ɛ`).
Only the outlines and weight deltas of these two glyphs changed (accented composites such as `É` and `Ž` use them).
OFL 1.1 permits modified versions; there is no Reserved Font Name, so the name is kept, and `OFL.txt` is included
unchanged. The patch script is `scripts/patch-pixelify-glyphs.py` (input: the original file from the Google Fonts repository).

## Everything else

Models, textures, shaders, the character and the world are made in this repository: meshes are built from code at
runtime, and the shaders in `Assets/Shaders` were written for this project. No other third-party art packages are included.
