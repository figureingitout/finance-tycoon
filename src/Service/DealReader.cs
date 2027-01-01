using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Builds what screens show about share launches, new businesses and takeovers. Never changes the world.</summary>
    internal static class DealReader
    {
        public static LaunchesView Launches(GameWorld world)
        {
            var view = new LaunchesView { Exists = world.HasMarket, HasAccount = world.PlayerBroker != null };
            if (!world.HasMarket) return view;
            if (world.PlayerBroker != null) view.FreeCash = world.Broker.FreeCash(world.PlayerBroker);
            foreach (Launch launch in world.Launches) view.Open.Add(One(world, launch));
            foreach (LaunchEntry entry in world.ComingLaunches)
                view.Coming.Add(new ComingLaunchView { Name = entry.Name, Business = entry.Business, Sector = entry.Sector, Date = entry.Date, Worth = entry.Valuation * world.Macro.Size, Opens = GameWorld.OpensOn(entry) });
            return view;
        }

        /// <summary>News about launches names the company but not its page, because the company is not listed yet.</summary>
        public static IReadOnlyList<NewsItem> Linked(GameWorld world, IReadOnlyList<NewsItem> news)
        {
            if (!world.HasMarket) return news;
            foreach (NewsItem item in news)
            {
                item.Launch = 0;
                item.Listed = "";
                if (item.Group != NewsGroup.Companies || item.Company.Length > 0) continue;
                foreach (Launch launch in world.Launches) if (IsAbout(item, launch.Settings.Name)) item.Launch = launch.Number;
                if (item.Launch > 0) continue;
                foreach (Company company in world.Companies.Companies) if (company.State != CompanyState.Bought && IsAbout(item, company.Settings.Name)) item.Listed = company.Settings.Id;
            }
            return news;
        }

        private static bool IsAbout(NewsItem item, string name) => item.Text.StartsWith(name + " ", StringComparison.Ordinal);

        private static LaunchView One(GameWorld world, Launch launch)
        {
            CompanySettings s = launch.Settings;
            Firm? firm = launch.Firm == 0 ? null : world.Firms.Find(launch.Firm);
            LaunchBid? bid = launch.Bids.Find(item => item.Actor == world.Player);
            Fix size = world.Macro.Size;
            return new LaunchView
            {
                Number = launch.Number, Name = firm?.Name ?? s.Name, Ticker = s.Ticker, Sector = s.Sector, Business = s.Business, Mine = firm != null && firm.Owner == world.Player,
                Offered = launch.Offered, Sold = Fix.Ratio(launch.Offered, launch.Shares), Low = launch.Low, High = launch.High, MostPrice = launch.High * 11 / 10, MostShares = GameWorld.MostToBid(launch), Closes = launch.Closes,
                WorthLow = Exchange.Cost(launch.Low, launch.Shares), WorthHigh = Exchange.Cost(launch.High, launch.Shares),
                Sales = firm != null ? firm.LastYear(q => q.Sales) : s.Revenue * size, Profit = firm != null ? firm.LastYear(q => q.Profit) : s.Revenue * size * (s.NormalMargin + s.MarginGap),
                Cash = firm != null ? world.Firms.CashOf(firm) : s.Cash * size, Debt = firm != null ? firm.Debt : s.Debt * size,
                Bids = world.BidsSoFar(launch), MyShares = bid?.Shares ?? 0, MyLimit = bid?.Limit ?? 0, MySetAside = bid?.SetAside ?? Money.Zero, Waits = world.Reserve.ApprovesLaunches && !world.Reserve.HasApproved(launch.Number),
            };
        }

        /// <param name="nation">Three letters, or empty for home.</param>
        public static StartFirmView Starts(GameWorld world, string nation = "")
        {
            int country = nation.Length > 0 && world.HasFirms && world.Firms.WorksAbroad ? world.Trade!.Settings.Find(nation) : -1;
            Person person = world.PlayerPerson;
            var view = new StartFirmView { Cash = world.GetAccount(world.PlayerCash).Balance, FreeHours = Math.Max(0, LifeEngine.MostWeeklyHours - world.Life.PlannedHours(person) - person.ShiftHours) };
            if (!world.HasFirms || (nation.Length > 0 && country < 0)) return view;
            view.WorksAbroad = world.Firms.WorksAbroad;
            if (country >= 0) view.Nation = FirmReader.Nation(world, nation)!.Quote;
            foreach (FirmKind kind in world.Firms.Settings.Kinds)
            {
                if (country >= 0 && !FirmEngine.CanGoAbroad(kind)) continue;
                (Money site, Money papers, Money reserve) = world.Firms.StartCosts(kind, country);
                view.Kinds.Add(new StartKindView
                {
                    Id = kind.Id, Name = kind.Name, About = kind.About, Site = kind.Site, SiteCost = site, Papers = papers, Reserve = reserve, SiteSales = kind.SiteSales * (country < 0 ? world.Macro.PriceLevel : world.Firms.UsualPrice(kind, -1, country)),
                    DaysToOpen = FirmEngine.DaysToOpen(kind, country >= 0), HoursNeeded = kind.BossHours, Staff = (int)Math.Round((Fix.FromInt(kind.Staff) * world.Firms.HandsIn(kind, country)).ToDecimal()),
                    ManagerPay = country < 0 ? Money.Zero : world.Firms.ManagerPay(kind, country, 1, Fix.Ratio(35, 100)), HasCity = country < 0 && kind.IsCasino && world.HasCasinos && world.HasEstate,
                });
            }
            view.Kinds.Sort((a, b) => a.Needed != b.Needed ? a.Needed.CompareTo(b.Needed) : string.CompareOrdinal(a.Id, b.Id));
            foreach (RegionSettings region in world.Goods.Settings.Regions) view.Regions.Add((region.Id, region.Name));
            if (!view.Kinds.Exists(kind => kind.HasCity)) return view;
            MapSettings map = world.Estate.Map;
            var order = new List<int>();
            for (int i = 0; i < map.Cities.Count; i++) if (!map.IsAbroad(i)) order.Add(i);
            int Known(int city) => (world.Settings.Casinos!.Places.FindIndex(place => place.City == city) + order.Count + 1) % (order.Count + 1);
            order.Sort((a, b) => Known(a) != Known(b) ? Known(a).CompareTo(Known(b)) : map.Cities[a].Size != map.Cities[b].Size ? map.Cities[b].Size.CompareTo(map.Cities[a].Size) : a.CompareTo(b));
            foreach (int i in order) view.Cities.Add((map.Cities[i].Id, map.PlaceName(i), world.Goods.Settings.Regions[map.Cities[i].Region].Id));
            return view;
        }

        public static GoPublicView? GoPublic(GameWorld world, int number, Fix sold)
        {
            Firm? firm = world.HasFirms ? world.Firms.Find(number) : null;
            if (firm == null || firm.Owner != world.Player) return null;
            Fix part = Fix.Clamp(sold, GameWorld.LeastSold, GameWorld.MostSold);
            Money worth = world.WorthAsPublic(firm, part), raised = worth * part;
            return new GoPublicView
            {
                Name = firm.Name, Problem = world.WhyNotPublic(firm) ?? "", Launch = world.LaunchOf(firm)?.Number ?? 0, Worth = worth, Raised = raised, Fee = raised * GameWorld.LaunchFee, Spare = world.SpareForLaunch(firm), Days = GameWorld.BidDays,
            };
        }

        /// <summary>Who owns and runs a company, and what is going on with it.</summary>
        public static void AddOwners(GameWorld world, Company company, CompanyView view)
        {
            view.State = company.State;
            view.Ends = company.Ends;
            view.PaidPerShare = company.PaidPerShare;
            view.CourtUntil = company.CourtUntil;
            view.Case = world.CaseOf(company.Listing);
            view.Emergency = company.Emergency;
            view.EmergencyRate = company.EmergencyRate;
            view.ReservePart = world.ReservePartOf(company);
            if (company.Buyer >= 0)
            {
                Company buyer = world.Companies.At(company.Buyer)!;
                view.BuyerId = buyer.Settings.Id;
                view.Buyer = buyer.Settings.Name;
            }
            view.MyPart = world.PartOf(world.Player, company);
            OwnerReader.Add(world, company, view);
            view.IsMine = company.Boss == world.Player.Value;
            if (company.State != CompanyState.Listed) return;
            TakeoverOffer? offer = world.OfferFor(company.Listing);
            if (offer != null && world.DeciderOf(offer.Actor) == world.Player)
            {
                view.Offer = new OfferView
                {
                    Price = offer.Price, Wanted = offer.Wanted, Closes = offer.Closes, SetAside = offer.SetAside, RivalPrice = offer.RivalPrice,
                    Rival = offer.Rival < 0 ? "" : world.Companies.At(offer.Rival)!.Settings.Name,
                };
                if (offer.Actor != world.Player && world.FirmBehind(offer.Actor) is Firm payer) (view.Offer.Firm, view.Offer.Payer) = (payer.Number, payer.Name);
            }
            if (!view.IsMine) return;
            var control = new ControlView
            {
                Plan = company.Plan, NextPlan = company.NextPlan, Usual = CompanyPlan.Usual(company.Settings), Automatic = company.Automatic, MostDebt = CompanyPlan.MostDebt(company.Settings), Staff = world.Companies.StaffOf(company),
                NextQuarter = world.Today.Quarter == 4 ? GameDate.Of(world.Today.Year + 1, 1, 1) : GameDate.Of(world.Today.Year, world.Today.Quarter * 3 + 1, 1), MayIssueFrom = world.MayIssueFrom(company), IssuePrice = world.IssuePrice(company), OnlyAsFounder = view.MyPart <= Fix.Ratio(1, 2), LossQuarters = company.LossQuarters,
            };
            Fix skill = world.PlayerPerson.Skills.Management * Fix.Ratio(1, 100);
            for (int i = 0; i < CompanyPlan.Levers; i++) control.Advice.Add(world.Companies.Advice(company, (PlanLever)i, skill, world.Seed, world.Today));
            foreach (bool merge in new[] { false, true })
            {
                foreach (int parts in GameWorld.SplitParts)
                {
                    string why = world.WhyNoSplit(company, parts, merge);
                    if (why.Length == 0) control.Splits.Add((parts, merge, GameWorld.PriceAfter(world.Exchange.Listings[company.Listing].Last, parts, merge)));
                    else if (control.WhyNoSplits.Length == 0) control.WhyNoSplits = why;
                }
            }
            if (control.Splits.Count > 0) control.WhyNoSplits = "";
            view.Control = control;
        }

        /// <summary>Null for a company that cannot be bought.</summary>
        public static OfferPlanView? Offer(GameWorld world, string id, long price, Fix wanted, int number)
        {
            Company? company = world.HasMarket ? world.Companies.Find(id) : null;
            if (company == null || company.State != CompanyState.Listed) return null;
            TakeoverOffer? open = world.OfferFor(company.Listing);
            long last = world.Exchange.Listings[company.Listing].Last;
            var view = new OfferPlanView { BoardPrice = world.BoardPrice(company), LowestPrice = open == null ? last : Math.Max(open.Price, open.RivalPrice) + 100 };
            Firm? firm = number == 0 || !world.HasFirms ? null : world.Firms.Find(number);
            BrokerAccount? account = number == GameWorld.FundNumber ? MarketReader.FundAccount(world) : firm == null ? world.PlayerBroker : world.Broker.AccountOf(firm.Actor);
            if (account != null) view.FreeCash = world.Broker.FreeCash(account) + (open != null && open.Actor == account.Actor ? open.SetAside : Money.Zero);
            if (firm != null) view.FreeCash += world.Firms.CashOf(firm);
            if (price <= 0) return view;
            long shares = Math.Max(0, WideMath.MulDiv(company.Shares, wanted.Raw, Fix.Scale) - Math.Max(0, world.SharesOfGroup(world.Player, company.Listing)));
            view.Cost = Exchange.Cost(price, shares);
            view.Fee = open == null ? view.Cost * GameWorld.OfferFee : Money.Zero;
            view.Expected = world.ExpectedPart(world.PlayerPerson, company, price, wanted);
            return view;
        }
    }
}
