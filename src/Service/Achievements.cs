using System;
using System.Collections.Generic;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Something worth remembering. It never unlocks anything and never pays anything.</summary>
    public sealed class Achievement
    {
        public readonly string Id;
        public readonly string Group;
        public readonly string Title;
        public readonly string Text;
        internal readonly Func<GameWorld, RunMarks, bool> IsEarned;

        internal Achievement(string id, string group, string title, string text, Func<GameWorld, RunMarks, bool> isEarned)
        {
            Id = id;
            Group = group;
            Title = title;
            Text = text;
            IsEarned = isEarned;
        }
    }

    /// <summary>What someone with this much is called.</summary>
    public readonly struct WealthTitle
    {
        public readonly string Name;
        public readonly Money From;

        public WealthTitle(string name, long dollars)
        {
            Name = name;
            From = Money.FromUnits(dollars);
        }
    }

    /// <summary>All achievements and titles. IDs are saved, so they never change.</summary>
    public static class Honors
    {
        private const string Life = "Everyday life", Home = "Family", Good = "Giving and your name", Investing = "Investing", Business = "Business", Property = "Property and banking", Wealth = "Wealth";
        private const int YearDays = 365;

        /// <summary>Lowest first. Anyone below the first is in debt.</summary>
        public static readonly IReadOnlyList<WealthTitle> Titles = new[]
        {
            new WealthTitle("Newcomer", 0), new WealthTitle("Saver", 10_000), new WealthTitle("Investor", 100_000), new WealthTitle("Millionaire", 1_000_000),
            new WealthTitle("Multimillionaire", 10_000_000), new WealthTitle("Magnate", 100_000_000), new WealthTitle("Billionaire", 1_000_000_000),
            new WealthTitle("Tycoon", 10_000_000_000), new WealthTitle("Titan", 100_000_000_000), new WealthTitle("Trillionaire", 1_000_000_000_000),
        };

        public static readonly IReadOnlyList<Achievement> All = new[]
        {
            new Achievement("job_year", Life, "Settled in", "Keep the same job for a year.", (world, marks) => world.PlayerPerson is { Job: { Length: > 0 } } me && world.Today.DayNumber - me.JobStarted.DayNumber >= YearDays),
            new Achievement("course", Life, "Back to school", "Finish a course.", (world, marks) => world.PlayerPerson.FinishedCourses.Count > 0),
            new Achievement("cushion", Life, "Rainy-day fund", "Have $10,000 in the bank.", (world, marks) => Grew(world, 10_000) && world.GetAccount(world.PlayerCash).Balance >= Money.FromUnits(10_000)),
            new Achievement("good_score", Life, "Trusted", "Reach a credit score of 750.", (world, marks) => world.Life.ScoreOf(world.PlayerPerson, world.Today).Value >= 750),
            new Achievement("debt_free", Life, "Debt free", "Owe $1,000 or more, then pay all of it back.", (world, marks) => marks.OwedOnce && Owed(world) <= Money.Zero),
            new Achievement("bankrupt_back", Life, "Second chance", "Have $100,000 again after a bankruptcy.", (world, marks) => world.PlayerPerson.Credit.Bankruptcies.Count > 0 && !world.PlayerPerson.Credit.Filing && marks.Worth >= Money.FromUnits(100_000)),

            new Achievement("married", Home, "Together", "Get married.", (world, marks) => InFamily(world, family => family.Partner?.Tie == FamilyTie.Married)),
            new Achievement("first_child", Home, "Room for one more", "Welcome a child.", (world, marks) => InFamily(world, family => family.Relatives.Exists(item => item.Tie == FamilyTie.Child))),
            new Achievement("close_family", Home, "Always there", "Be close to your partner and to every one of two children or more, at 85 or higher.", (world, marks) => InFamily(world, family => family.Partner?.Tie == FamilyTie.Married
                && family.Partner.Closeness >= Fix.FromInt(85) && family.Children().Count >= 2 && family.Children().TrueForAll(item => item.Closeness >= Fix.FromInt(85)))),
            new Achievement("grandparent", Home, "A bigger table", "Have a grandchild.", (world, marks) => InFamily(world, family => family.Relatives.Exists(item => item.Tie == FamilyTie.Grandchild))),
            new Achievement("trust", Home, "For later", "Give $100,000 to a family trust.", (world, marks) => InFamily(world, family => family.Trusts.Exists(item => item.Given >= Money.FromUnits(100_000)))),
            new Achievement("passed_on", Home, "Passed on", "Carry on as your child.", (world, marks) => InFamily(world, family => family.Generation >= 2)),
            new Achievement("dynasty", Home, "A family name", "Reach the fourth generation.", (world, marks) => InFamily(world, family => family.Generation >= 4)),

            new Achievement("first_gift", Good, "A hand up", "Give something to a good cause.", (world, marks) => Given(world) > Money.Zero),
            new Achievement("first_name", Good, "Written in brass", "See your name on a wall.", (world, marks) => Named(world, gift => true)),
            new Achievement("name_building", Good, "Brick by brick", "Open a whole building that carries your name.", (world, marks) => Named(world, gift => world.KindOf(gift).IsBuilding)),
            new Achievement("name_country", Good, "From sea to sea", "Pay for something in every state.", (world, marks) => Named(world, gift => world.KindOf(gift).IsCountry)),
            new Achievement("gave_million", Good, "More than enough", "Give away $1 million.", (world, marks) => Given(world) >= Money.FromUnits(1_000_000)),
            new Achievement("gave_billion", Good, "You cannot take it with you", "Give away $1 billion.", (world, marks) => Given(world) >= Money.FromUnits(1_000_000_000)),
            new Achievement("trusted_all", Good, "A good name", "Be liked by owners, builders, staff, tenants and the town at the same time.", (world, marks) => LikedByAll(world)),

            new Achievement("first_share", Investing, "Part owner", "Own a share of a company.", (world, marks) => Different(world) >= 1),
            new Achievement("five_shares", Investing, "Not all in one basket", "Own shares of five companies at once.", (world, marks) => Different(world) >= 5),
            new Achievement("long_hold", Investing, "Patience", "Hold the same shares for five years.", (world, marks) => world.PlayerBroker != null && world.PlayerBroker.Lots.Exists(lot => lot.Shares > 0 && world.Today.DayNumber - lot.Opened.DayNumber >= 5 * YearDays)),
            new Achievement("good_year", Investing, "A very good year", "Earn 25% on your brokerage account in one calendar year.", (world, marks) => marks.BestYear >= Fix.Ratio(25, 100)),
            new Achievement("contract", Investing, "Settled every evening", "Hold a future or a currency.", (world, marks) => world.PlayerBroker != null && world.PlayerBroker.Contracts.Count > 0),
            new Achievement("storm", Investing, "Through the storm", "Come out of a recession richer than you went in, with $10,000 in shares at both ends.", (world, marks) => marks.BeatRecession),
            new Achievement("recovered", Investing, "Knocked down, not out", "Lose 30% of $10,000 or more, then get back above where you were.", (world, marks) => marks.Recovered),

            new Achievement("first_firm", Business, "Your own boss", "Own a business.", (world, marks) => Firms(world) >= 1),
            new Achievement("ten_firms", Business, "Ten front doors", "Own ten businesses at once.", (world, marks) => Firms(world) >= 10),
            new Achievement("went_public", Business, "Going public", "Take a business of yours to the exchange.", (world, marks) => AnyCompany(world, company => company.Founder == world.Player.Value)),
            new Achievement("big_owner", Business, "Hard to ignore", "Own more than 5% of a company on the exchange.", (world, marks) => AnyCompany(world, company => world.PartOf(world.Player, company) > Fix.Ratio(5, 100))),
            new Achievement("in_charge", Business, "In charge", "Run a company on the exchange.", (world, marks) => Runs(world) >= 1),
            new Achievement("group", Business, "The group", "Run five companies on the exchange at once.", (world, marks) => Runs(world) >= 5),
            new Achievement("profit", Business, "Serious business", "Run businesses that earn $10 million in a year.", (world, marks) => marks.BestProfit >= Money.FromUnits(10_000_000)),

            new Achievement("home", Property, "Home at last", "Own the home you live in.", (world, marks) => world.PlayerPerson.OwnsHome),
            new Achievement("landlord", Property, "Landlord", "Collect rent on a building of yours.", (world, marks) => AnyLot(world, lot => lot.LastRent > Money.Zero)),
            new Achievement("ten_lots", Property, "Around the block", "Own ten lots at once.", (world, marks) => Lots(world) >= 10),
            new Achievement("skyscraper", Property, "Part of the skyline", "Own a skyscraper, a building with 40 floors or more.", (world, marks) => AnyLot(world, lot => IsSkyscraper(world, lot))),
            new Achievement("banker", Property, "Banker", "Own a bank.", (world, marks) => AnyBank(world, bank => true)),
            new Achievement("safe_bank", Property, "Safe as houses", "Own a bank for a year that lends properly and keeps 15% capital.", (world, marks) => marks.BestBank >= Fix.Ratio(15, 100)),

            Reach("worth_100k", "Six figures", 100_000), Reach("worth_1m", "First million", 1_000_000), Reach("worth_10m", "Eight figures", 10_000_000),
            Reach("worth_100m", "Nine figures", 100_000_000), Reach("worth_1b", "Three commas", 1_000_000_000), Reach("worth_10b", "Ten billion", 10_000_000_000),
            Reach("worth_100b", "Eleven zeros", 100_000_000_000), Reach("worth_1t", "Four commas", 1_000_000_000_000),
            new Achievement("listed", Wealth, "On the list", "Get onto the world's rich list.", (world, marks) => Place(world, marks, world.RichListLength)),
            new Achievement("top_ten", Wealth, "Top ten", "Be one of the ten richest people in the world.", (world, marks) => Place(world, marks, 10)),
            new Achievement("richest", Wealth, "Number one", "Be the richest person in the world.", (world, marks) => Place(world, marks, 1)),
            new Achievement("goal", Wealth, "As planned", "Reach the money goal you chose at the start.", (world, marks) => world.Rules.Mode == GameMode.WealthTarget && world.Goal.IsDone && !world.Goal.EndedEarly),
        };

        public static Achievement? Find(string id)
        {
            foreach (Achievement item in All) if (item.Id == id) return item;
            return null;
        }

        public static string TitleOf(Money worth)
        {
            string name = "In debt";
            foreach (WealthTitle title in Titles) if (worth >= title.From) name = title.Name;
            return name;
        }

        /// <summary>The next title above this much, or null at the top.</summary>
        public static WealthTitle? TitleAfter(Money worth)
        {
            foreach (WealthTitle title in Titles) if (title.From > worth) return title;
            return null;
        }

        private static Achievement Reach(string id, string title, long dollars) =>
            new Achievement(id, Wealth, title, "Reach a net worth of " + Money.FromUnits(dollars).Said + ".", (world, marks) => Grew(world, dollars) && marks.Worth >= Money.FromUnits(dollars));

        /// <summary>False if the run was started with that much already.</summary>
        private static bool Grew(GameWorld world, long dollars) => world.Rules.StartingCash < Money.FromUnits(dollars);

        private static bool Place(GameWorld world, RunMarks marks, int place) => world.HasRichList && marks.Worth > world.Rules.StartingCash && world.PlaceOf(marks.Worth) <= place;

        internal static Money Owed(GameWorld world) => world.PlayerPerson.Credit.Owed() + (world.PlayerBroker?.Loan ?? Money.Zero);

        private static Money Given(GameWorld world) => world.HasGiving && world.FindName(world.Player) is GoodName name ? name.Given : Money.Zero;

        private static bool Named(GameWorld world, Predicate<NamedGift> counts)
        {
            if (world.HasGiving) foreach (NamedGift gift in world.NamedGifts) if (gift.Giver == world.Player && gift.IsOpen && counts(gift)) return true;
            return false;
        }

        /// <summary>From this many points on a group likes the player.</summary>
        private const int Liked = 15;

        private static bool LikedByAll(GameWorld world)
        {
            if (!world.HasGiving) return false;
            foreach (TrustGroup group in Enum.GetValues(typeof(TrustGroup))) if (world.TrustOf(world.Player, group) < Fix.FromInt(Liked)) return false;
            return true;
        }

        private static bool InFamily(GameWorld world, Func<Family, bool> fits) => world.HasFamilies && fits(world.FamilyOf(world.Player));

        private static int Different(GameWorld world)
        {
            if (world.PlayerBroker == null) return 0;
            var seen = new HashSet<int>();
            foreach (Sim.Markets.Lot lot in world.PlayerBroker.Lots) if (lot.Shares > 0 && world.Companies.At(lot.Listing) != null) seen.Add(lot.Listing);
            return seen.Count;
        }

        private static int Firms(GameWorld world)
        {
            int count = 0;
            if (world.HasFirms) foreach (Firm firm in world.Firms.Firms) if (firm.Owner == world.Player) count++;
            return count;
        }

        private static int Runs(GameWorld world)
        {
            int count = 0;
            if (world.HasMarket) foreach (Company company in world.Companies.Companies) if (company.Boss == world.Player.Value) count++;
            return count;
        }

        private static bool AnyCompany(GameWorld world, Func<Company, bool> fits)
        {
            if (world.HasMarket) foreach (Company company in world.Companies.Companies) if (fits(company)) return true;
            return false;
        }

        private static int Lots(GameWorld world)
        {
            int count = 0;
            if (world.HasEstate) foreach (Holding lot in world.Estate.Holdings) if (lot.Owner == world.Player) count++;
            return count;
        }

        private static bool AnyLot(GameWorld world, Func<Holding, bool> fits)
        {
            if (world.HasEstate) foreach (Holding lot in world.Estate.Holdings) if (lot.Owner == world.Player && fits(lot)) return true;
            return false;
        }

        /// <summary>From this many floors on, a building is a skyscraper.</summary>
        private const int FloorsOfSkyscraper = 40;

        internal static int FloorsOf(GameWorld world, Holding lot) => world.Estate.KindOf(lot) is BuildingKind kind ? kind.Floors + lot.ExtraFloors : 0;
        internal static bool IsSkyscraper(GameWorld world, Holding lot) => FloorsOf(world, lot) >= FloorsOfSkyscraper;

        private static bool AnyBank(GameWorld world, Func<Bank, bool> fits)
        {
            if (world.HasBanks) foreach (Bank bank in world.Banks.Banks) if (bank.Owner == world.Player && fits(bank)) return true;
            return false;
        }
    }
}
