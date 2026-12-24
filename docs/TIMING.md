# When things move and sound: Langrisser II against the PC version

All times are pictures of 1/60 s. "Original" was timed in the running Saturn program (yabause, function entries and exits
hooked), "PC" with the script verb `times`. Both started from the same scene.

## Rules of the original

- `wait_frames(n)` lasts n - 1 pictures. A loop with `wait_frames(2)` runs once a picture.
- `fade_in(n)` and `fade_out(n)` take 8n pictures, plus 1 or 2 until the next thing happens.
- Loading from the disc is **not** copied. Where the program itself waits, the PC version waits just as long.

## Pictures from voice to voice, opening of scenario 1

| Original | PC | |
|---|---|---|
| 77 | 77 | |
| 311 | 315 | |
| 214 | 218 | |
| 235 | 234 | |
| 486 | 443 | the music changes; the original loads for about 45 |
| 480 | 479 | |
| 86 | 88 | |
| 190 | 192 | |
| 326 | 280 | the music changes; the original loads for about 45 |
| 264 | 264 | |
| 88 | 90 | |
| 255 | 256 | |
| 94 | 97 | |
| 254 | 256 | |
| 96 | 97 | |
| 255 | 256 | |

## Single things

| What | Original | PC before | PC now |
|---|---|---|---|
| Speaker changes, beyond the speech itself | | 23 to 29 too long | same |
| View moved by an event | 5 | 8 to 19 | 4 or 5 |
| Pause between cursor and walk in an event | 11 | 0 | 11 |
| Music changed by an event | 22 and loading | 0 | 22 |
| A commander, then each of his soldiers appears | 8, 5 | | 8, 5 |
| SCENARIO banner / turn banner | 120 / 121 | 126 | 120 / 121 |
| Player's cursor, pictures a cell (cancel held) | 6 (3) | 3 | 6 (3) |
| Key repeat in menus: first, then every | 12, 10 | by the system | 12, 10 |
| Black before / after a fight | 22 / 9 | | 22 / 9 |
| Settlement darkens to half | at once | 16 | at once |
| Between the deaths of several | 10 | 9 to 11 | 10 |

After Sleep, Mute, Quick, Resist, Decline, Charm and Zone the original says what became of each target
(0x060187B8 to 0x06018C48); the PC version did not:

| | Sound | Sign |
|---|---|---|
| Sleep or Mute withstood | 21 | MISS for 120 pictures |
| Charm or Zone withstood | none | MISS for 120 pictures |
| Sleep works | none | a Z that rises a dot every 2 pictures, for 112 |
| Mute, Quick, Resist work | 51 | none |
| Decline works | 22 | none |

## Different on purpose

The way into fights, the scenery of fights, fast viewing, music that goes on when the sides change, 5 pictures a letter for the
goddess, and the speaker brought near the middle of the view.

## Measuring

- PC: `--headless --fixed-fps 60 -- --plain --script "open; times FILE; settle; quit"`. `open` or `start` has to come first.
  While `times` runs, voices last their length in pictures, so that the result does not depend on the computer's speed.
- Original: a yabause library that is driven from Python, without a window. It is not part of this repository.
- In the code: `Pace.Pictures(node, n)` waits for n pictures at any refresh rate.
