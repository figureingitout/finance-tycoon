using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>Animals on ranches: what they cost, what they bring, and how herds change over the year.</summary>
    public sealed partial class GameWorld
    {
        private const int BirthMonth = 4, MarketMonth = 10;

        /// <summary>Animals may stand closer than the land feeds them, on hay, but not more than twice as many.</summary>
        private static readonly Fix MostCrowded = Fix.FromInt(2);

        /// <summary>How much of the way back to the usual price goes by in a month.</summary>
        private static readonly Fix PriceReturns = Fix.Ratio(5, 100), MostAway = Fix.Ratio(50, 100);
        private static readonly Fix SharedSwing = Fix.Ratio(5, 10), OwnSwing = Fix.Ratio(866, 1_000);
        private static readonly Fix YearTwelfth = Fix.Ratio(1, 12);

        /// <summary>For each kind of animal: how far its price is from the usual one, as a power of e.</summary>
        private readonly List<Fix> _animalPrices = new List<Fix>();
        private Rng? _animalRng;

        public bool HasAnimals => _animalRng != null;

        private void OpenAnimals()
        {
            _animalRng = Rng.ForStream(Seed, "livestock");

            // Prices are somewhere in their ups and downs on the first day.
            foreach (LivestockKind kind in Settings.Map!.Country!.Livestock) _animalPrices.Add(_animalRng.NextNormal() * kind.Swing * Fix.Ratio(7, 10));
        }

        private void SyncAnimals(StateSync s)
        {
            bool open = s.Value("open", HasAnimals);
            if (!open)
            {
                if (s.Loading && Settings.Map?.Country != null && !HasAnimals) OpenAnimals();
                return;
            }
            if (!HasAnimals) throw new ArgumentException("This save has ranch animals, but these settings have none.");
            s.Group("random", _animalRng!.Sync);
            List<LivestockKind> kinds = Settings.Map!.Country!.Livestock;
            var prices = new List<(string Kind, Fix Away)>();
            if (!s.Loading) for (int i = 0; i < kinds.Count; i++) prices.Add((kinds[i].Id, _animalPrices[i]));
            s.List("prices", prices, (x, item) => (x.Value("kind", item.Kind ?? ""), x.Value("away", item.Away)));
            if (!s.Loading) return;
            _animalPrices.Clear();
            foreach (LivestockKind kind in kinds) _animalPrices.Add(prices.Find(item => item.Kind == kind.Id).Away);
        }

        // ---- Prices ----------------------------------------------------------------------------------------

        /// <summary>Today's price compared with the usual one: 1.1 is ten percent above it.</summary>
        public Fix AnimalPriceNow(LivestockKind kind) => FixMath.Exp(_animalPrices[Settings.Map!.Country!.Livestock.IndexOf(kind)]);

        /// <summary>What one grown animal costs on the market today, before the truck that brings it.</summary>
        public Money PriceOf(LivestockKind kind) => kind.Price * (_macro.PriceLevel * AnimalPriceNow(kind));
        public Money YoungPriceOf(LivestockKind kind) => kind.YoungPrice * (_macro.PriceLevel * AnimalPriceNow(kind));

        /// <summary>A year of feed and care for one of them.</summary>
        public Money KeepOf(LivestockKind kind) => kind.Keep * _macro.PriceLevel;

        private static Money Times(Money each, long count) => Money.FromCents(checked(each.Cents * count));

        public Money CostOfAnimals(LivestockKind kind, int count) => Times(PriceOf(kind) * (Fix.One + Settings.Map!.Country!.Hauling), count);

        /// <summary>What selling grown animals brings in, after the market's part.</summary>
        public Money SaleOfAnimals(LivestockKind kind, int count) => Times(PriceOf(kind) * (Fix.One - Settings.Map!.Country!.MarketFee), count);

        /// <summary>Young ones are worth little in spring and grow into their price until the market in fall.</summary>
        private Money SaleOfYoung(LivestockKind kind, int count)
        {
            Fix grown = Fix.Clamp(Fix.Ratio(10 + 15 * (Today.Month - BirthMonth), 100), Fix.Ratio(10, 100), Fix.One);
            return Times(YoungPriceOf(kind) * (grown * (Fix.One - Settings.Map!.Country!.MarketFee)), count);
        }

        /// <summary>What a herd would bring if it were sold today.</summary>
        public Money WorthOf(Herd herd) => SaleOfAnimals(Estate.Livestock(herd), herd.Grown) + SaleOfYoung(Estate.Livestock(herd), herd.Young);

        public Money AnimalsWorth(Holding holding)
        {
            Money total = Money.Zero;
            foreach (Herd herd in holding.Herds) total += WorthOf(herd);
            return total;
        }

        /// <summary>How many more of a kind fit on the land, with hay for those it does not feed.</summary>
        public int RoomLeft(Holding holding, LivestockKind kind)
        {
            Fix left = Estate.RoomFor(Estate.GroundOf(holding)) * MostCrowded - Estate.RoomTaken(holding);
            return left <= Fix.Zero ? 0 : (int)((left / kind.Room).Raw / Fix.Scale);
        }

        /// <summary>A month of care for all animals on a lot, and of hay for those that the land does not feed.</summary>
        public Money MonthlyCare(Holding holding)
        {
            if (holding.Herds.Count == 0) return Money.Zero;
            Money year = Money.Zero;
            foreach (Herd herd in holding.Herds) year += Times(KeepOf(Estate.Livestock(herd)), herd.Grown);
            return year * YearTwelfth + MonthlyHay(holding);
        }

        /// <summary>Hay for a year for one cow that the land does not feed.</summary>
        public Money HayNow => Settings.Map!.Country!.Hay * _macro.PriceLevel;

        /// <summary>A month of hay for the animals that the land does not feed.</summary>
        public Money MonthlyHay(Holding holding)
        {
            Fix hungry = Estate.RoomTaken(holding) - Estate.RoomFor(Estate.GroundOf(holding));
            return hungry > Fix.Zero ? HayNow * hungry * YearTwelfth : Money.Zero;
        }

        // ---- The year on a ranch ---------------------------------------------------------------------------

        private void StepAnimals()
        {
            if (_animalRng == null || Hour != 0 || Today.Day != 1) return;
            Fix common = _animalRng.NextNormal() * SharedSwing;
            List<LivestockKind> kinds = Settings.Map!.Country!.Livestock;
            for (int i = 0; i < kinds.Count; i++)
            {
                Fix move = (common + _animalRng.NextNormal() * OwnSwing) * kinds[i].Swing * MonthRoot;
                _animalPrices[i] = Fix.Clamp(_animalPrices[i] * (Fix.One - PriceReturns) + move, -MostAway, MostAway);
            }
            foreach (Person person in _life.People)
            {
                Money care = Money.Zero;
                foreach (Holding holding in Estate.Holdings)
                {
                    if (holding.Owner != person.Actor || holding.Herds.Count == 0 || person.IsGone) continue;
                    Money month = MonthlyCare(holding);
                    care += month;
                    holding.HerdCosts += month;
                    Earn(person, holding, -month);
                    if (Today.Month == BirthMonth) Births(holding);
                    if (Today.Month == MarketMonth) SellTheYoung(person, holding);
                }
                if (care <= Money.Zero) continue;
                _life.PayBill(person, "Ranch animals", care, Today, _notices);
                Tell(person.Actor, NoticeKind.Quiet, "Feed, the vet and the hands for your animals cost " + care + " last month.", NoticeTopic.Property, -care);
            }
        }

        /// <summary>Profit from animals is income for tax. Losses wait for later profits with them.</summary>
        private void Earn(Person person, Holding holding, Money profit)
        {
            if (profit <= Money.Zero)
            {
                holding.HerdLoss -= profit;
                return;
            }
            Money used = Money.Min(profit, holding.HerdLoss);
            holding.HerdLoss -= used;
            _taxes.FileOf(person.Actor).Year.PassedProfit += profit - used;
        }

        private void Births(Holding holding)
        {
            var words = new List<string>();
            foreach (Herd herd in holding.Herds)
            {
                LivestockKind kind = Estate.Livestock(herd);
                Fix born = Fix.FromInt(herd.Grown) * kind.Born * Fix.Clamp(Fix.One + _animalRng!.NextNormal() * Fix.Ratio(8, 100), Fix.Ratio(70, 100), Fix.Ratio(125, 100));
                int count = (int)(born.Raw / Fix.Scale);
                if (_animalRng.Chance(born - Fix.FromInt(count))) count++;
                if (count == 0) continue;
                herd.Young += count;
                words.Add(kind.YoungWords(count));
            }
            if (words.Count > 0) TellAbout(holding, NoticeKind.Info, "Spring on your ranch: " + Listed(words) + " were born at " + AddressOf(holding) + ".");
        }

        private static string Listed(List<string> words) => words.Count == 1 ? words[0] : string.Join(", ", words.GetRange(0, words.Count - 1)) + " and " + words[words.Count - 1];

        /// <summary>In fall the young ones go to market. Where the owner wants a bigger herd, up to half stay, as long as the land feeds them.</summary>
        private void SellTheYoung(Person person, Holding holding)
        {
            Money total = Money.Zero;
            var sold = new List<string>();
            var kept = new List<string>();
            foreach (Herd herd in holding.Herds)
            {
                if (herd.Young == 0) continue;
                LivestockKind kind = Estate.Livestock(herd);
                int stay = 0;
                if (herd.Grow)
                {
                    Fix left = (Estate.RoomFor(Estate.GroundOf(holding)) - Estate.RoomTaken(holding)) / kind.Room;
                    stay = (int)Math.Max(0, Math.Min((herd.Young + 1) / 2, left.Raw / Fix.Scale));
                }
                int go = herd.Young - stay;
                herd.Young = 0;
                herd.Grown += stay;
                if (stay > 0) kept.Add(kind.YoungWords(stay));
                if (go == 0) continue;
                total += SaleOfYoung(kind, go);
                sold.Add(kind.YoungWords(go));
            }
            if (sold.Count == 0 && kept.Count == 0) return;
            if (total > Money.Zero)
            {
                _ledger.Transfer(OutsideAccount, person.Cash, total);
                holding.HerdEarned += total;
                Earn(person, holding, total);
            }
            string stays = kept.Count == 0 ? "" : " " + Listed(kept) + " stay and join the herd.";
            TellAbout(holding, total > Money.Zero ? NoticeKind.Income : NoticeKind.Info, (sold.Count == 0 ? "Fall at " + AddressOf(holding) + "." : "Market day: you sold " + Listed(sold) + " from " + AddressOf(holding) + " for " + total + ".") + stays, total);
        }

        // ---- Buying and selling ----------------------------------------------------------------------------

        private LifeOutcome DoToHerd(Person person, Holding holding, HerdCommand command, string address, out string message)
        {
            int at = HasAnimals ? Settings.Map!.Country!.Find(command.Animal) : -1;
            if (at < 0) return No("Nobody sells that animal.", out message);
            LivestockKind kind = Settings.Map!.Country!.Livestock[at];
            Herd? herd = holding.Herds.Find(item => item.Kind == kind.Id);
            switch (command)
            {
                case BuyAnimals buy:
                    if (Estate.RoomFor(Estate.GroundOf(holding)) <= Fix.Zero) return No("There is no grazing land here. Look at the ranch country outside a city.", out message);
                    int room = RoomLeft(holding, kind);
                    if (buy.Count <= 0 || buy.Count > room)
                    {
                        message = room == 0 ? "There is no room for more animals here." : "There is room for up to " + kind.Words(room) + " more.";
                        return LifeOutcome.OutOfRange;
                    }
                    Money cost = CostOfAnimals(kind, buy.Count);
                    if (_ledger.Get(person.Cash).Balance < cost) return TooPoor(person, cost, out message);
                    _ledger.Transfer(person.Cash, OutsideAccount, cost);
                    if (herd == null)
                    {
                        herd = new Herd { Kind = kind.Id };
                        holding.Herds.Add(herd);
                    }
                    herd.Grown += buy.Count;
                    herd.Paid += cost;
                    message = kind.Words(buy.Count) + " now graze" + (buy.Count == 1 ? "s" : "") + " at " + address + ". You paid " + cost + " with the truck.";
                    return LifeOutcome.Done;
                case SellAnimals sell:
                    if (herd == null) return No("There are no " + kind.Many + " at " + address + ".", out message);
                    if (sell.Count <= 0 || sell.Count > herd.Grown)
                    {
                        message = "You have " + kind.Words(herd.Grown) + " there.";
                        return LifeOutcome.OutOfRange;
                    }
                    int young = sell.Count == herd.Grown ? herd.Young : 0;
                    Money price = SellHerd(person, holding, herd, sell.Count);
                    message = "You sold " + kind.Words(sell.Count) + (young > 0 ? " and " + kind.YoungWords(young) : "") + " for " + price + ".";
                    return LifeOutcome.Done;
                case SetHerd set:
                    if (herd == null) return No("There are no " + kind.Many + " at " + address + ".", out message);
                    herd.Grow = set.Grow;
                    message = set.Grow ? "Saved. Up to half of the " + kind.Youngs + " stay each fall, as long as the land feeds them." : "Saved. All " + kind.Youngs + " are sold each fall.";
                    return LifeOutcome.Done;
                default: return No("This version of the game does not know that action.", out message);
            }
        }

        private Money SellHerd(Person person, Holding holding, Herd herd, int count)
        {
            LivestockKind kind = Estate.Livestock(herd);
            Money price = SaleOfAnimals(kind, count), paid = herd.Grown == 0 ? Money.Zero : herd.Paid * Fix.Ratio(count, herd.Grown);
            if (count == herd.Grown)
            {
                price += SaleOfYoung(kind, herd.Young);
                paid = herd.Paid;
                holding.Herds.Remove(herd);
            }
            herd.Grown -= count;
            herd.Paid -= paid;
            _ledger.Transfer(OutsideAccount, person.Cash, price);
            Earn(person, holding, price - paid);
            return price;
        }

        /// <summary>Animals do not stay with land that changes hands. They go to market first.</summary>
        private void SellAllAnimals(Person person, Holding holding)
        {
            if (holding.Herds.Count == 0) return;
            Money total = Money.Zero;
            while (holding.Herds.Count > 0) total += SellHerd(person, holding, holding.Herds[0], holding.Herds[0].Grown);
            Tell(person.Actor, NoticeKind.Income, "The animals from " + AddressOf(holding) + " went to market for " + total + ".", NoticeTopic.Property, total, holding.Lot);
        }
    }
}
