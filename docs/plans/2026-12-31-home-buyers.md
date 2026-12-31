# 0.35.0: the same people buy and sell homes and buildings

**Asked by the owner:** the traders of 0.34.0 should do the same with homes. Somebody buys their first flat, a fund buys office
towers, and the player deals with both.

## Who owns what

`HomeBuyers` keeps the lots that belong to a private investor or a hedge fund: whose it is, since when, what it cost, and the
sign in front of it if there is one. Each kind of private investor has a style in `content/eras/modern/investors.json` (`lots`):
how many of them own any, how many at most, what they can pay, what they look for (a home, a city where prices rise, a city
where they are low, or rent), and when they sell. Hedge funds have a number of large buildings they like to own.

All other lots belong to nobody known by name, as before.

## Rules that must hold

- Their property is counted apart from what they have at their brokers. No money of the books moves when they deal with somebody
  outside the game. When they deal with the player, the player's money goes through the outside account, as in every sale before.
- A lot has one owner. What the player, a rival, a business or a bank owns is never on their list, nor is a lot with an auction
  or a building site.
- They use their own random numbers and never look at the whole map in one day.
- Their buying and selling pulls the prices of a city, but only a little: never more than 0.3% a month.
  The checks of the property market (`tycoon cities`, `landlords`) must pass as before.
- Somebody who has to sell (heavy losses at the stock market, falling prices) asks less and takes less. How much less has a limit,
  so that buying from them and selling at once never pays.
- Whoever gives up, and a fund that closes, leaves their buildings, and their offers to the player end.

## What the player sees

- On a listing: who sells it and why, what they paid and when.
- Another buyer can get a home while the player haggles over it, win an auction, or make an offer for a building of the player's.
- Every city shows who bought and sold there last. A message says when a home on the saved list is gone.
- The page of an investor or a fund shows the homes and buildings they own.

## Old games

Save format 29. A game from before gets its owners when it is opened. They have had their homes for years by then.
