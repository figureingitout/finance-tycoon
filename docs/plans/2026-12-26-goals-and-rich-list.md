# Goals, the rich list, and who decides in a business

Approved by Justin on 2026-12-26 as the first part of finishing version 1.0. Three requests from 2026-12-26 are part of it: plans in steps of 1, managers who ask first, and an owner's menu that gives and lends money.

## Ways to play

Chosen when a run starts, saved with it, never changed.

- **Money goal**: reach a net worth, optionally hold it for 30, 90 or 365 days. The result is the day it was reached. The run goes on afterwards.
- **Years**: the result is the net worth and the place in the world on the last day.
- **Sandbox**: no goal. Starting cash, surprises, and how kind everyday life is can be changed. Markets are the same at every level.

`GameWorld.Goal` decides once, and the result never changes after that. Best runs are kept per way to play in a file next to the saves (`RecordBook`), also after a run is deleted. Runs where the owner's menu was used do not count. Titles and achievements unlock nothing.

## The rich list

50 people from up to 30 families (`content/eras/modern/people.json`). Founders and families hold real parts of listed companies, counted among the shares everyone else holds, so prices, splits, takeovers and bankruptcies move their fortunes. The rest of their wealth grows a little and follows the market a little. People grow old, die, and leave their fortune to heirs after estate tax. The place of everyone below the list comes from a fixed table of how many people have how much.

All names are made up. They are part of the lawyer review before release.

## Who decides

Every business and bank has one of three settings: only the owner, the manager after asking (the default for what you buy or start), or the manager alone. A suggestion waits until it is answered or the next quarter brings a new one. Nobody takes over from an owner who does nothing, also not at a listed company. Businesses from older saves ask from now on.

Plans move in steps of 1. Holding a button repeats it.

## The owner's menu

Gives a person new money, or lends it with nothing behind it over ten years. Test builds only. Each step needs a reason, is logged, and works once per game day. Gifts do not move inflation.

## Checks

- `tycoon goals`: simple computer players work toward the goals. None may reach a million within 5 years, most must within 30, and neither saving nor owning businesses may leave the other far behind.
- `tycoon rich`: the list over 40 years stays believable.
- `GoalTests`, and tests for asking managers in `FirmTests`, `BankTests`, `PageTests` and `OwnerTests`.

Saves are format 13.

## Not in this part

Weekly goals, public reputation and giving, and starting over with a badge.
