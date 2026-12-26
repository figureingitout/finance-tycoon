# Company stories

Approved by Justin on 2026-12-25: rumors, scandals and takeover fights that unfold over weeks. Big moves get a reason to read, judge and bet on. News must never be free money, and swings do not get bigger.

## Rules

**A story** has a kind (14 of them, in `content/eras/modern/stories.json`), a first headline, two or three hints 6 to 20 days apart, and an end. Whether it ends well is decided on the first day and stays hidden. An ordinary company has about one a year.

**The price** holds what the crowd expects: the chance of a good end times what a share is worth then, plus the same for a bad end. It moves the same morning as the headline, also for the second of two rivals. So the average trade on a story earns nothing.

**The edge** is small and has to be read:
- Hints on paper are right 83% of the time, and the crowd counts on 75%. Loose talk is right 53% of the time, and the crowd counts on 61%. The words of a headline are the only sign of which one it is.
- Companies with a weak credit rating come out badly 12 points more often, and the crowd counts on 3. For strong ones the crowd is exactly right: most companies are strong, so even a gap of 2 points made buying every story beat holding by 8% a year.

**Takeovers** all begin as stories now. The number a year is the same as before.

**Days without news**: a share that moves 5% or more, or a market that moves 2.5%, gets a line at the close that says why, taken from what really moved it.

**The index** counts a company for at most 15%. One craze around a new giant could otherwise swing the whole market by 30% in a day, which already happened before stories.

## Checks

`tycoon market --from-trick 24` plays only the news tricks: buying every headline, selling every headline, buying takeover targets, reading carefully, and buying every story. A careful reader may beat holding by up to 10% a year, all others by 5%.

`StoryTests` checks that every story ends in time, is a fair bet at every price, that rivals mirror each other, and that a story survives a save.

## Files

- `Sim.Companies`: `StorySettings`, `Story`, `CompanyEngine.Stories`.
- `Sim.World`: `GameWorld.Deals` completes agreed takeovers, `GameWorld.Market` explains moves.
- `Service/StoryReader`, `Screens/StoryScreens`: the list and the part of a company's page. They never show how a story will end.
- Saves are format 12. Older games open without a story under way.
