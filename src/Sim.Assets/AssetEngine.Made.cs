using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.Assets
{
    /// <summary>
    /// Funds that people made. They are worth what lies in them, like every other fund. What is inside only changes after the
    /// close, at the prices of that moment, and costs what it costs to trade that much. All of them together never own more than
    /// a small part of any company. Without that limit a fund could be worth more than there are shares to fill it with, and
    /// whoever moves the price of one tiny company could take any amount of money out of it.
    /// </summary>
    public sealed partial class AssetEngine
    {
        /// <summary>The price of one unit of a new fund, in ten-thousandths of a dollar.</summary>
        public const long FirstPrice = 250_000;
        private const int DepthPart = 5;

        /// <summary>What trading as much as a normal day's trade of a company costs, as a part of its normal day's move, and that move for a calm company.</summary>
        private static readonly Fix CostPerDay = Half, DayMove = Fix.Ratio(2, 100);
        private static readonly Fix HighestCost = Fix.Ratio(25, 100), MostLost = Fix.Ratio(90, 100), FundGap = Fix.BasisPoints(3);

        // Of a normal day's move of a calm company, what it shares with all others and what is its own.
        private static readonly Fix MoveTogether = Fix.Ratio(1, 100), MoveAlone = Fix.Ratio(17, 1000), GoldMove = Fix.BasisPoints(80), YieldMove = Fix.BasisPoints(6), LeastMove = Fix.BasisPoints(5);

        private readonly List<Fund> _made = new List<Fund>();
        private readonly Track _market = new Track();

        /// <summary>Every fund that a person made, also those that are gone, in the order they were made.</summary>
        public IReadOnlyList<Fund> Made => _made;

        /// <summary>What a dollar in the fund of the whole market grew to since the game began, with everything it paid out.</summary>
        public Fix MarketGrown => _market.Grown;

        /// <summary>Half the gap between the prices to buy and to sell a company's shares. Set by whoever runs the AI traders.</summary>
        public Func<int, Fix>? GapOf { get; set; }

        private Fund? MadeAt(int listing)
        {
            foreach (Fund fund in _made) if (fund.Listing == listing) return fund;
            return null;
        }

        /// <summary>Every fund on the exchange.</summary>
        public IEnumerable<Fund> All()
        {
            foreach (Fund fund in _funds) yield return fund;
            foreach (Fund fund in _made) if (fund.IsListed) yield return fund;
        }

        private void FollowMarket()
        {
            foreach (Fund fund in _funds)
            {
                if (fund.Settings.Kind != FundKind.Shares || fund.Settings.Multiple != 1 || fund.Settings.Sectors.Count > 0 || fund.Settings.Largest > 0) continue;
                fund.Track = _market;
                return;
            }
        }

        // ---- What may lie in them --------------------------------------------------------------------------

        /// <summary>Whether a fund may buy this now: shares of a healthy company, or a fund of gold or bonds.</summary>
        public bool MayHold(long listing)
        {
            if (listing < 0 || listing >= _exchange.Listings.Count) return false;
            if (_companies.At((int)listing) is Company company) return company.State == CompanyState.Listed && !company.InCourt;
            Fund? fund = FundAt((int)listing);
            return fund != null && fund.Made == null && fund.Settings.Multiple == 1 && fund.Settings.Kind != FundKind.Shares;
        }

        /// <summary>The price of something inside. A fund counts at what it is worth, because that is what its maker gets for it.</summary>
        private long InsidePrice(int listing) => listing < 0 ? 1 : FundAt(listing)?.Value ?? PriceOf(listing);

        private long BaseOfMade(Fund fund)
        {
            long total = 0;
            for (int i = 0; i < fund.Members.Count; i++) total = checked(total + fund.Amounts[i] * InsidePrice((int)fund.Members[i]));
            return total;
        }

        /// <summary>The part of a fund that one thing inside is now.</summary>
        public Fix PartOf(Fund fund, int member) => PartOf(fund, member, BaseOfMade(fund));
        private Fix PartOf(Fund fund, int member, long all) => Fix.Ratio(fund.Amounts[member] * InsidePrice((int)fund.Members[member]), Math.Max(1, all));

        /// <summary>What a fund with this mix would hold, as parts of all its money, before anything limits it.</summary>
        public List<(int Listing, Fix Part)> TargetsOf(Mix mix)
        {
            var targets = new List<(int Listing, Fix Part)>();
            var weights = new List<long>();
            long companies = 0, all = 0;
            int funds = 0;
            for (int i = 0; i < mix.Listings.Count; i++)
            {
                int listing = (int)mix.Listings[i];
                if (!MayHold(listing)) continue;
                bool isFund = _companies.At(listing) == null;
                long weight = mix.Way == MixWay.Own ? mix.Parts[i] : mix.Way == MixWay.BySize && !isFund ? Math.Max(1, SizeOf(listing)) : 1;
                if (mix.Way == MixWay.BySize && isFund) funds++;
                else companies += weight;
                all += weight;
                targets.Add((listing, Fix.Zero));
                weights.Add(weight);
            }
            for (int i = 0; i < targets.Count; i++)
            {
                int listing = targets[i].Listing;
                Fix part;

                // Gold and bonds have no size to compare with a company, so each gets an equal part, and companies share the rest.
                if (mix.Way != MixWay.BySize) part = Fix.Ratio(weights[i], all);
                else if (_companies.At(listing) == null) part = Fix.Ratio(1, targets.Count);
                else part = Fix.Ratio(weights[i], companies) * Fix.Ratio(targets.Count - funds, targets.Count);
                targets[i] = (listing, part);
            }
            return targets;
        }

        /// <summary>What it costs to buy or sell this many shares at once, as a part of their price: half the gap, and what the order itself does to the price.</summary>
        public Fix CostOf(int listing, long shares)
        {
            Company? company = listing < 0 ? null : _companies.At(listing);
            if (company == null) return listing < 0 ? Fix.Zero : FundGap;
            long normal = Math.Max(1, _exchange.Listings[listing].NormalVolume);
            Fix days = Fix.Ratio(Math.Min(shares, normal * 1_000), normal);
            return Fix.Min(HighestCost, Gap(listing) + company.Settings.Risk * DayMove * CostPerDay * FixMath.Sqrt(days));
        }

        private Fix Gap(int listing) => listing < 0 ? Fix.Zero : _companies.At(listing) == null ? FundGap : GapOf?.Invoke(listing) ?? Fix.Zero;

        /// <summary>How many more shares of a company one of these funds may own, with what it has already.</summary>
        private long RoomIn(int listing, Fund fund)
        {
            long most = WideMath.MulDiv(_exchange.Listings[listing].Shares, _settings.Makers!.MostOfCompany.Raw, Fix.Scale);
            foreach (Fund other in _made) if (other != fund && other.IsListed) most -= SharesIn(other, listing);
            return Math.Max(0, most);
        }

        // ---- How many shares lie in them -------------------------------------------------------------------

        /// <summary>Everything in the fund, in money.</summary>
        public Money WorthOf(Fund fund) => Exchange.Cost(Math.Max(1, fund.Core / Fund.Fine), _exchange.Listings[fund.Listing].Shares);

        /// <summary>What players have in it, and what everybody else has.</summary>
        public Money PlayersIn(Fund fund) => Exchange.Cost(fund.Value, Math.Max(0, _exchange.HeldByPlayers(fund.Listing)));
        public Money OthersIn(Fund fund) => Exchange.Cost(fund.Value, UnitsOfOthers(fund));
        private long UnitsOfOthers(Fund fund) => Math.Max(0, _exchange.Listings[fund.Listing].Shares - Math.Max(0, _exchange.HeldByPlayers(fund.Listing)));

        private static long SharesFor(Fund fund, int member, long units) => SharesFor(fund, member, Exchange.Cost(Math.Max(1, fund.CoreAtClose / Fund.Fine), units));
        private static long SharesFor(Fund fund, int member, Money worth) => WideMath.MulDiv(worth.Cents, fund.Amounts[member], Math.Max(1, fund.BaseAtClose / 100));

        /// <summary>
        /// Shares that other people's money in such a fund buys on the exchange. What its owner put in does not count. Otherwise
        /// they could push up a price with one hand and sell with the other.
        /// </summary>
        private long SharesForOthers(Fund fund, int company)
        {
            int at = fund.IsListed ? fund.Members.IndexOf(company) : -1;
            return at < 0 ? 0 : SharesFor(fund, at, UnitsOfOthers(fund));
        }

        /// <summary>
        /// What one unit is worth if the shares inside that somebody's own orders pushed count at the worse of two prices, before
        /// and after. Makers buy at the first and sell at the second, so pushing a price earns nothing here.
        /// </summary>
        public (long Low, long High) FairValueOf(Fund fund)
        {
            long value = fund.Value;
            bool pushed = false;
            foreach (long listing in fund.Members) pushed |= listing >= 0 && _exchange.Listings[(int)listing].PushedFrom != 0;
            if (!pushed || fund.Made == null) return (value, value);
            long now = 0, low = 0, high = 0;
            for (int i = 0; i < fund.Members.Count; i++)
            {
                int listing = (int)fund.Members[i];
                long price = InsidePrice(listing);
                bool isShare = listing >= 0 && _companies.At(listing) != null;
                now = checked(now + fund.Amounts[i] * price);
                low = checked(low + fund.Amounts[i] * (isShare ? _exchange.FairPrice(listing) : price));
                high = checked(high + fund.Amounts[i] * (isShare ? _exchange.FairPrice(listing, false) : price));
            }
            now = Math.Max(1, now);
            return (Math.Max(1, WideMath.MulDiv(value, low, now)), Math.Max(1, WideMath.MulDiv(value, high, now)));
        }

        // ---- What their makers do --------------------------------------------------------------------------

        /// <summary>Puts a new fund on the exchange. Nobody owns any of it yet.</summary>
        /// <param name="seed">The money it begins with.</param>
        /// <param name="cost">The part of that money that buying everything costs.</param>
        public Fund Make(string id, string name, string ticker, string about, Fix fee, ActorId owner, string house, GameDate born, Mix mix, Money seed, out Fix cost)
        {
            var fund = new Fund
            {
                Settings = new FundSettings { Id = id, Name = name, Ticker = ticker, About = about, Kind = FundKind.Own, Fee = fee, Price = FirstPrice },
                Made = new MadeFund { Owner = owner, House = house, Born = born, Mix = mix, MarketAtBirth = _market.Grown }, LastClose = _today, NextPayout = PayoutAfter(_today),
            };
            cost = Fill(fund, seed);
            fund.Track = fund.Made.Track;
            fund.Listing = _exchange.AddListing(FirstPrice, 1);
            _made.Add(fund);
            return fund;
        }

        /// <summary>What a fund would look like on its first day. It is not put on the exchange.</summary>
        public Fund Sketch(Mix mix, Money seed, out Fix cost)
        {
            var fund = new Fund { Settings = new FundSettings { Kind = FundKind.Own, Price = FirstPrice }, Made = new MadeFund { Mix = mix } };
            cost = Fill(fund, seed);
            return fund;
        }

        private Fix Fill(Fund fund, Money seed)
        {
            fund.Core = FirstPrice * Fund.Fine;
            Fix cost = Balance(fund, seed);
            fund.Core = fund.CoreAtClose = FirstPrice * Fund.Fine;
            Measure(fund);
            return cost;
        }

        /// <summary>Changes what belongs into a fund, from the next close on.</summary>
        public void Plan(Fund fund, Mix mix) => fund.Made!.Next = mix.IsSame(fund.Made.Mix) ? null : mix;

        public void SetFee(Fund fund, Fix fee) => fund.Settings.Fee = fee;

        /// <summary>What everyone gets for one unit when a fund ends: what is inside, at prices that nobody pushed, less what it costs to sell it all.</summary>
        public long LastValueOf(Fund fund)
        {
            Money all = WorthOf(fund);
            long whole = BaseOfMade(fund);
            Fix cost = Fix.Zero;
            for (int i = 0; i < fund.Members.Count; i++)
                cost += PartOf(fund, i, whole) * CostOf((int)fund.Members[i], SharesFor(fund, i, all));
            return Math.Max(1, WideMath.MulDiv(FairValueOf(fund).Low, (Fix.One - cost).Raw, Fix.Scale));
        }

        public void Finish(Fund fund)
        {
            fund.Made!.IsOver = true;
            fund.Made.Next = null;
            fund.Members.Clear();
            fund.Amounts.Clear();
            fund.Made.Months.Clear();
            fund.Made.MarketMonths.Clear();
            fund.Income = 0;
        }

        /// <summary>Everything that a person's funds are goes to somebody else, who keeps them running.</summary>
        public void HandOver(ActorId owner, string house)
        {
            foreach (Fund fund in _made)
            {
                if (!fund.IsListed || fund.Made!.Owner != owner) continue;
                fund.Made.Owner = new ActorId(-1);
                fund.Made.House = house;
            }
        }

        // ---- After each close ------------------------------------------------------------------------------

        private void CloseMade(GameDate today)
        {
            foreach (Fund fund in _funds) if (fund.Track == _market) _market.Count(fund.Core + fund.Income);
            foreach (Fund fund in _made)
            {
                if (!fund.IsListed) continue;
                MadeFund made = fund.Made!;

                // Gold and bond funds inside have just earned their interest and paid their fees.
                UpdateFund(fund);
                bool again = made.Next != null || fund.LastClose.Quarter != today.Quarter;
                long days = Math.Max(0, today.DayNumber - fund.LastClose.DayNumber);
                Fix fee = Fix.FromRaw(fund.Settings.Fee.Raw * days / DaysInYear);
                made.FeeDue += WorthOf(fund) * fee;
                fund.Core = Math.Max(1, fund.Core - WideMath.MulDiv(fund.Core, fee.Raw, Fix.Scale));
                long all = Math.Max(1, BaseOfMade(fund));
                int cash = fund.Members.IndexOf(Fund.Cash);
                if (cash >= 0) fund.Income += WideMath.MulDiv(fund.Core, (PartOf(fund, cash, all) * _macro.BaseRate).Raw * days, Fix.Scale * DaysInYear);
                fund.CoreAtClose = fund.Core;
                fund.BaseAtClose = all;
                fund.LastClose = today;
                if (made.Next != null)
                {
                    made.Mix = made.Next;
                    made.Next = null;
                }
                if (again) Balance(fund, WorthOf(fund));
                else KeepWithinLimit(fund);
                Measure(fund);
                made.Track.Count(fund.Core + fund.Income);
            }
        }

        /// <summary>On the first of the month, for the charts.</summary>
        public void NoteMonth(Fund fund)
        {
            MadeFund made = fund.Made!;
            made.Months.Add(made.Track.Grown.Raw);
            made.MarketMonths.Add((_market.Grown / made.MarketAtBirth).Raw);
            if (made.Months.Count > Track.MonthsKept)
            {
                made.Months.RemoveAt(0);
                made.MarketMonths.RemoveAt(0);
            }
            made.CameBefore = made.Came;
            made.WentBefore = made.Went;
            made.Came = made.Went = Money.Zero;
        }

        /// <summary>Buys and sells until the fund holds what its mix says, as far as the limit allows. Returns what it cost, as a part of the fund.</summary>
        private Fix Balance(Fund fund, Money all)
        {
            MadeFund made = fund.Made!;
            var listings = new List<int>();
            var parts = new List<Fix>();
            Fix used = Fix.Zero, idle = Fix.Zero;
            foreach ((int listing, Fix target) in TargetsOf(made.Mix))
            {
                Fix part = target;
                if (all > Money.Zero && _companies.At(listing) != null)
                {
                    Money most = Exchange.Cost(PriceOf(listing), RoomIn(listing, fund));
                    if (all * target > most) part = Fix.Ratio(most.Cents, all.Cents);
                }
                idle += target - part;
                used += part;
                listings.Add(listing);
                parts.Add(part);
            }

            long before = Math.Max(1, BaseOfMade(fund));
            Fix cost = Fix.Zero;
            for (int i = 0; i < listings.Count; i++)
            {
                int at = fund.Members.IndexOf(listings[i]);
                cost += CostOfChange(listings[i], at < 0 ? parts[i] : parts[i] - PartOf(fund, at, before), all);
            }
            for (int i = 0; i < fund.Members.Count; i++)
            {
                if (!listings.Contains((int)fund.Members[i])) cost += CostOfChange((int)fund.Members[i], PartOf(fund, i, before), all);
            }

            cost = Fix.Min(cost, MostLost);
            fund.Members.Clear();
            fund.Amounts.Clear();
            for (int i = 0; i < listings.Count; i++) Hold(fund, listings[i], parts[i]);
            if (used < Fix.One) Hold(fund, Fund.Cash, Fix.One - used);
            made.Idle = listings.Count == 0 ? Fix.One : Fix.Max(Fix.Zero, idle);
            fund.Core = fund.CoreAtClose = Math.Max(1, WideMath.MulDiv(fund.Core, (Fix.One - cost).Raw, Fix.Scale));
            fund.BaseAtClose = Math.Max(1, BaseOfMade(fund));
            return cost;
        }

        private Fix CostOfChange(int listing, Fix change, Money all)
        {
            if (listing < 0 || change == Fix.Zero) return Fix.Zero;
            bool buys = change > Fix.Zero;
            if (!buys) change = -change;
            long price = InsidePrice(listing);
            Fix cost = CostOf(listing, WideMath.MulDiv((all * change).Cents, 100, price));
            if (_companies.At(listing) != null)
            {
                // Whoever pushed a price away first does not get the shares, or rid of them, at that price.
                long fair = _exchange.FairPrice(listing, !buys);
                cost += Fix.Ratio(Math.Abs(fair - price), price);
            }
            return change * Fix.Min(Fix.One, cost);
        }

        private void Hold(Fund fund, int listing, Fix part)
        {
            if (part <= Fix.Zero) return;
            fund.Members.Add(listing);
            fund.Amounts.Add(Math.Max(1, WideMath.MulDiv(part.Raw, BasketScale, InsidePrice(listing))));
        }

        /// <summary>New money is spread over everything inside. Where that would be too much of a company, the rest of it waits as cash.</summary>
        private void KeepWithinLimit(Fund fund)
        {
            Money all = WorthOf(fund);
            long extra = 0;
            for (int i = 0; i < fund.Members.Count; i++)
            {
                int listing = (int)fund.Members[i];
                if (listing < 0 || _companies.At(listing) == null) continue;
                long has = SharesFor(fund, i, all), most = RoomIn(listing, fund);
                if (has <= most) continue;
                long keeps = WideMath.MulDiv(fund.Amounts[i], most, has);
                extra = checked(extra + (fund.Amounts[i] - keeps) * PriceOf(listing));
                fund.Amounts[i] = keeps;
            }
            if (extra == 0) return;
            AddCash(fund, extra);
            fund.Made!.Idle += Fix.Ratio(extra, fund.BaseAtClose);
            fund.BaseAtClose = Math.Max(1, BaseOfMade(fund));
        }

        private static void AddCash(Fund fund, long amount)
        {
            int at = fund.Members.IndexOf(Fund.Cash);
            if (at >= 0) fund.Amounts[at] = checked(fund.Amounts[at] + amount);
            else
            {
                fund.Members.Add(Fund.Cash);
                fund.Amounts.Add(amount);
            }
        }

        /// <summary>A company is gone from the exchange. What holders got for it waits as cash until the fund is next balanced.</summary>
        private void LeaveOut(Fund fund, int company)
        {
            if (!fund.IsListed) return;
            fund.Made!.Mix.Drop(company);
            if (fund.Made.Next != null) fund.Made.Next.Drop(company);
            int at = fund.Members.IndexOf(company);
            if (at < 0) return;
            long amount = fund.Amounts[at] * PriceOf(company);
            fund.Members.RemoveAt(at);
            fund.Amounts.RemoveAt(at);
            if (amount > 0) AddCash(fund, amount);
            Measure(fund);
        }

        /// <summary>What the makers need to know about a fund to quote it.</summary>
        private void Measure(Fund fund)
        {
            MadeFund made = fund.Made!;
            long all = Math.Max(1, BaseOfMade(fund)), depth = long.MaxValue;
            Fix shares = Fix.Zero, gap = Fix.Zero, together = Fix.Zero, alone = Fix.Zero;
            for (int i = 0; i < fund.Members.Count; i++)
            {
                int listing = (int)fund.Members[i];
                if (listing < 0 || fund.Amounts[i] <= 0) continue;
                Fix part = PartOf(fund, i, all);
                gap += part * Gap(listing);
                depth = Math.Min(depth, WideMath.MulDiv(_exchange.Listings[listing].NormalVolume / DepthPart, Math.Max(1, all / Math.Max(1, fund.Core / Fund.Fine)), fund.Amounts[i]));
                if (_companies.At(listing) is Company company)
                {
                    shares += part;
                    together += part * company.Settings.Risk * MoveTogether;
                    Fix own = part * company.Settings.Risk * MoveAlone;
                    alone += own * own;
                }
                else
                {
                    FundSettings inside = FundAt(listing)!.Settings;
                    together += part * (inside.Kind == FundKind.Gold ? GoldMove : YieldMove * inside.Reach);
                }
            }
            made.InShares = shares;
            made.Gap = gap;
            made.Swing = Fix.Max(LeastMove, FixMath.Sqrt(together * together + alone));
            made.Depth = depth == long.MaxValue ? Exchange.MostShares : Math.Max(1, depth);
        }

        /// <summary>How wide the makers quote, how far it moves on a normal day, and how many units they can handle in a day.</summary>
        public (Fix Gap, Fix Swing, long Depth) QuotesOf(Fund fund) => (fund.Made!.Gap, fund.Made.Swing, fund.Made.Depth);

        private Fund SyncMade(StateSync s, Fund fund)
        {
            fund ??= new Fund { Settings = new FundSettings { Kind = FundKind.Own, Price = FirstPrice }, Made = new MadeFund() };
            FundSettings settings = fund.Settings;
            settings.Id = s.Value("id", settings.Id);
            settings.Name = s.Value("name", settings.Name);
            settings.Ticker = s.Value("ticker", settings.Ticker);
            settings.About = s.Value("about", settings.About);
            settings.Fee = s.Value("fee", settings.Fee);
            fund.Sync(s);
            s.Group("made", fund.Made!.Sync);
            fund.Track = fund.Made.Track;
            if (s.Loading && (fund.Members.Count != fund.Amounts.Count || (fund.Made.Mix.Way == MixWay.Own && fund.Made.Mix.Parts.Count != fund.Made.Mix.Listings.Count))) throw new ArgumentException("A fund is damaged.");
            return fund;
        }
    }
}
