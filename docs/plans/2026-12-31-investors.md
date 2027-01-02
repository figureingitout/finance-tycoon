# 0.34.0: thousands of investors, and a hedge fund of your own

**Asked by the owner:** as many AI traders as the game can take while it stays stable, from someone who trades for the first
time to giant hedge funds that move billions. The player can start and own a hedge fund too.

**Measured (60 days, a computer at work on other things):** 20,000 people look at the market 4,900 times a day and trade 5,600
times. An ordinary hour takes no longer than before, the busiest ones about twice as long. 10,000 people leave a wide margin for
an iPhone 12, and add about one megabyte to a save.

## Who there is

| Who | How many | How they trade |
| --- | --- | --- |
| Private investors | 10,000, each with a name, money and up to six holdings | One trader on the exchange acts for all of them, as a broker does for its customers. `Investors` keeps what belongs to whom. |
| Hedge funds | 40 | Each is a trader of its own that may sell short. `HedgeFunds` keeps their plans. |
| The nine large traders from before | 9 | As before: they keep prices sensible. |
| The player's hedge fund | up to 1 | Orders by hand, like a business that owns shares. |

Kinds of private investors are in `content/eras/modern/investors.json`: beginner, saver, meme chaser, swing trader, day trader,
dividend collector, value picker, professional. Each kind has what draws it to a share, when it gives up, and how often it looks.
People only see what a player sees too, except that value pickers and professionals guess what analysts think, with an error.

## Rules that must hold

- What the private investors own by their own count is what their trader owns on the exchange, minus a remainder of zero or more
  from splits, dividends and shares that end. The remainder is never below zero, and it is sold off.
- What the hedge funds saw in the morning is saved too. Without it a game that was opened again would go on differently that day.
- Money: savings come from the outside account and go back there. No money is made or lost anywhere else.
- They use their own random numbers. They only trade at once with whoever offers a price, so no order of theirs ever waits.
- One order is at most a fiftieth of a normal day in that share. A hedge fund trades at most a twelfth of an hour's trading.
- The checks of the market (`tycoon market`, `active`, `setups`) must pass as before. Following any of them must be no money machine.
- Whoever loses nearly everything stops, and a newcomer takes the place with fresh savings.
- All private investors together buy no more of a company once they own an eighth of it. That counts for savings put into what somebody owns already, too: without it they bought up small companies over the years (71% of one after six years).

## Old games

The new traders must come before the players' accounts in the exchange's list. `Exchange.MakeRoom(count)` moves everyone after
that place, their waiting orders, the keeper and the players' accounts. Save format 28.

## The player's hedge fund

- Can be started from $1,000,000 of net worth, with at least $250,000 of the player's own money in it.
- Investors bring money each month: more after good years, less after bad ones. They ask for it back after a fall of a fifth or more.
- The fund pays its owner 2% of its size a year and 20% of gains above its highest value ever. Office and staff cost money.
- It trades from the same order pages: the page asks which account an order is for, as with businesses that own shares.
- It can go under. The player's own money in it is lost first come, first served like everyone's, never more than that.

## Pages

- "Investors": how many there are, what they buy and sell today, the best of this year, the largest hedge funds, how each kind does.
- One investor or fund: what they own, their gain, their way of trading, their last trades.
- On a company: everyone who owns more than 5% of it, by name: people, hedge funds, the Central Bank, the player and the player's
  businesses, trusts and fund. One tap further: who traded it last, which funds bet on its fall, and how much of it is sold short.
- "Your hedge fund": size, investors, fees, results, starting and closing it.
