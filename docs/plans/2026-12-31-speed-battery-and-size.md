# Version 0.33.0: speed, battery and size

The last of the five parts of polish picked on December 30, 2026. Nothing about the game changes, and saved games keep format 26.

## Battery

- `Frames.cs`: Unity draws ten pictures a second while nothing moves, thirty while rain or snow falls, and sixty while a finger is on the screen, for three seconds after it, and while anything is animated. Whatever moves says so itself (`Frames.Smooth`). New words and numbers are drawn at once. Touches are still looked at sixty times a second.
- A new animation must call `Frames.Smooth`, or it will look jerky. `ViewDrawer.Animate` and `MapView.Step` do so already.

## Size

- Since 0.27.1 `SoftEdges` squeezes all pictures but the photos itself, as ASTC 6x6, because Unity leaves most of them as they are whatever their import settings say. Compared with the originals: 41 to 42 dB, no visible difference at three times the size. Here lights, snow and leaves go to ASTC 8x8.
- `iphone.yml` prints how large the app is to download and on the phone, and what is largest in it.

## Speed

- Opening a saved game no longer makes up two years of past prices that the save replaces a moment later (`GameWorld._awaitsSave`), and long rows of numbers are copied less often (`StateSync.Row`). The made-up past of the goods stays, because games from before there was freight (format 5) still use a part of it.
- While one screen is put together, each of the large views is only worked out once (`LocalGameService.BeginLook`).

## Checks

- Every sample save of all 26 formats opens to exactly the same state as before, and nine days later still has the same state.
- `tycoon speed content/eras/modern --only-pages 1` opens the newest sample save a few times, then measures how long each page takes and how much memory it uses.
