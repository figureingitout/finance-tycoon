# Businesses that invest (0.16.0)

**Goal:** a business can put its own cash into shares, funds, bonds and other private businesses, and a family trust can hold a business.

## Who holds a business
- `Firm.Owner` stays the person who decides. New: `Firm.Parent` (number of the business that owns it, 0 for none) and `Firm.Trust` (the trust's actor, -1 for none).
  `Firm.OwnerAccount` is where its payouts go: the person's, the parent's or the trust's bank account. So a person can run everything, and money only goes to whoever holds it.
- Only businesses held directly count in the person's worth, bankruptcy and estate. A held business counts inside its parent. A business in a trust counts in the trust.
- A person decides about at most 40 businesses in all. No circles, at most 4 levels.

## Money and tax
- A business with a parent or a trust always pays its own tax.
- Payouts from a held business are free of tax in a parent that pays its own tax. In one whose profit is the owner's income they count as income.
- Dividends of company shares: half is free of tax in a business that pays its own tax. Interest and fund payouts are taxed in full.
- Gains on shares and on sold businesses are profit of the quarter. Losses on them only count against such gains, now or later.
- Tax on the quarter so far is paid before a business is sold or closed, and its value is counted without that money.
- Early payouts in an owner-taxed business are only free up to this quarter's profit.

## Selling, closing, failing
- A buyer pays the uncertain part (82% to 104%, or 75% at once) on the business only. Cash, shares and debts count in full, so nobody earns by parking cash in a business for sale.
- What it owns goes along. Shares do not: they are sold first, on the exchange, so nobody can get around the price a big sale makes.
- Unpaid bills: shares are sold for what is needed. After 30 days all shares are sold. After 60 days its businesses are sold at a quick price, and only if that is not enough does it close.
- A loan with a promise for a held business is a promise of the parent. If the held business closes, the parent owes the rest, and that can pull it down.

## Trusts
- Giving a business to a trust is a gift at its value today: allowance, then exemption, then gift tax, as for money. Not while a personal promise stands behind its loan.
- The family goes on running it, but every payout goes to the trust, and only trust money can go in.
- Only a later generation can take it out again. No step-up for tax: the old cost stays.

## Shares
- Orders carry the number of the business that pays. Money moves by itself: from the business's bank account for an order, back every evening.
- No short sales, no loans from the broker, no futures or currencies for a business.
- Shares held through businesses count for control of a listed company, together with the person's own. A business can also make the offer to everyone.

## Not in this part
- Banks, lots and goods owned by a business; businesses bidding in share launches; moving a held business straight from one parent to another.

## Found while testing
- Businesses for sale showed a year without sales (since 0.5.0), because the rehearsal that builds their history counted them as not open yet. Asking prices were far too low. Existing games keep the businesses they have; the reports fill up as time passes.
- A business run by its owner without pay was worth more the moment somebody else bought it. The value now counts what a manager would cost.
- An owner could borrow, take the cash and leave an empty business behind. `FirmEngine.MostOut` limits what can be taken out to what is left after its debts, also for the quarterly payout.
- Orders, offers and purchases gained fields, so the fingerprints of the action log in older saves no longer matched. `CommandLog.Renew` writes new ones after the steps of `SaveMigrations`. The checksum of the file still shows any change.
- `tycoon groups` plays five ways of owning with random tricks and checks that no move makes money and that no way is much better than buying shares yourself.

## Also in 0.16.0, asked by Justin on 2026-12-27
- A page for ideas and problems in Settings. Notes go to a table that the app may only add to. They wait on the phone while it is offline and carry no name or address.
- New shares can be ordered from every place that names the company.
- The order page moves missing money from the bank to the broker with one button.
- The time of day stands next to the date on every screen.
- The player says if they are a man or a woman, and couples are always a man and a woman. Marriages in older games stay as they are.
