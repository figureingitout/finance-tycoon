# Bricks & Tickers

An offline finance tycoon and life sim for iPhone, in development.

Everything here is a game. **It is not financial advice.** All companies and people are fictional.

Copyright Justin Miller. All rights reserved. The code is public to read, but no license to reuse it is granted.

## How it fits together

| Folder | What it does |
| --- | --- |
| `src/Sim.*` | The simulation. Plain C#, whole-number math, no Unity. The same seed and commands give the same game on every device. |
| `src/Service` | The only door between screens and the simulation, plus saves and replay files. |
| `src/Charts`, `src/Screens` | Every screen and chart, described without Unity, so the phone app and the tools show the same thing. |
| `src/Content`, `content/` | Era packs, the help texts and first steps, and the checker that refuses broken ones. |
| `art/` | Scripts that make the 3D pictures and the sounds. |
| `src/AdminTools` | The owner's menu: run the Central Bank, taxes, companies and events by hand, with a log. In test builds only. |
| `app/Unity` | The iPhone app. Unity 6000.3.28f1. |
| `tools/Cli` | Checks packs, plays thousands of games and simulated lives, tries to cheat the stock market, replays saved runs and draws charts. |

## Try it

With the .NET 10 SDK:

```
dotnet test tests/Tycoon.Tests
dotnet run --project tools/Cli -c Release -- run content/eras/modern
dotnet run --project tools/Cli -c Release -- lives content/eras/modern
dotnet run --project tools/Cli -c Release -- market content/eras/modern
dotnet run --project tools/Cli -c Release -- screens content/eras/modern out
node tools/shoot-screens.js out
dotnet run --project tools/Cli -c Release -- help
```

The `screens` command writes every screen as a web page. The script after it needs Playwright and takes pictures of them.

To play in the Unity editor, open `app/Unity`, choose Tycoon > Prepare for Play, then press Play.

The **iPhone build** workflow is started by hand from the Actions tab and needs the secrets it lists.
