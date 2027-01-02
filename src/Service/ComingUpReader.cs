using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.Tax;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Lists what is due in the next weeks. Only uses dates the player could know. Never changes the world.</summary>
    internal static class ComingUpReader
    {
        public const int DaysAhead = 45;

        public static List<ComingUpView> Read(GameWorld world)
        {
            var found = new List<ComingUpView>();
            GameDate today = world.Today;
            Person person = world.PlayerPerson;
            AddWork(world, person, found);
            AddBills(world, person, found);
            foreach (TaxBill bill in world.Taxes.FileOf(world.Player).Bills)
            {
                bool late = today > bill.Due;
                found.Add(new ComingUpView { Date = late ? today : bill.Due, Topic = NoticeTopic.Taxes, Text = late ? "Late tax bill" : "Tax bill", Amount = bill.Owed, IsPayment = true });
            }
            Money refund = world.Taxes.FileOf(world.Player).Refund;
            if (refund > Money.Zero)
            {
                GameDate day = GameDate.Of(today.Year, 2, TaxOffice.DueDay);
                found.Add(new ComingUpView { Date = day >= today ? day : GameDate.Of(today.Year + 1, 2, TaxOffice.DueDay), Topic = NoticeTopic.Taxes, Text = "Tax refund", Amount = refund });
            }
            AddGoal(world, found);
            if (world.HasFamilies) AddFamily(world, found);
            if (world.HasFirms) AddFirms(world, found);
            if (world.HasBanks) AddBanks(world, found);
            if (world.HasEstate) AddEstate(world, found);
            if (world.HasEstate) AddPlaces(world, found);
            if (world.HasMarket) AddDeals(world, found);
            if (world.HasGoods) AddGoods(world, found);
            BrokerAccount? account = world.PlayerBroker;
            if (account != null) AddShares(world, account, found);

            found.RemoveAll(item => item.Date.DayNumber - today.DayNumber > DaysAhead);
            Sort(found);
            return found;
        }

        private static void AddPlaces(GameWorld world, List<ComingUpView> found)
        {
            TravelView travel = PlaceReader.Travel(world);
            void Add(GameDate day, NoticeTopic topic, string text, string about = "", Money amount = default) => found.Add(new ComingUpView { Date = day, Topic = topic, Text = text, Company = about, Amount = amount, IsPayment = amount > Money.Zero });
            if (travel.IsBound) Add(travel.Arrives, NoticeTopic.Travel, "You arrive in " + travel.TripPlace);
            if (travel.IsAway) Add(travel.BackHome, NoticeTopic.Travel, "You are back home");
            GameDate today = world.Today, bill = GameDate.Of(today.Month == 12 ? today.Year + 1 : today.Year, today.Month % 12 + 1, 1);
            foreach (OfficeView office in travel.Offices) Add(bill, NoticeTopic.Offices, "Your office in " + office.StateName, office.State.ToString(CultureInfo.InvariantCulture), office.Monthly);
        }

        private static void AddGoal(GameWorld world, List<ComingUpView> found)
        {
            if (world.Goal.IsDone) return;
            if (world.Rules.Mode == GameMode.TimeBased) found.Add(new ComingUpView { Date = world.GoalEnds, Topic = NoticeTopic.Goal, Text = world.Rules.Years == 1 ? "Your year ends" : "Your " + GoalReader.Short(world) + " end" });
            if (world.Rules.Mode == GameMode.WealthTarget && world.Rules.HoldDays > 0 && world.Goal.HeldDays > 0)
                found.Add(new ComingUpView { Date = world.Today.AddDays(world.Rules.HoldDays - world.Goal.HeldDays + 1), Topic = NoticeTopic.Goal, Text = "You win if you still have your goal" });
        }

        private static void AddFamily(GameWorld world, List<ComingUpView> found)
        {
            Family family = world.FamilyOf(world.Player);
            GameDate today = world.Today;
            void Add(GameDate day, string text, Money amount = default) => found.Add(new ComingUpView { Date = day, Topic = NoticeTopic.Family, Text = text, Amount = amount, IsPayment = amount > Money.Zero });
            if (family.IsExpecting) Add(family.ArrivesOn > today ? family.ArrivesOn : today, family.ExpectsAdopted ? "Your child comes home" : "Your baby is due");
            Money costs = Money.Zero;
            foreach (Relative child in family.Children())
            {
                costs += world.CostOf(world.PlayerPerson, child);
                int next = child.AgeOn(today) + 1, year = child.Birthday.Year + next;
                if (next == 5 || next == LifeEngine.GrownUp) Add(GameDate.Of(year, child.Birthday.Month, Math.Min(child.Birthday.Day, GameDate.DaysInMonth(year, child.Birthday.Month))), child.Name + (next == 5 ? " starts school" : " turns 18"));
            }
            if (costs <= Money.Zero || family.Trusts.Exists(trust => trust.PaysForChildren)) return;
            GameDate bill = today.AddDays(1);
            while (bill.Day != GameWorld.FamilyBillDay) bill = bill.AddDays(1);
            Add(bill, "What the children need", costs);
        }

        private static void AddDeals(GameWorld world, List<ComingUpView> found)
        {
            foreach (Launch launch in world.Launches)
            {
                if (launch.Bids.Exists(bid => bid.Actor == world.Player)) found.Add(new ComingUpView { Date = launch.Closes, Topic = NoticeTopic.Orders, Text = "Answer to your order for " + launch.Settings.Name });
            }
            foreach (TakeoverOffer offer in world.Offers)
            {
                if (offer.Actor == world.Player && !offer.IsOver) found.Add(new ComingUpView { Date = offer.Closes, Topic = NoticeTopic.Orders, Company = world.IdOf(offer.Listing), Text = "Your offer for " + world.NameOf(offer.Listing) + " ends" });
            }
        }

        private static void AddEstate(GameWorld world, List<ComingUpView> found)
        {
            Estate estate = world.Estate;
            Money rent = Money.Zero, costs = Money.Zero;
            foreach (Holding lot in estate.Holdings)
            {
                Auction? auction = estate.AuctionOf(lot.Lot);
                string number = lot.Lot.ToString(CultureInfo.InvariantCulture);
                void Add(GameDate day, string text) => found.Add(new ComingUpView { Date = day, Topic = NoticeTopic.Property, Company = number, Text = text });
                if (lot.Owner != world.Player)
                {
                    if (auction != null && auction.Bids.Exists(bid => bid.Person == world.Player)) Add(auction.Day, "Auction of " + world.AddressOf(lot));
                    continue;
                }
                rent += lot.UsedBy > 0 ? estate.RentFromOwn(lot) : estate.RentNow(lot);
                if (lot.Tenant < 0) costs += estate.MonthlyKeep(lot) + estate.MonthlyTax(lot);
                if (auction != null) Add(auction.Day, (auction.Forced ? "The bank sells " : "Auction of ") + world.AddressOf(lot));
                if (lot.Offer > Money.Zero) Add(lot.OfferUntil, "The offer for " + world.AddressOf(lot) + " ends");
                if (lot.Repairing) Add(lot.RepairedOn, "Repairs done at " + world.AddressOf(lot));
                if (lot.Tenant >= 0) Add(lot.LeaseUntil, lot.TenantName + "'s lease ends");
                foreach (Job job in world.JobsOn(lot.Lot)) if (job.State == JobState.Choosing) Add(job.Next, "Last day to choose a builder");
            }
            GameDate month = world.Today.AddDays(1);
            while (month.Day != 1) month = month.AddDays(1);
            if (rent > Money.Zero) found.Add(new ComingUpView { Date = month, Topic = NoticeTopic.Property, Text = "Rent from your property", Amount = rent });
            if (costs > Money.Zero) found.Add(new ComingUpView { Date = month, Topic = NoticeTopic.Property, Text = "Property tax and upkeep", Amount = costs, IsPayment = true });
        }

        private static void AddBanks(GameWorld world, List<ComingUpView> found)
        {
            foreach (BankApplication item in world.Banks.Applications)
            {
                if (item.Person != world.Player) continue;
                found.Add(new ComingUpView { Date = item.Answer, Topic = NoticeTopic.Bank, Company = item.Ask == BankAsk.Grow ? item.Bank.ToString(CultureInfo.InvariantCulture) : "", Text = item.WaitsForMoney ? "The money for " + item.Name + " must be in your account" : "The Central Bank answers about " + item.Name, Amount = item.Money, IsPayment = true });
            }
            foreach (Bank bank in world.Banks.Banks)
            {
                if (bank.Owner != world.Player) continue;
                string number = bank.Number.ToString(CultureInfo.InvariantCulture);
                if (bank.Stage == BankStage.MustRaise) found.Add(new ComingUpView { Date = bank.RaiseBy, Topic = NoticeTopic.Bank, Company = number, Text = bank.Name + " must have new capital", Amount = world.Banks.MissingFor(bank, world.Banks.NeededBy(bank)), IsPayment = true });
                found.Add(new ComingUpView { Date = bank.NextExam, Topic = NoticeTopic.Bank, Company = number, Text = "Yearly exam of " + bank.Name });
            }
        }

        private static void AddFirms(GameWorld world, List<ComingUpView> found)
        {
            foreach (Firm firm in world.Firms.Firms)
            {
                if (firm.Owner != world.Player) continue;
                string number = firm.Number.ToString(CultureInfo.InvariantCulture);
                if (firm.Bills > Money.Zero)
                    found.Add(new ComingUpView { Date = firm.BillsSince.AddDays(FirmEngine.DaysUntilClosed), Topic = NoticeTopic.OwnBusiness, Company = number, Text = firm.Name + " closes if its bills stay unpaid", Amount = firm.Bills, IsPayment = true });
                foreach (GameDate day in firm.Opening) found.Add(new ComingUpView { Date = day, Topic = NoticeTopic.OwnBusiness, Company = number, Text = firm.Name + " opens a new " + firm.Kind.Site });
                foreach (FirmContract contract in firm.Contracts)
                    found.Add(new ComingUpView { Date = contract.Until, Topic = NoticeTopic.OwnBusiness, Company = number, Text = firm.Name + "'s fixed price for " + world.Goods.Settings.Goods[contract.Good].Name.ToLowerInvariant() + " ends" });
            }
        }

        private static List<LoadView> Abroad(GameWorld world)
        {
            var loads = new List<LoadView>();
            TradeReader.AddLoads(world, loads);
            return loads;
        }

        private static void AddGoods(GameWorld world, List<ComingUpView> found)
        {
            GoodsSettings all = world.Goods.Settings;
            foreach (Shipment load in world.Goods.Sent)
            {
                if (load.Owner != world.Player) continue;
                string good = all.Goods[load.Good].Name;
                Firm? firm = load.Firm == 0 ? null : world.Firms.Find(load.Firm);
                found.Add(new ComingUpView
                {
                    Date = load.Arrives, Topic = firm == null ? NoticeTopic.Storage : NoticeTopic.OwnBusiness, Company = firm == null ? "" : firm.Number.ToString(CultureInfo.InvariantCulture),
                    Text = firm == null ? good + " arrives in the " + all.Regions[world.Goods.HeadedFor(load)].Name : good + " arrives for " + firm.Name,
                });
            }
            foreach (LoadView load in Abroad(world))
            {
                found.Add(new ComingUpView
                {
                    Date = load.Arrives, Topic = load.Firm == 0 ? NoticeTopic.Storage : NoticeTopic.OwnBusiness, Company = load.Firm == 0 ? "" : load.Firm.ToString(CultureInfo.InvariantCulture),
                    Text = load.Firm != 0 ? load.Name + " arrives for " + load.FirmName : load.IsExport ? load.Name + " arrives in " + load.To + " and is sold" : load.Name + " arrives in the " + load.To,
                });
            }
            Money rent = Money.Zero;
            GameDate day = world.Today.AddDays(1);
            while (day.Day != 1) day = day.AddDays(1);
            foreach (StorageRoom room in world.Storage.Rooms)
            {
                if (room.Owner == world.Player) rent += room.Rent + world.Storage.RentPerDay(room.Region, world.Storage.Kilograms(room)) * Fix.FromInt(day.DayNumber - world.Today.DayNumber - 1);
            }
            if (rent > Money.Zero) found.Add(new ComingUpView { Date = day, Topic = NoticeTopic.Storage, Text = "Storage", Amount = rent, IsPayment = true });
        }

        private static void AddWork(GameWorld world, Person person, List<ComingUpView> found)
        {
            // Everything of a day happens at six in the morning, so today only counts before that.
            GameDate day = FirstDay(world);
            if (person.Job.Length > 0)
            {
                while (!LifeEngine.IsPayday(day)) day = day.AddDays(1);
                found.Add(new ComingUpView { Date = day, Topic = NoticeTopic.Work, Text = "Payday, before tax", Amount = person.YearlyPay * Fix.Ratio(1, LifeEngine.PaysPerYear) });
            }
            foreach (Application item in person.Applications)
                found.Add(new ComingUpView { Date = item.Day, Topic = NoticeTopic.Work, Text = "Answer about " + world.Life.Settings.FindJob(item.Job)!.Title });
        }

        private static void AddBills(GameWorld world, Person person, List<ComingUpView> found)
        {
            LifeSettings life = world.Life.Settings;
            for (int i = 0; i < life.Living.Count; i++)
            {
                LivingKind kind = life.Living[i];
                LivingOption option = world.Life.LivingChoice(person, i);
                Money cost = world.Life.MonthlyCost(person, kind, option);
                if (kind.Weekly || cost <= Money.Zero) continue;
                Money tax = kind.SalesTaxed ? cost * world.Taxes.Rules.Sales : Money.Zero;
                found.Add(new ComingUpView { Date = NextDay(world, kind.Day, person.Arrived), Topic = NoticeTopic.Living, Text = kind.Name, Amount = cost + tax, IsPayment = true });
            }
            foreach (CreditAccount account in person.Credit.Accounts)
            {
                // A card's next payment is known once its statement is out.
                Money due = account.IsCard ? account.PaysInFull ? account.StatementLeft : Money.Min(account.StatementLeft, world.Life.MonthlyPayment(account)) : world.Life.MonthlyPayment(account);
                if (account.IsClosed || due <= Money.Zero) continue;
                found.Add(new ComingUpView { Date = NextDay(world, account.IsCard ? LifeEngine.CardDueDay : LifeEngine.DebtDay), Topic = NoticeTopic.Debts, Text = account.Name, Amount = due, IsPayment = true });
            }
        }

        private static void AddShares(GameWorld world, BrokerAccount account, List<ComingUpView> found)
        {
            GameDate today = world.Today;
            if (account.State == MarginState.Called)
                found.Add(new ComingUpView { Date = account.Deadline, Topic = NoticeTopic.Margin, Text = "Margin call runs out", IsPayment = true });
            foreach (Company company in world.Companies.Companies)
            {
                int i = company.Listing;
                long shares = world.Broker.SharesOf(account, i);
                if (shares == 0) continue;
                if (company.State == CompanyState.Failing)
                {
                    found.Add(new ComingUpView { Date = company.Ends, Topic = NoticeTopic.Orders, Company = company.Settings.Id, Text = "Last day for " + company.Settings.Name + " shares" });
                    continue;
                }
                GameDate results = world.Companies.NextResultsDay(company, today);
                found.Add(new ComingUpView { Date = results, Topic = NoticeTopic.Other, Company = company.Settings.Id, Text = company.Settings.Name + " results" });

                // Results can still change a later dividend, so only a declared one is listed.
                if (company.Dividend <= 0 || company.NextDividend >= results) continue;
                Money amount = Money.FromCents(WideMath.MulDiv(Math.Abs(shares), company.Dividend, Exchange.Tick));
                found.Add(new ComingUpView
                {
                    Date = company.NextDividend, Topic = NoticeTopic.Dividends, Company = company.Settings.Id, Amount = amount, IsPayment = shares < 0,
                    Text = company.Settings.Name + (shares < 0 ? " dividend you owe" : " dividend"),
                });
            }
            if (world.HasAssets) AddAssets(world, account, found);
            foreach (OptionPosition item in account.Options)
            {
                string id = world.IdOf(item.Series.Listing), text = "Last day of " + world.OptionWords(item.Series, Math.Abs(item.Contracts), false) + (item.Contracts > 0 ? "" : " you sold");
                found.Add(new ComingUpView { Date = item.Series.LastDay, Topic = NoticeTopic.Orders, Company = id, Text = text });
            }
            foreach (ContractPosition item in account.Contracts)
            {
                Contract contract = world.Contracts.At(item.Listing)!;
                if (contract.HasEnd)
                    found.Add(new ComingUpView { Date = contract.Ends, Topic = NoticeTopic.Orders, Company = contract.Id, Text = "Last day of " + world.NameOf(item.Listing) });
                else
                {
                    ForeignCountryView country = ContractReader.Countries(world)[contract.Settings.Of];
                    found.Add(new ComingUpView { Date = country.NextDecision, Topic = NoticeTopic.Other, Company = contract.Id, Text = country.Name + " decides on its interest rate" });
                }
            }
        }

        private static void AddAssets(GameWorld world, BrokerAccount account, List<ComingUpView> found)
        {
            foreach (Fund fund in world.Assets.All())
            {
                long units = world.Broker.SharesOf(account, fund.Listing);
                if (units == 0 || !fund.PaysOut) continue;
                bool interest = fund.Settings.Kind != FundKind.Shares;
                found.Add(new ComingUpView
                {
                    Date = fund.NextPayout, Topic = interest ? NoticeTopic.Interest : NoticeTopic.Dividends, Company = fund.Settings.Id, IsPayment = units < 0,
                    Amount = Money.FromCents(WideMath.MulDiv(Math.Abs(units), fund.Collected, Exchange.Tick)),
                    Text = fund.Settings.Name + (interest ? " interest" : " dividend") + (units < 0 ? " you owe" : "") + ", built up so far",
                });
            }
            foreach (Bond bond in world.Assets.Bonds)
            {
                long units = world.Broker.SharesOf(account, bond.Listing);
                if (units == 0) continue;
                GameDate day = bond.NextPayment.NextWorkday();
                found.Add(new ComingUpView
                {
                    Date = day, Topic = NoticeTopic.Interest, Company = bond.Settings.Id, IsPayment = units < 0,
                    Amount = Money.FromCents(WideMath.MulDiv(Math.Abs(units), bond.Payment, Exchange.Tick)),
                    Text = bond.Settings.Name + (units < 0 ? " interest you owe" : " interest"),
                });
                if (bond.PaymentsLeft > 1) continue;
                found.Add(new ComingUpView
                {
                    Date = day, Topic = NoticeTopic.Orders, Company = bond.Settings.Id, IsPayment = units < 0, Amount = Exchange.Cost(Bond.Face, Math.Abs(units)),
                    Text = bond.Settings.Name + (units < 0 ? " ends and you pay it back" : " ends and pays you back"),
                });
            }
        }

        private static GameDate FirstDay(GameWorld world) => world.Hour < LifeEngine.StepHour ? world.Today : world.Today.AddDays(1);

        /// <param name="after">The first day of a life is free, so nothing is due until the day after this one.</param>
        private static GameDate NextDay(GameWorld world, int dayOfMonth, GameDate after = default)
        {
            GameDate day = FirstDay(world);
            if (day <= after) day = after.AddDays(1);
            while (day.Day != dayOfMonth) day = day.AddDays(1);
            return day;
        }

        // Keeps the order of items that share a day, which List.Sort does not promise.
        private static void Sort(List<ComingUpView> items)
        {
            for (int i = 1; i < items.Count; i++)
            {
                ComingUpView item = items[i];
                int at = i;
                for (; at > 0 && items[at - 1].Date > item.Date; at--) items[at] = items[at - 1];
                items[at] = item;
            }
        }
    }
}
