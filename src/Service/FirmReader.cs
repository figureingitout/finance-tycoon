using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Builds what screens show about private businesses. Never changes the world.</summary>
    internal static class FirmReader
    {
        public static FirmsView All(GameWorld world)
        {
            var view = new FirmsView { Exists = world.HasFirms, Worth = world.BusinessWorth(world.PlayerPerson) };
            if (!world.HasFirms) return view;
            view.WorksAbroad = world.Firms.WorksAbroad;
            foreach (Firm firm in world.Firms.Firms)
            {
                if (firm.Owner == world.Player) view.Mine.Add(Quote(world, firm));
                else if (firm.Owner == null && firm.IsForSale) view.ForSale.Add(Quote(world, firm));
            }
            view.Mine.Sort((a, b) => a.Worth != b.Worth ? b.Worth.CompareTo(a.Worth) : a.Number.CompareTo(b.Number));
            view.ForSale.Sort((a, b) => a.Asking != b.Asking ? a.Asking.CompareTo(b.Asking) : a.Number.CompareTo(b.Number));
            return view;
        }

        internal static FirmQuote Quote(GameWorld world, Firm firm)
        {
            FirmQuote quote = Basics(world, firm);
            if (!quote.Mine) return quote;
            quote.Cash = world.Firms.CashOf(firm);
            quote.Parent = firm.Parent;
            quote.Trust = firm.Trust < 0 ? 0 : world.FamilyOf(world.Player).Trusts.Find(item => item.Actor.Value == firm.Trust)?.Number ?? 0;
            quote.Holder = firm.IsHeldDirectly ? "" : world.HolderOf(firm);
            world.MayBuyShares(firm, out quote.WhyNoShares);
            world.Firms.MayInvest(firm, 1, out quote.WhyNoFirms);
            return quote;
        }

        /// <summary>What it owns, who holds it, and who else could.</summary>
        private static void AddGroup(GameWorld world, Firm firm, FirmView view)
        {
            FirmEngine firms = world.Firms;
            view.Shares = firms.SharesOf(firm).Worth;
            view.GroupHasShares = firms.GroupHasShares(firm);
            view.GainInside = firms.GainInside(firm);
            foreach (Firm other in firms.OwnedBy(firm)) view.Owned.Add(Quote(world, other));
            if (!firm.IsHeldDirectly)
            {
                Firm? parent = firms.ParentOf(firm);
                view.Above = parent == null ? "you" : world.HolderOf(parent);
                view.WhyNotUp = world.WhyNotUp(world.PlayerPerson, firm) ?? "";
            }
            if (firm.Parent != 0) return;
            foreach (Firm other in firms.OwnersFirms(world.Player))
            {
                if (other == firm) continue;
                view.Holders.Add(new HolderChoice { Number = other.Number, Name = other.Name, Problem = world.WhyNotUnder(firm, other) ?? "" });
            }
            if (firm.Trust >= 0 || !world.HasFamilies) return;
            Family family = world.FamilyOf(world.Player);
            foreach (Trust trust in family.Trusts)
                view.Holders.Add(new HolderChoice { Number = -trust.Number, Name = trust.Name, Problem = world.WhyNotGive(family, world.PlayerPerson, firm, trust) ?? "", GiftTax = world.GiftTaxOn(family, firms.ValueOf(firm)) });
        }

        private static string RegionOf(GameWorld world, Firm firm) => firm.IsAbroad ? world.Trade!.Settings.Countries[firm.Country].Name : world.Goods.Settings.Regions[firm.Region].Name;

        /// <summary>What business is like in every other country.</summary>
        public static List<FirmNationQuote> Nations(GameWorld world)
        {
            var all = new List<FirmNationQuote>();
            if (!world.HasFirms || !world.Firms.WorksAbroad) return all;
            for (int c = 0; c < world.Trade!.Settings.Countries.Count; c++) all.Add(NationQuote(world, c));
            return all;
        }

        private static FirmNationQuote NationQuote(GameWorld world, int country)
        {
            TradeCountry item = world.Trade!.Settings.Countries[country];
            Surroundings around = world.Firms.Around!(country);
            var quote = new FirmNationQuote
            {
                Id = item.Id, Name = item.Name, Called = item.Called, State = world.NationOfTrade(country).State, Tax = around.Tax, Pay = around.Costs / world.Macro.PriceLevel, Size = item.Size * around.Size, Gap = around.Gap,
            };
            foreach (Firm firm in world.Firms.Firms)
            {
                if (firm.Country != country) continue;
                if (firm.Owner == world.Player) quote.Mine++;
                else if (firm.Owner == null && firm.IsForSale) quote.ForSale++;
            }
            return quote;
        }

        /// <summary>One country with the businesses there, or null.</summary>
        public static FirmNationView? Nation(GameWorld world, string id)
        {
            int country = world.HasFirms && world.Firms.WorksAbroad ? world.Trade!.Settings.Find(id) : -1;
            if (country < 0) return null;
            var view = new FirmNationView { Quote = NationQuote(world, country), Money = NationReader.Of(world, world.Estate.Map.States[world.NationOfTrade(country).State]) };
            foreach (Firm firm in world.Firms.Firms)
            {
                if (firm.Country != country) continue;
                if (firm.Owner == world.Player) view.Mine.Add(Quote(world, firm));
                else if (firm.Owner == null && firm.IsForSale) view.ForSale.Add(Quote(world, firm));
            }
            return view;
        }

        private static FirmQuote Basics(GameWorld world, Firm firm) => new FirmQuote
        {
            Number = firm.Number, Name = firm.Name, Kind = firm.Kind.Name, Region = RegionOf(world, firm), Where = "in " + (firm.IsAbroad ? world.Trade!.Settings.Countries[firm.Country].Called : "the " + RegionOf(world, firm)), CountryId = firm.IsAbroad ? world.Trade!.Settings.Countries[firm.Country].Id : "", Site = firm.Kind.Site, Sites = firm.Sites, Mine = firm.Owner == world.Player,
            Asking = firm.Asking, Sales = firm.LastYear(q => q.Sales), Profit = firm.LastYear(q => q.Profit), Worth = world.Firms.ValueOf(firm), Bills = firm.Bills, IsStopped = firm.StoppedUntil > world.Today, Asks = firm.HasIdea,
            LastProfit = firm.Reports.Count == 0 ? Money.Zero : firm.Reports[firm.Reports.Count - 1].Profit,
        };

        /// <summary>A business that the player owns or could buy, or null.</summary>
        public static FirmView? One(GameWorld world, int number)
        {
            Firm? firm = world.HasFirms ? world.Firms.Find(number) : null;
            if (firm == null || (firm.Owner == null ? !firm.IsForSale : firm.Owner != world.Player)) return null;
            FirmEngine firms = world.Firms;
            Person person = world.PlayerPerson;
            FirmKind kind = firm.Kind;
            var view = new FirmView
            {
                Quote = Quote(world, firm), About = kind.About, Product = kind.Product, Builds = kind.Builds, Good = kind.Good < 0 ? "" : world.Goods.Settings.Goods[kind.Good].Id, Today = world.Today, OwnedSince = firm.OwnedSince,
                Quality = firm.Quality, Reputation = firm.Reputation, Morale = firm.Morale, StoppedUntil = firm.StoppedUntil, Plan = firm.Plan, NextPlan = firm.NextPlan, Control = firm.Control, HasIdea = firm.HasIdea, Idea = firm.Idea, IdeaSite = firm.IdeaSite,
                Manager = firm.Manager, Skill = FirmEngine.SkillNow(firm), OwnerHours = firm.OwnerHours, HoursNeeded = FirmEngine.HoursNeeded(firm), ManagerPay = firm.RunByOwner ? Money.Zero : firms.ManagerPay(firm, firm.Skill),
                FreeHours = Math.Max(0, LifeEngine.MostWeeklyHours - world.Life.PlannedHours(person) - person.ShiftHours + firm.OwnerHours),
                Staff = firm.UsualStaff, SiteCost = firms.SiteCostNow(firm), DaysToOpen = FirmEngine.DaysToOpen(kind, firm.IsAbroad),
                Cash = firms.CashOf(firm), MostOut = firms.MostOut(firm), DailyCosts = firms.DailyCosts(firm), Debt = firm.Debt, DebtRate = firm.DebtRate, Payment = Money.Min(firm.Payment, firm.Debt), Guaranteed = firm.Guaranteed, CanGuarantee = firm.Parent != 0 || (firm.Trust < 0 && world.CanGuarantee(person)),
                Loan = firms.LoanFor(firm, false), GuaranteedLoan = firms.LoanFor(firm, true), ClosesOn = firm.BillsSince.AddDays(FirmEngine.DaysUntilClosed),
                Emergency = firm.Emergency, EmergencyRate = firm.EmergencyRate, EmergencyPayment = Money.Min(firm.Emergency, firm.EmergencyPayment),
                FreeOfTax = Money.Max(Money.Zero, firm.PutIn + firm.TaxedProfit), Basis = FirmEngine.Basis(firm), PassesThrough = firm.PassesThrough, PassesNextYear = firm.PassesNextYear,
                QuickPrice = firms.QuickPrice(firm), Fee = FirmEngine.FeeOn(firm.Asking), TalksFrom = firm.TalksFrom, Current = firm.Current,
            };
            if (firm.IsAbroad)
            {
                view.TaxAbroad = firms.TaxRateOf(firm);
                view.PayAbroad = firms.PayLevel(firm.Country) / world.Macro.PriceLevel;
                view.Abroad = NationReader.Of(world, world.Estate.Map.States[world.NationOfTrade(firm.Country).State]);
            }
            if (kind.IsCasino)
            {
                (view.IsCasino, view.Limits, view.TablesWin, view.Luck) = (true, firm.Tables.Limits, firms.TablesWin(firm), firm.Tables.Luck);
                foreach (Money luck in firm.Tables.Past) view.PastLuck += luck;
                view.Grounds.AddRange(GroundReader.Of(world, firm.Number));
            }
            if (view.Quote.Mine) AddGroup(world, firm, view);
            view.Managers.AddRange(firms.Managers(firm));
            view.Opening.AddRange(firm.Opening);
            for (int i = 0; i < kind.Inputs.Count; i++) view.Materials.Add(Material(world, firm, i));
            view.OnTheWay = firm.OnTheWay;
            view.ExtraRoom = firms.ExtraRoom(firm) * Fix.FromInt(30);
            FreightReader.AddLoads(world, view.Loads, firm.Number);
            GoodsEngine goods = world.Goods;
            if (kind.Way >= 0)
            {
                view.Carries = goods.Settings.Freight.Ways[kind.Way].Name + " freight";
                view.CarryRate = goods.RateOf(kind.Way, firm.Region);
                view.CarryTraffic = goods.TrafficOf(kind.Way, firm.Region);
            }
            else if (kind.Stores)
            {
                view.Carries = "Storage";
                view.CarryRate = goods.StorageRate(firm.Region);
            }
            for (int i = firm.Reports.Count - 1; i >= 0; i--) view.Reports.Add(firm.Reports[i]);
            return view;
        }

        private static MaterialView Material(GameWorld world, Firm firm, int input)
        {
            int good = firm.Kind.Inputs[input].Good;
            GoodSettings settings = world.Goods.Settings.Goods[good];
            FirmStock stock = firm.Stocks[input];
            long daily = world.Firms.DailyNeed(firm, input);
            var view = new MaterialView
            {
                Good = settings.Id, Name = settings.Name, Unit = settings.Unit, Price = world.Firms.MaterialPrice(firm, good), MonthChange = GoodsReader.Change(world.Goods.Goods[good].Days, 30), Share = firm.Kind.Inputs[input].Share,
                DaysComing = (int)Math.Min(9_999, stock.Coming / 1_000 / daily), CanOrder = settings.Moves == GoodMoves.Loads && !firm.IsAbroad, InStore = stock.Value, Days = (int)Math.Min(9_999, stock.Amount / 1_000 / daily), MonthCost = world.Firms.MaterialCost(firm, good, daily * 30),
            };
            FirmContract? contract = firm.Contracts.Find(item => item.Good == good);
            if (contract != null)
            {
                view.HasContract = true;
                view.ContractPrice = contract.UnitPrice;
                view.ContractUntil = contract.Until;
            }
            else foreach (int months in new[] { 6, 12, 24 }) view.Offers.Add((months, world.Firms.ContractPrice(firm, good, months)));
            return view;
        }
    }
}
