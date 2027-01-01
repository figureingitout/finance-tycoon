using System;
using System.Collections.Generic;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    public enum BigOwnerKind { You, YouTogether, YourBusiness, YourTrust, YourFund, HedgeFund, Person, CentralBank, IndexFund, Other }

    /// <summary>Somebody who owns more than 5% of a company.</summary>
    public sealed class BigOwnerView
    {
        public BigOwnerKind Kind;

        /// <summary>The number of the business, trust, hedge fund or person, to open its page.</summary>
        public int Number;
        public string Name = "";

        /// <summary>The page of a fund on the exchange, or empty.</summary>
        public string Id = "";

        /// <summary>What a person's fortune comes from, or a hedge fund's founder.</summary>
        public string About = "";
        public Fix Part;
        public Money Value;
    }

    /// <summary>Finds everyone who owns more than 5% of a company. Never changes the world.</summary>
    internal static class OwnerReader
    {
        /// <summary>Whoever has more than this is named, as the law asks in real life.</summary>
        public static readonly Fix From = Fix.Ratio(5, 100);

        public static void Add(GameWorld world, Company company, CompanyView view)
        {
            if (company.State == CompanyState.Failed || company.State == CompanyState.Bought || company.Shares <= 0) return;
            view.ShowsOwners = true;
            long price = world.Exchange.Listings[company.Listing].Last, mine = 0, named = 0;
            int parts = 0;
            var together = new List<BigOwnerView>();

            bool Name(BigOwnerKind kind, int number, string name, string about, long shares)
            {
                Fix part = Fix.Ratio(shares, company.Shares);
                if (part <= From) return false;
                view.Owners.Add(new BigOwnerView { Kind = kind, Number = number, Name = name, About = about, Part = part, Value = Exchange.Cost(price, shares) });
                return true;
            }

            foreach (BrokerAccount account in world.Broker.Accounts)
            {
                long shares = world.Exchange.Traders[account.Trader].SharesOf(company.Listing);
                if (shares <= 0) continue;
                Firm? firm = world.FirmBehind(account.Actor);
                OwnFund? fund = world.MayHaveFunds ? world.FundOf(world.Player) : null;
                if (fund != null && fund.Actor != account.Actor) fund = null;
                Trust? trust = world.HasFamilies ? world.FamilyOf(world.Player).Trusts.Find(item => item.Actor == account.Actor) : null;
                bool isMine = trust != null || world.DeciderOf(account.Actor) == world.Player;
                (BigOwnerKind kind, int number, string name) = !isMine ? (BigOwnerKind.Other, 0, world.Actors.NameOf(account.Actor)) : account.Actor == world.Player ? (BigOwnerKind.You, 0, "You") : firm != null ? (BigOwnerKind.YourBusiness, firm.Number, firm.Name)
                    : trust != null ? (BigOwnerKind.YourTrust, trust.Number, trust.Name) : fund != null ? (BigOwnerKind.YourFund, 0, fund.Name) : (BigOwnerKind.Other, 0, world.Actors.NameOf(account.Actor));
                if (Name(kind, number, name, "", shares)) named += shares;
                if (!isMine) continue;
                mine += shares;
                parts++;
            }
            // Several small parts in one hand count together.
            if (parts > 1 && Name(BigOwnerKind.YouTogether, 0, "You, all together", "", mine))
            {
                together.Add(view.Owners[view.Owners.Count - 1]);
                view.Owners.RemoveAt(view.Owners.Count - 1);
            }
            if (world.HasInvestors)
                foreach (HedgeFund fund in world.HedgeFunds.Funds)
                {
                    long shares = world.HedgeFunds.SharesOf(fund, company.Listing);
                    if (shares > 0 && Name(BigOwnerKind.HedgeFund, fund.Number, world.HedgeFunds.NameOf(fund), world.HedgeFunds.StyleOf(fund).Founder, shares)) named += shares;
                }
            if (world.HasRichList)
                foreach (RichPlace place in world.RichList())
                    foreach (FamilyStake stake in place.Person.Stakes)
                        if (stake.Listing == company.Listing && Name(BigOwnerKind.Person, place.Person.Number, place.Person.Name, place.Person.Source, stake.Shares)) named += stake.Shares;
            if (world.HasAssets)
                foreach (Fund fund in world.Assets.All())
                {
                    long shares = world.Assets.SharesIn(fund, company.Listing);
                    if (!Name(BigOwnerKind.IndexFund, fund.Listing, fund.Settings.Name, "", shares)) continue;
                    named += shares;
                    view.Owners[view.Owners.Count - 1].Id = fund.Settings.Id;
                }
            if (view.ReservePart > From)
            {
                long shares = world.Exchange.Traders[world.Reserve.Trader].SharesOf(company.Listing);
                if (Name(BigOwnerKind.CentralBank, 0, "The Central Bank", "", shares)) named += shares;
            }
            view.Owners.Sort((a, b) => a.Part != b.Part ? b.Part.CompareTo(a.Part) : a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Number.CompareTo(b.Number));
            view.Owners.InsertRange(0, together);
            // Shares lent to short sellers count for two owners, so all parts together can come to more than the whole company.
            view.EveryoneElse = Fix.Max(Fix.Zero, Fix.One - Fix.Ratio(Math.Min(named, company.Shares), company.Shares));
        }
    }
}
