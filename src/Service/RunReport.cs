using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>
    /// How a run and its world are doing, in a few lines for the game report. The player's name and the names of runs,
    /// businesses and banks stay out.
    /// </summary>
    internal static class RunReport
    {
        private const int MostShown = 12, MostThings = 30;
        private static readonly Fix BigMove = Fix.Ratio(5, 100);

        public static string Make(GameWorld world, RunMarks marks, WeeklyGoals week, long playMilliseconds)
        {
            var text = new StringBuilder("\nTHE RUN\n");
            RunRules rules = world.Rules;
            Line(text, "seed", world.Seed.ToString(CultureInfo.InvariantCulture));
            Line(text, "began as", (rules.Challenge.Length > 0 ? rules.Challenge : rules.Start.Length == 0 ? "?" : rules.Start) + ", " + rules.Mode + ", " + rules.Difficulty);
            Line(text, "game days, minutes played", Whole(world.Today.DayNumber - world.Started.DayNumber) + ", " + Whole(playMilliseconds / 60_000));
            Line(text, "date", world.Today.Words);
            Line(text, "net worth", world.NetWorthOf(world.PlayerPerson).Said);
            Line(text, "in the bank", world.GetAccount(world.PlayerCash).Balance.Said);
            if (world.PlayerBroker is BrokerAccount broker)
                Line(text, "shares held, sold short, broker's loan", world.Broker.HeldValue(broker).Said + ", " + world.Broker.ShortValue(broker).Said + ", " + broker.Loan.Said);
            int firms = 0, lots = 0, banks = 0;
            if (world.HasFirms) foreach (Firm firm in world.Firms.Firms) if (firm.Owner == world.Player) firms++;
            if (world.HasEstate) foreach (Holding lot in world.Estate.Holdings) if (lot.Owner == world.Player) lots++;
            if (world.HasBanks) foreach (Bank bank in world.Banks.Banks) if (bank.Owner == world.Player) banks++;
            Line(text, "businesses, buildings and lots, banks", Whole(firms) + ", " + Whole(lots) + ", " + Whole(banks));
            if (world.Reserve.OwnerActed) Line(text, "owner's menu", "used");
            AddOwned(text, world);
            AddLife(text, world, marks, week);
            AddWorld(text, world);
            return text.ToString();
        }

        /// <summary>What the wealth is made of, and how each business, bank and kind of building does.</summary>
        private static void AddOwned(StringBuilder text, GameWorld world)
        {
            text.Append("\nWHAT THE PLAYER OWNS, minus debts\n");
            Money[] parts = RunWatch.PartsOf(world);
            for (int i = 0; i < parts.Length; i++) if (parts[i] != Money.Zero) Line(text, RunWatch.PartName(i), parts[i].Said);
            if (world.PlayerBroker is BrokerAccount broker) Line(text, "different things held, contracts, waiting orders", Whole(broker.Lots.Count) + ", " + Whole(broker.Contracts.Count) + ", " + Whole(broker.Orders.Count));
            if (world.PlayerBroker is BrokerAccount trader && (trader.Options.Count > 0 || trader.OptionOrders.Count > 0 || trader.OptionHistory.Count > 0))
            {
                long owned = 0, sold = 0;
                foreach (OptionPosition item in trader.Options)
                {
                    if (item.Contracts > 0) owned += item.Contracts;
                    else sold -= item.Contracts;
                }
                Line(text, "options, kinds, contracts owned and sold, waiting orders, worth, kept behind them, entries in their history", Whole(trader.Options.Count) + ", " + Whole(owned) + ", " + Whole(sold) + ", " + Whole(trader.OptionOrders.Count) + ", " + world.Broker.OptionValue(trader).Said + ", " + world.Broker.OptionDeposit(trader).Said + ", " + Whole(trader.OptionHistory.Count));
            }
            if (world.PlayerBroker is BrokerAccount holder && world.HasCoins) AddCoins(text, world, holder);
            if (world.FundOf(world.Player) is OwnFund fund)
                Line(text, "hedge fund, worth, the player's part, clients' money, below its best", world.WorthOf(fund).Said + ", " + world.StakeIn(fund).Said + ", " + world.ClientsMoney(fund).Said + ", " + Percent(world.FallOf(fund)));
            if (world.MayHaveManagers && world.ManagerOf(world.Player) is AssetManager manager)
            {
                Money inAll = Money.Zero, others = Money.Zero;
                List<Fund> etfs = world.EtfsOf(manager);
                foreach (Fund etf in etfs)
                {
                    inAll += world.Assets.WorthOf(etf);
                    others += world.Assets.OthersIn(etf);
                }
                Line(text, "asset manager, ETFs, money in them, other people's part, fees so far, costs so far, its account", Whole(etfs.Count) + ", " + inAll.Said + ", " + others.Said + ", " + manager.Fees.Said + ", " + manager.Costs.Said + ", " + world.TillOf(manager).Said);
                foreach (Fund etf in etfs)
                {
                    (Fix year, Fix market) = world.YearOf(etf);
                    Line(text, "ETF, things inside, fee, money, other people's part, last year or since it began, the market", Whole(etf.Members.Count) + ", " + Percent(etf.Settings.Fee) + ", " + world.Assets.WorthOf(etf).Said + ", " + world.Assets.OthersIn(etf).Said + ", " + Percent(year) + ", " + Percent(market));
                }
            }
            int shown = 0;
            if (world.HasFirms)
            {
                foreach (Firm firm in world.Firms.Firms)
                {
                    if (firm.Owner != world.Player || ++shown > MostShown) continue;
                    FirmReport? quarter = firm.Reports.Count == 0 ? null : firm.Reports[firm.Reports.Count - 1];
                    Line(text, "business " + firm.Kind.Id + (firm.IsAbroad ? " in " + world.Trade!.Settings.Countries[firm.Country].Name : "") + ", places, staff, cash, debt, last quarter's sales and profit", Whole(firm.Sites) + ", " + Whole(firm.Staff) + ", " + world.GetAccount(firm.Account).Balance.Said + ", " + firm.Debt.Said
                        + (quarter == null ? ", none yet" : ", " + quarter.Sales.Said + ", " + quarter.OwnProfit.Said));
                }
            }
            if (world.HasFirms)
            {
                foreach (Firm firm in world.Firms.Firms)
                {
                    if (firm.Owner != world.Player || !firm.Kind.IsCasino) continue;
                    Money luck = firm.Tables.Luck;
                    foreach (Money past in firm.Tables.Past) luck += past;
                    Line(text, "casino " + firm.Kind.Id + ", limits, tables win in a usual year, lucky or unlucky by, last year's sales and profit", firm.Tables.Limits + ", " + world.Firms.TablesWin(firm).Said + ", " + luck.Said + ", " + firm.LastYear(q => q.Sales).Said + ", " + firm.LastYear(q => q.OwnProfit).Said);
                    Line(text, "casino buildings on the map, of them still being built", Whole(world.GroundsOf(firm.Number).Count) + ", " + Whole(world.GroundsOf(firm.Number).FindAll(ground => ground.Opens > world.Today).Count));
                }
            }
            if (world.HasBanks)
            {
                foreach (Bank bank in world.Banks.Banks)
                {
                    if (bank.Owner != world.Player) continue;
                    BankReport? quarter = bank.Reports.Count == 0 ? null : bank.Reports[bank.Reports.Count - 1];
                    Line(text, "bank " + bank.Size.Id + ", deposits, own money against loans, lent to its owner, last quarter's profit, how it is run", bank.Deposits.Said + ", " + Percent(world.Banks.RatioOf(bank)) + ", " + bank.OwnerLoans.Said + ", " + (quarter == null ? "none yet" : quarter.Profit.Said) + ", " + (bank.Style == BankStyle.Own ? "own settings" : bank.Style.ToString()) + " " + bank.Control);
                }
            }
            if (world.HasEstate) AddLots(text, world);
            AddAbroad(text, world);
            if (world.HasThings && world.Things.Count > 0)
            {
                var kinds = new List<(string Kind, int Count, Money Worth)>();
                foreach (Thing thing in world.Things)
                {
                    int at = kinds.FindIndex(item => item.Kind == thing.Kind);
                    if (at < 0) kinds.Add((thing.Kind, 1, world.ValueOf(thing)));
                    else kinds[at] = (thing.Kind, kinds[at].Count + 1, kinds[at].Worth + world.ValueOf(thing));
                }
                kinds.Sort((a, b) => a.Worth != b.Worth ? b.Worth.CompareTo(a.Worth) : string.CompareOrdinal(a.Kind, b.Kind));
                var list = new List<string>();
                for (int i = 0; i < Math.Min(MostThings, kinds.Count); i++) list.Add((kinds[i].Count > 1 ? Whole(kinds[i].Count) + " " : "") + kinds[i].Kind + " " + kinds[i].Worth.Said);
                Line(text, "boats, cars and other things, " + Whole(world.Things.Count) + " of " + Whole(kinds.Count) + " kinds", string.Join(", ", list) + (kinds.Count > MostThings ? ", and " + Whole(kinds.Count - MostThings) + " more kinds" : ""));
            }
            if (world.HasGiants) AddGiants(text, world);
            if (!world.HasThings) return;
            var dealers = new List<string>();
            foreach (DealerKind dealer in world.Settings.Things!.Dealers) if (world.OwnDealer(world.PlayerPerson, dealer.Business) != null) dealers.Add(dealer.Id);
            if (dealers.Count > 0) Line(text, "pays what dealers pay at", string.Join(", ", dealers));
        }

        private static void AddCoins(StringBuilder text, GameWorld world, BrokerAccount account)
        {
            var list = new List<string>();
            Money atBroker = Money.Zero, locked = Money.Zero, earned = Money.Zero;
            foreach (Coin coin in world.Coins.Coins)
            {
                if (coin.Listing < 0) continue;
                long held = world.Broker.SharesOf(account, coin.Listing);
                WalletCoins? own = Broker.WalletOf(account, coin.Listing);
                if (held == 0 && own == null) continue;
                long price = world.Exchange.Listings[coin.Listing].Last;
                atBroker += Exchange.Cost(price, held);
                if (own != null)
                {
                    locked += Exchange.Cost(price, own.Locked + own.Leaving);
                    earned += own.Earned;
                }
                if (list.Count < MostShown) list.Add(coin.Settings.Name);
            }
            if (list.Count > 0) Line(text, "crypto, which, at the broker, in the own wallet, of it locked up, earned with that", string.Join(" + ", list) + ", " + atBroker.Said + ", " + world.Broker.WalletValue(account).Said + ", " + locked.Said + ", " + earned.Said);
        }

        /// <summary>Giant projects, without the names the player gave them.</summary>
        private static void AddGiants(StringBuilder text, GameWorld world)
        {
            foreach (Giant giant in world.Giants)
            {
                if (giant.Owner != world.Player) continue;
                GiantKind kind = world.KindOf(giant);
                var parts = new List<string>();
                for (int i = 0; i < giant.Parts.Count; i++) parts.Add(kind.Steps[i].Id + " " + kind.Steps[i].Plans[giant.Parts[i].Plan].Id);
                string now = !giant.IsBuilding ? "nothing" : kind.Steps[giant.Parts.Count].Id + " " + kind.Steps[giant.Parts.Count].Plans[giant.Plan].Id + " " + Percent(giant.Done) + (giant.IsPaused ? ", paused" : giant.IsShort ? ", short of money" : giant.Trouble.Length > 0 ? ", waits for an answer" : giant.Waits > 0 ? ", waits " + Whole(giant.Waits) + " months" : "");
                Line(text, "giant project " + kind.Id + " in " + giant.City + ", finished, being built, a month of work, paid so far, worth, earns a year", (parts.Count == 0 ? "nothing yet" : string.Join(", ", parts)) + "; " + now + "; " + world.MonthlyPrice(giant).Said + "; " + giant.Spent.Said + "; " + world.WorthOf(giant).Said + "; " + world.YearlyProfit(giant).Said);
                if (giant.Team is TeamState team) Line(text, "team " + team.Sport + ", pay and ticket levels, strength, fans, wins, losses, place, titles, seasons", Whole(team.Pay) + ", " + Whole(team.Tickets) + ", " + team.Strength.ToString() + ", " + team.Fans.ToString() + ", " + Whole(team.Wins) + ", " + Whole(team.Losses) + ", " + Whole(team.Place) + ", " + Whole(team.Titles) + ", " + Whole(team.Seasons.Count));
            }
        }

        private static void AddLots(StringBuilder text, GameWorld world)
        {
            var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var styles = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var herds = new SortedDictionary<string, int>(StringComparer.Ordinal);
            long acres = 0;
            Money animals = Money.Zero, earned = Money.Zero, care = Money.Zero;
            int let = 0, empty = 0, works = 0, painted = 0, painting = 0, beach = 0;
            Money rent = Money.Zero, costs = Money.Zero, owed = Money.Zero;
            foreach (Holding lot in world.Estate.Holdings)
            {
                if (lot.Owner != world.Player) continue;
                string kind = lot.Building < 0 ? "empty lot" : world.Estate.Map.Buildings[lot.Building].Id;
                kinds.TryGetValue(kind, out int before);
                kinds[kind] = before + 1;
                if (lot.Building >= 0 && world.Estate.Map.Buildings[lot.Building].Styles.Count > 0)
                {
                    string style = RunWatch.StyleName(world.Estate.Map.Buildings[lot.Building], lot.Style);
                    styles.TryGetValue(style, out int same);
                    styles[style] = same + 1;
                }
                if (world.Estate.SeaOf(lot.Lot) != null) beach++;
                Sim.Property.Lot ground = world.Estate.GroundOf(lot);
                if (world.Estate.IsRange(ground)) acres += ground.Acres;
                foreach (Herd herd in lot.Herds)
                {
                    herds.TryGetValue(herd.Kind, out int same);
                    herds[herd.Kind] = same + herd.Grown + herd.Young;
                }
                if (world.HasAnimals) animals += world.AnimalsWorth(lot);
                earned += lot.HerdEarned;
                care += lot.HerdCosts;
                if (!lot.Paint.IsOriginal) painted++;
                if (lot.Painting) painting++;
                if (lot.Let > 0) let++;
                else if (lot.Letting) empty++;
                if (world.JobOn(lot.Lot) != null) works++;
                rent += lot.LastRent;
                costs += lot.LastCosts;
                owed += Sim.Life.LifeEngine.OwedOn(world.PlayerPerson, lot.Loan);
            }
            if (kinds.Count == 0) return;
            var list = new List<string>();
            foreach (KeyValuePair<string, int> kind in kinds) list.Add(Whole(kind.Value) + " " + kind.Key);
            Line(text, "buildings", string.Join(", ", list));
            if (styles.Count > 0)
            {
                list.Clear();
                foreach (KeyValuePair<string, int> style in styles) list.Add(Whole(style.Value) + " " + style.Key);
                Line(text, "styles of villas, mansions and estates", string.Join(", ", list));
            }
            if (beach > 0) Line(text, "of them along a beach", Whole(beach));
            if (acres > 0) Line(text, "acres of ranch country", Whole(acres));
            if (herds.Count > 0 || care > Money.Zero)
            {
                list.Clear();
                foreach (KeyValuePair<string, int> herd in herds) list.Add(Whole(herd.Value) + " " + herd.Key);
                Line(text, "animals, worth, young ones brought in so far, feed and care so far", (list.Count == 0 ? "none" : string.Join(", ", list)) + "; " + animals.Said + "; " + earned.Said + "; " + care.Said);
            }
            if (painted + painting > 0) Line(text, "houses painted, painters at work", Whole(painted) + ", " + Whole(painting));
            Line(text, "let, looking for a tenant, being worked on, last month's rent and costs, owed on them", Whole(let) + ", " + Whole(empty) + ", " + Whole(works) + ", " + rent.Said + ", " + costs.Said + ", " + owed.Said);
        }

        /// <summary>What the player owns in each other country, and the loads on their way from and to them.</summary>
        private static void AddAbroad(StringBuilder text, GameWorld world)
        {
            if (world.HasEstate && world.Estate.Map.Nations.Count > 0)
            {
                foreach (Nation nation in world.Estate.Map.Nations)
                {
                    int lots = 0;
                    Money worth = Money.Zero, rent = Money.Zero, costs = Money.Zero;
                    foreach (Holding lot in world.Estate.Holdings)
                    {
                        if (lot.Owner != world.Player || world.Estate.Map.NationOf(world.Estate.CityOf(lot.Lot)) != nation) continue;
                        lots++;
                        worth += world.Estate.ValueOf(lot);
                        rent += lot.LastRent;
                        costs += lot.LastCosts;
                    }
                    if (lots > 0) Line(text, "in " + world.Estate.Map.States[nation.State].Name + ", buildings and lots, worth, last month's rent and costs", Whole(lots) + ", " + worth.Said + ", " + rent.Said + ", " + costs.Said);
                }
            }
            if (!(world.Trade is TradeEngine trade)) return;
            int coming = 0, going = 0, ordered = 0, late = 0;
            Money paid = Money.Zero;
            foreach (TradeLoad load in trade.Loads)
            {
                if (load.Owner != world.Player) continue;
                if (load.IsExport) going++;
                else if (load.Firm != 0) ordered++;
                else coming++;
                if (load.Late > 0) late++;
                paid += load.Cost;
            }
            if (coming + going + ordered > 0) Line(text, "loads from other countries, to them, for businesses, late, what they cost", Whole(coming) + ", " + Whole(going) + ", " + Whole(ordered) + ", " + Whole(late) + ", " + paid.Said);
        }

        /// <summary>Work, debts, family and goals. No names.</summary>
        private static void AddLife(StringBuilder text, GameWorld world, RunMarks marks, WeeklyGoals week)
        {
            text.Append("\nTHE PLAYER'S LIFE\n");
            Sim.Life.Person person = world.PlayerPerson;
            Line(text, "age, job, pay a year, studying", Whole(person.AgeOn(world.Today)) + ", " + (person.Job.Length == 0 ? "none" : person.Job) + ", " + person.YearlyPay.Said + ", " + (person.Course.Length == 0 ? "nothing" : person.Course));
            Line(text, "credit score, owed, unpaid bills, bankruptcies", Whole(world.Life.ScoreOf(person, world.Today).Value) + ", " + person.Credit.Owed().Said + ", " + Whole(person.Overdue.Count) + ", " + Whole(person.Credit.Bankruptcies.Count));
            if (world.HasCasinos && world.GuestOf(world.Player) is CasinoGuest guest)
                Line(text, "casinos, visits, bet, won or lost, best round, there now", Whole(guest.Visits) + ", " + guest.Bet.Said + ", " + guest.Ever.Said + ", " + guest.BestRound.Said + ", " + (guest.IsThere ? "yes" : "no"));
            if (world.HasGiving && world.FindName(world.Player) is GoodName name)
            {
                var gifts = new List<string>();
                foreach (NamedGift gift in world.GiftsOf(person)) gifts.Add(gift.Cause + " " + gift.Gift + (gift.IsOpen ? "" : " not open") + (gift.Owed > Money.Zero ? " owes " + gift.Owed.Said : ""));
                Line(text, "given away, how often, names on walls", name.Given.Said + ", " + Whole(name.Times) + ", " + (gifts.Count == 0 ? "none" : string.Join("; ", gifts.GetRange(Math.Max(0, gifts.Count - MostShown), Math.Min(MostShown, gifts.Count))) + (gifts.Count > MostShown ? " and " + Whole(gifts.Count - MostShown) + " more" : "")));
                var trust = new List<string>();
                foreach (TrustGroup group in Enum.GetValues(typeof(TrustGroup))) trust.Add(group.ToString().ToLowerInvariant() + " " + Whole((long)world.TrustOf(world.Player, group).ToDecimal()));
                Line(text, "what people think, from -100 to 100", string.Join(", ", trust));
            }
            if (world.HasFamilies)
            {
                Family family = world.FamilyOf(world.Player);
                Line(text, "partner, children, trusts, generations before", (family.Partner == null ? "none" : family.Partner.Tie.ToString()) + ", " + Whole(family.Children().Count) + ", " + Whole(family.Trusts.Count) + ", " + Whole(family.Ancestors.Count));
            }
            if (world.HasRivals)
            {
                foreach (Rival rival in world.Rivals)
                    Line(text, "rival " + rival.Name + ", worth, mood, won, lost, remarks", world.WorthOf(rival).Said + ", " + Whole(rival.Mood) + ", " + Whole(rival.Won) + ", " + Whole(rival.Lost) + ", " + Whole(rival.Remarks.Count));
            }
            if (world.HasChoices && world.Choices.Count > 0)
            {
                var told = new List<string>();
                foreach (Choice choice in world.Choices)
                    told.Add(choice.Story + (choice.IsOpen ? " open" : choice.Picked == Choice.Passed ? " not answered" : " " + Whole(choice.Picked + 1)) + (choice.IsWaiting ? ", goes on" : ""));
                Line(text, "story choices and the answer picked", string.Join("; ", told));
            }
            Line(text, "weekly goals reached, in a row, best", Whole(week.DoneEver) + ", " + Whole(week.Streak) + ", " + Whole(week.BestStreak));
            Line(text, "goal", GoalReader.Short(world).Length == 0 ? "none" : GoalReader.Short(world) + (world.Goal.IsDone ? ", over" : ""));
            if (world.Challenge != null)
            {
                string how = world.Goal.Medal != Medal.None ? "won, " + world.Goal.Medal : world.Goal.Loss != ChallengeLoss.None ? "lost, " + world.Goal.Loss : Percent(world.ChallengeProgress) + " done";
                long days = (world.Goal.IsDone ? world.Goal.DoneOn : world.Today).DayNumber - world.Started.DayNumber;
                Line(text, "challenge, days, gold and silver within", how + ", " + Whole(days) + ", " + Whole(world.Rules.GoldDays) + " and " + Whole(world.Rules.SilverDays));
            }
            var earned = new List<string>();
            foreach (EarnedAchievement item in marks.Earned) earned.Add(item.Id);
            Line(text, "achievements, " + Whole(earned.Count) + " of " + Whole(Honors.All.Count), earned.Count == 0 ? "none" : string.Join(", ", earned));
        }

        /// <summary>Whether the economy and the exchange still behave after many years.</summary>
        private static void AddWorld(StringBuilder text, GameWorld world)
        {
            text.Append("\nTHE WORLD\n");
            Line(text, "inflation, jobless, base rate, ten years", Percent(world.Macro.Inflation) + ", " + Percent(world.Macro.Unemployment) + ", " + Percent(world.Macro.BaseRate) + ", " + Percent(world.Macro.Yield10Year));
            Line(text, "price level, size of the economy", world.Macro.PriceLevel.ToDecimal().ToString("0.00", CultureInfo.InvariantCulture) + ", " + world.Macro.AnnualGdp.Said);
            if (!world.HasMarket) return;
            int listed = 0, gone = 0, up = 0, down = 0, big = 0, halted = 0;
            Fix most = Fix.Zero;
            foreach (Company company in world.Companies.Companies)
            {
                if (company.State > CompanyState.Failing)
                {
                    gone++;
                    continue;
                }
                listed++;
                Sim.Markets.Listing book = world.Exchange.Listings[company.Listing];
                if (book.IsHalted) halted++;
                if (book.PreviousClose <= 0) continue;
                Fix move = Fix.Ratio(book.Last - book.PreviousClose, book.PreviousClose), size = move < Fix.Zero ? -move : move;
                if (move > Fix.Zero) up++;
                else if (move < Fix.Zero) down++;
                if (size >= BigMove) big++;
                most = Fix.Max(most, size);
            }
            if (world.Exchange.Unpaid > 0) Line(text, "BROKEN: trades nobody paid for since the game was opened", Whole(world.Exchange.Unpaid));
            Line(text, "index (10,000,000 at the start)", Whole(world.Index.Value));
            Line(text, "shares listed, gone, halted", Whole(listed) + ", " + Whole(gone) + ", " + Whole(halted));
            if (world.HasCoins)
            {
                int main = 0, small = 0, dead = 0;
                Money worth = Money.Zero;
                foreach (Coin coin in world.Coins.Coins)
                {
                    if (coin.State == CoinState.Dead) dead++;
                    else if (coin.IsSmall) small++;
                    else main++;
                    if (coin.State != CoinState.Dead) worth += world.Coins.WorthOf(coin);
                }
                Line(text, "main coins, small coins, dead ones, all coins together", Whole(main) + ", " + Whole(small) + ", " + Whole(dead) + ", " + worth.Said);
            }
            if (world.HasInvestors)
            {
                int open = 0;
                Money together = Money.Zero;
                foreach (HedgeFund item in world.HedgeFunds.Funds)
                {
                    if (!item.IsOpen) continue;
                    open++;
                    together += world.HedgeFunds.WorthOf(item);
                }
                Line(text, "private investors, gave up, hedge funds open, worth together", Whole(world.Investors.Count) + ", " + Whole(world.Investors.GaveUp) + ", " + Whole(open) + ", " + together.Said);
            }
            Line(text, "at " + Whole(world.Hour) + ":00, up, down, moved 5% or more, furthest", Whole(up) + ", " + Whole(down) + ", " + Whole(big) + ", " + Percent(most));
        }

        private static void Line(StringBuilder text, string what, string value) => text.Append("  ").Append(what).Append(": ").Append(value).Append('\n');
        private static string Whole(long number) => number.ToString(CultureInfo.InvariantCulture);
        private static string Percent(Fix share) => (share.ToDecimal() * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%";
    }
}
