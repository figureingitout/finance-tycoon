# Milestone (d): finished screens, portfolio, first-time guide, time away

**Goal:** the plain test screens become the finished app in the approved gray and blue look, with a portfolio, a trade journal, an optional guide for newcomers and a summary of time away.

**Spec:** Justin's brief (UI/UX, Onboarding and help, Offline play, Trading) and the design doc. Approved on 2026-12-25 with three defaults: upright iPhone with charts that can turn sideways and no iPad layout in 1.0; Apple's own crash reports, with play statistics kept on the phone; "Finance Tycoon" is a working title.

## How it is built
- `src/Screens` describes a screen as a `Page` of plain items (a big figure, a row, a grid, a chart, a button). Tests tap these without a phone.
- `src/Screens/Layout` turns a page into a tree of boxes and text for a given width, text size and color choice. It is the only place that decides sizes and spacing.
- Two small drawers show that tree: `app/Unity` on the phone, and `tycoon screens` as web pages for pictures. Both use the same flexbox rules, so a picture shows what the phone will.
- `content/guide` holds all help text: glossary, screen explanations, tips, first steps and warnings. The pack checker covers it.
- `RunRecord` in `src/Service` keeps what the simulation does not need: net worth by day, news and trade notes. It is saved with the run and never changes the game's fingerprint.
- `DeviceSettings` in `src/Service` keeps choices that belong to the phone: tips, warnings, colors and play statistics.

## Where everything is
| Tab | Holds |
| --- | --- |
| Market | All companies, one company, ordering, the economy |
| Portfolio | Net worth, home, first steps, what is coming up, shares, orders, history, journal, moving money |
| Property | The player's home and moving. Buying property comes in (g) and the page says so |
| Companies | The share of each company the player owns, and side businesses. Running companies comes in (f) |
| News | For you, economy, companies |
| Profile | Work, study, daily life, savings and debts, taxes, help, settings, runs. Credit report comes in (e) |

## Rules
- Nothing in the guide locks anything. Every tip, first step and warning can be skipped or turned off.
- Up and down always have a sign or an arrow. Color alone never carries meaning.
- No fixed screen sizes. Text follows the iPhone's text size, and rows stack when it is large. Touch targets are at least 44 points.
- VoiceOver reads each row as one sentence, says what a button does, and reads charts as text.
- Help text is written for someone who has never bought a share. No wording may promise a profit or read as advice.
- The time-away rule is a setting, explained next to its switch and in the guide.

## Not in this milestone, on purpose
- Home screen widgets, iPhone notifications and price alerts are in the brief without a milestone. Alerts inside the app come now. The rest needs its own Apple extension, so it is proposed for (m), and Justin is asked at the end of this milestone.
- Finding, buying or running property and companies: (f) and (g). Credit report: (e).

## Tests
- Every button on every page does something or says why not, over several years of play.
- Every major screen has an explanation, and every term used on a page is in the glossary.
- The layout never puts a touch target under 44 points or text under 11 points, at every text size and at iPhone 12 mini width.
- Every color pair used for text passes 4.5 to 1 contrast. Up and down stay apart in the three common kinds of color blindness.
- The journal's review matches trades worked out by hand, including splits and short sales.
- The time-away summary matches the account before and after, and each line opens the right page.
- Saves from (a), (b) and (c) still open.
