using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Businesses that own something: whose money pays, what a business holds, and who holds the business.</summary>
    internal sealed class GroupScreens
    {
        private readonly ScreenKit _kit;

        public GroupScreens(ScreenKit kit) { _kit = kit; }

        /// <summary>The buildings of a casino, and where they stand.</summary>
        public void AddGrounds(Page page, FirmView firm)
        {
            foreach (LotQuote lot in firm.Grounds.GetRange(0, Math.Min(MostGrounds, firm.Grounds.Count)))
                page.Add("ground " + lot.Number, new RowItem { Icon = "property", Title = (lot.Works >= Fix.Zero ? "Building site in " : "In ") + lot.City, Detail = lot.Town + (lot.Works >= Fix.Zero ? "\nOpens on " + lot.Ready.Words : ""), Tap = EstateScreens.ToCasinoDoor(_kit, lot) });
            if (firm.Grounds.Count > MostGrounds) page.Text("more-grounds", "And " + (firm.Grounds.Count - MostGrounds) + " more on the map.");
        }

        private const int MostGrounds = 6;

        // ---- Whose money ------------------------------------------------------------------------------------

        /// <summary>Lets the player choose between their own money and that of their businesses. Shows nothing if there is no choice.</summary>
        /// <returns>The business that pays, or null for the player.</returns>
        public static async Task<FirmQuote?> AddPayersAsync(Page page, ScreenKit kit, string title, int chosen, Action<int> choose, Func<FirmQuote, bool>? fits = null, Func<FirmQuote, string>? problem = null, bool withFund = false)
        {
            List<FirmQuote> mine = new List<FirmQuote>((await kit.Game.GetFirmsAsync()).Mine);
            FirmQuote? fund = withFund ? await FundAsync(kit) : null;
            if (fund != null) mine.Insert(0, fund);
            FirmQuote? payer = mine.Find(firm => firm.Number == chosen);
            List<FirmQuote> shown = fits == null ? mine : mine.FindAll(firm => firm.Number == chosen || firm == fund || fits(firm));
            if (shown.Count == 0) return null;
            var chips = page.Add("payer", new ChipsItem { Title = title });
            PageButton own = PageButton.Do("Me", title + ": me", () => { choose(0); return ""; });
            own.Selected = payer == null;
            chips.Choices.Add(own);
            foreach (FirmQuote firm in shown)
            {
                int number = firm.Number;
                PageButton chip = PageButton.Do(firm.Name, title + ": " + firm.Name, () => { choose(number); return ""; });
                chip.Selected = payer == firm;
                chips.Choices.Add(chip);
            }
            if (payer == null) return null;
            if (payer == fund)
            {
                page.Text("payer-means", payer.Name + ", your hedge fund, has " + Words.Money(payer.Cash) + " free.");
                return payer;
            }
            string why = problem == null ? "" : problem(payer);
            page.Text("payer-means", why.Length > 0 ? why : payer.Name + " has " + Words.Money(payer.Cash) + " in the bank.", why.Length > 0 ? Tone.Warning : Tone.Quiet);
            return payer;
        }

        /// <summary>The player's hedge fund in the shape of a business, or null.</summary>
        private static async Task<FirmQuote?> FundAsync(ScreenKit kit)
        {
            OwnFundView fund = await kit.Game.GetOwnFundAsync();
            return fund.Exists && !fund.IsClosing ? new FirmQuote { Number = GameWorld.FundNumber, Name = fund.Name, Cash = fund.Portfolio.FreeCash } : null;
        }

        // ---- Money for an order -----------------------------------------------------------------------------

        /// <summary>What is at the broker and in the bank, and a button for what an order still needs.</summary>
        /// <param name="needed">What the order needs, or zero while nothing is typed.</param>
        /// <param name="free">What the broker would let it use now.</param>
        public static void AddTopUp(Page page, ScreenKit kit, Money needed, Money free, Money bank)
        {
            Money missing = Money.FromCents((needed - free).Cents <= 0 ? 0 : ((needed - free).Cents + 99) / 100 * 100);
            bank = Money.Max(Money.Zero, bank);
            PageButton other = kit.Sheet("Move another amount", "Move money between your bank and your broker", "money");
            if (missing <= Money.Zero)
            {
                other = kit.Sheet("Move money", "Move money between your bank and your broker", "money");
                page.Add("bank", new RowItem { Icon = "savings", Title = "In your bank account", Detail = "Only money at your broker buys investments", Value = Words.Money(bank), Tap = other });
                return;
            }
            bool enough = bank >= missing;
            var card = page.Add("top-up", new CardItem
            {
                Kind = CardKind.Step, Title = "Your broker needs " + Words.Money(missing) + " more for this", Detail = "You have " + Words.Money(bank) + " in the bank." + (enough ? "" : bank > Money.Zero ? " That is not enough for the whole order." : ""),
            });
            Money moves = enough ? missing : bank;
            if (moves > Money.Zero) card.Actions.Add(kit.Act("Move " + Words.Money(moves), "Move " + Words.Money(moves) + " from the bank to your broker", new MoveBrokerageCash(moves, true), ButtonStyle.Main));
            if (bank > Money.Zero) card.Actions.Add(other);
        }

        // ---- What a business holds --------------------------------------------------------------------------

        /// <summary>The part of a business's page about what it owns and who owns it.</summary>
        public void AddOwning(Page page, FirmView firm)
        {
            string about = firm.Quote.Number.ToString(CultureInfo.InvariantCulture);
            page.Heading("What it owns");
            page.Add("firmshares", new RowItem { Title = "Shares, funds and bonds", Detail = firm.Shares == Money.Zero ? "It can invest its own cash" : "Bought with its own cash", Value = firm.Shares == Money.Zero ? "" : Words.Money(firm.Shares), Tap = _kit.Go("Open", "Open its shares, funds and bonds", "firmshares:" + about) });
            foreach (FirmQuote owned in firm.Owned) AddFirm(page, _kit, "owned " + owned.Number, owned);
            if (firm.Owned.Count == 0) page.Text("owned-none", "It owns no other business. It can buy or start one, and you can put one of yours under it.");
            page.Actions("owned-more", _kit.Go("Buy a business", "Buy a business with its money", "firms"), _kit.Go("Start one", "Start a business with its money", "founding"));
            page.Heading("Who owns it");
            page.Add("firmowner", new RowItem { Title = firm.Quote.Holder.Length == 0 ? "You" : firm.Quote.Holder, Detail = firm.Quote.Holder.Length == 0 ? "It can go under another business or into a trust" : "You run it, and its payouts go there", Tap = _kit.Go("Change", "Change who owns " + firm.Quote.Name, "firmowner:" + about) });
        }

        public static void AddFirm(Page page, ScreenKit kit, string key, FirmQuote firm) => page.Add(key, new RowItem
        {
            Icon = firm.Bills > Money.Zero || firm.IsStopped ? "alert" : "", Title = firm.Name, Detail = firm.Kind + " in the " + firm.Region, Value = Words.Money(firm.Worth),
            Note = Words.Money(Words.Size(firm.LastProfit)) + (firm.LastProfit < Money.Zero ? " lost" : " profit") + " last quarter", NoteTone = Words.ToneOf(firm.LastProfit), Tap = kit.Go("Open", "Open " + firm.Name, "firm:" + firm.Number),
        });

        private async Task<FirmView?> FindAsync(Page page, string number)
        {
            FirmView? firm = int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out int wanted) ? await _kit.Game.GetFirmAsync(wanted) : null;
            page.Title = firm?.Quote.Name ?? "Business";
            if (firm != null && firm.Quote.Mine) return firm;
            page.Text("gone", "You do not own this business any more.");
            page.Actions("others", _kit.Go("See others", "See businesses for sale", "firms"));
            return null;
        }

        public async Task AddSharesAsync(Page page, string number)
        {
            FirmView? firm = await FindAsync(page, number);
            if (firm == null) return;
            page.Subtitle = "Shares, funds and bonds";
            PortfolioView held = await _kit.Game.GetPortfolioAsync(firm.Quote.Number);
            Money gain = Money.Zero;
            foreach (PositionView position in held.Positions) gain += position.Gain;
            page.Add("worth", new HeroItem { Label = "Worth now", Value = Words.Money(firm.Shares), Change = held.Positions.Count == 0 ? "" : Words.Money(Words.Size(gain)) + (gain < Money.Zero ? " loss" : " gain"), ChangeTone = Words.ToneOf(gain), Note = Words.Money(firm.Cash) + " in its bank account" });
            page.Text("about", "It pays with its own cash, and the gains, losses and dividends are part of its results. If it has unpaid bills, shares are sold for them.", Tone.Normal);
            if (firm.Quote.WhyNoShares.Length > 0) page.Text("why-not", firm.Quote.WhyNoShares, Tone.Warning);
            if (held.Positions.Count > 0) page.Heading("What it holds");
            foreach (PositionView position in held.Positions)
            {
                QuoteView quote = position.Quote;
                page.Add("position " + quote.Id, new RowItem
                {
                    Title = quote.Name, Detail = Words.Units(position.Shares, quote) + " at " + Words.Price(quote.Price, quote), Value = Words.Money(position.Value), Note = Words.Money(Words.Size(position.Gain)) + (position.Gain < Money.Zero ? " loss" : " gain"), NoteTone = Words.ToneOf(position.Gain),
                    Tap = _kit.Go("Open", "Open " + quote.Name, "company:" + quote.Id),
                });
            }
            if (held.Positions.Count == 0) page.Text("none", "Nothing yet. Open a company, fund or bond on the market, tap Buy, and choose " + firm.Quote.Name + " to pay.");
            if (held.Orders.Count > 0) page.Heading("Waiting orders");
            foreach (OrderView order in held.Orders) PortfolioScreens.AddOrder(page, _kit, order, firm.Quote.Number);
            page.Actions("find", _kit.Go("Open the market", "Open the market", "market", ButtonStyle.Main));
            page.Text("limits", "A business cannot sell short, borrow from the broker, or trade futures and currencies.");
        }

        // ---- Who holds it -----------------------------------------------------------------------------------

        public async Task AddOwnerAsync(Page page, string number)
        {
            FirmView? firm = await FindAsync(page, number);
            if (firm == null) return;
            int id = firm.Quote.Number;
            string name = firm.Quote.Name;
            page.Subtitle = "Who owns it";
            page.Add("now", new HeroItem { Label = "Belongs to", Value = firm.Quote.Holder.Length == 0 ? "You" : firm.Quote.Holder, Note = "Worth " + Words.Money(firm.Quote.Worth) });
            page.Text("about", firm.Quote.Parent != 0 ? "What " + name + " pays out goes to " + firm.Quote.Holder + ", and its losses can pull that business down too. You still decide everything."
                : firm.Quote.Trust != 0 ? "What " + name + " pays out goes to the trust. It passes on to your children without estate tax, and lenders cannot take it. You still decide everything."
                : "You can put it under another business you own, or give it to a family trust. You go on deciding everything. Only the money goes another way.", Tone.Normal);
            if (firm.Above.Length > 0)
            {
                page.Heading("Take it out");
                bool trust = firm.Quote.Trust != 0;
                if (firm.WhyNotUp.Length > 0) page.Text("up-problem", firm.WhyNotUp);
                else
                {
                    page.Text("up-means", trust ? "It becomes yours again. Nothing is taxed now, and from then on it counts as your own." : "For tax, this counts as if " + firm.Quote.Holder + " had sold it at today's value and paid the money out to " + firm.Above + "." + (firm.GainInside > Money.Zero ? " It gained " + Words.Money(firm.GainInside) + " since it was bought." : ""));
                    page.Actions("up", trust ? _kit.Act("Take it out", "Take " + name + " out of the trust", new MoveFirm(id, 0)) : _kit.Risky("move_firm_up", "Hand it to " + firm.Above, "Hand " + name + " to " + firm.Above, new MoveFirm(id, 0)));
                }
            }
            if (firm.Quote.Parent != 0) return;
            List<HolderChoice> businesses = firm.Holders.FindAll(item => item.Number > 0), trusts = firm.Holders.FindAll(item => item.Number < 0);
            page.Heading("Put it under another business");
            foreach (HolderChoice item in businesses)
                page.Add("under " + item.Number, new RowItem { Title = item.Name, Detail = item.Problem.Length > 0 ? item.Problem : "Its payouts would go there, free of tax in between", Tap = item.Problem.Length > 0 ? null : _kit.Risky("move_firm", "Choose", "Put " + name + " under " + item.Name, new MoveFirm(id, item.Number)) });
            page.Text("under-means", businesses.Count == 0 ? "You need a second business for this." : "Nothing is sold, so there is no tax now. The money it earns can then grow the other business without passing through you. Taking it out again later is taxed.");
            if (firm.Quote.Trust != 0) return;
            page.Heading("Give it to a family trust");
            foreach (HolderChoice item in trusts)
                page.Add("trust " + -item.Number, new RowItem { Icon = "savings", Title = item.Name, Detail = item.Problem.Length > 0 ? item.Problem : item.GiftTax > Money.Zero ? "Gift tax now: " + Words.Money(item.GiftTax) : "No gift tax now", Tap = item.Problem.Length > 0 ? null : _kit.Risky("give_firm", "Give", "Give " + name + " to " + item.Name, new MoveFirm(id, item.Number)) });
            page.Text("trust-means", trusts.Count == 0 ? "A trust holds a business for your children. Set one up first." : "It counts as a gift of " + Words.Money(firm.Quote.Worth) + ". You cannot take it back.");
            if (trusts.Count == 0) page.Actions("trusts", _kit.Go("Family trusts", "Open family trusts", "trusts"));
            page.Text("note", "Simplified for the game. Not legal or tax advice.");
        }
    }
}
