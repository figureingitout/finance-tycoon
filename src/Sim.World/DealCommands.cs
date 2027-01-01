using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>Asks for shares in a launch, or takes the bid back with zero shares. A new bid replaces the old one.</summary>
    public sealed class BidForLaunch : Command
    {
        public BidForLaunch(int launch, long shares, long limit)
        {
            Launch = launch;
            Shares = shares;
            Limit = limit;
        }

        /// <summary>The number of the launch.</summary>
        public int Launch { get; private set; }
        public long Shares { get; private set; }

        /// <summary>The most to pay for each share, in ten-thousandths of a dollar.</summary>
        public long Limit { get; private set; }
        public override string Kind => "bid_for_launch";

        public override void Sync(StateSync s)
        {
            Launch = s.Value("launch", Launch);
            Shares = s.Value("shares", Shares);
            Limit = s.Value("limit", Limit);
        }
    }

    /// <summary>Adds the companies of a pack that the player opened. The whole list is kept, so the game never needs the file again.</summary>
    public sealed class AddLaunches : Command
    {
        public AddLaunches(string pack, List<LaunchEntry> entries)
        {
            Pack = pack;
            Entries = entries;
        }

        public string Pack { get; private set; }
        public List<LaunchEntry> Entries { get; }
        public override string Kind => "add_launches";

        public override void Sync(StateSync s)
        {
            Pack = s.Value("pack", Pack);
            s.List("entries", Entries, LaunchEntry.Sync);
        }
    }

    /// <summary>Takes a private business to the stock market. It sells new shares to everyone, and the owner keeps the rest.</summary>
    public sealed class GoPublic : Command
    {
        public GoPublic(int firm, string ticker, Fix sold, int asking)
        {
            Firm = firm;
            Ticker = ticker;
            Sold = sold;
            Asking = asking;
        }

        public int Firm { get; private set; }
        public string Ticker { get; private set; }

        /// <summary>The part of the company that goes to new owners.</summary>
        public Fix Sold { get; private set; }

        /// <summary>-1 for a careful price, 0 for what the bank suggests, 1 for a bold price.</summary>
        public int Asking { get; private set; }
        public override string Kind => "go_public";

        public override void Sync(StateSync s)
        {
            Firm = s.Value("firm", Firm);
            Ticker = s.Value("ticker", Ticker);
            Sold = s.Value("sold", Sold);
            Asking = s.Value("asking", Asking);
        }
    }

    /// <summary>Offers a price to everyone who owns shares of a company. The same command again raises the price.</summary>
    public sealed class MakeOffer : Command
    {
        public MakeOffer(string company, long price, Fix wanted, int firm = 0)
        {
            Firm = firm;
            Company = company;
            Price = price;
            Wanted = wanted;
        }

        public string Company { get; private set; }

        /// <summary>For each share, in ten-thousandths of a dollar.</summary>
        public long Price { get; private set; }

        /// <summary>The part of the company to own in the end.</summary>
        public Fix Wanted { get; private set; }

        /// <summary>The business that pays, or 0 for the player's own account.</summary>
        public int Firm { get; private set; }
        public override string Kind => "make_offer";

        public override void Sync(StateSync s)
        {
            Company = s.Value("company", Company);
            Price = s.Value("price", Price);
            Wanted = s.Value("wanted", Wanted);
            Firm = s.Value("firm", Firm);
        }
    }

    public sealed class WithdrawOffer : Command
    {
        public WithdrawOffer(string company) { Company = company; }
        public string Company { get; private set; }
        public override string Kind => "withdraw_offer";
        public override void Sync(StateSync s) => Company = s.Value("company", Company);
    }

    /// <summary>Decides how a listed company is run from the next quarter.</summary>
    public sealed class SetCompanyPlan : Command
    {
        public SetCompanyPlan(string company, CompanyPlan plan, bool automatic)
        {
            Company = company;
            Plan = plan;
            Automatic = automatic;
        }

        public string Company { get; private set; }
        public CompanyPlan Plan { get; private set; }

        /// <summary>True to leave it to the company's managers, who keep to the usual plan.</summary>
        public bool Automatic { get; private set; }
        public override string Kind => "set_company_plan";

        public override void Sync(StateSync s)
        {
            Company = s.Value("company", Company);
            s.Group("plan", x => Plan = CompanyPlan.Sync(x, Plan));
            Automatic = s.Value("automatic", Automatic);
        }
    }

    /// <summary>The company sells new shares and keeps the money. Everyone then owns a smaller part of it.</summary>
    public sealed class IssueShares : Command
    {
        public IssueShares(string company, Fix part)
        {
            Company = company;
            Part = part;
        }

        public string Company { get; private set; }
        public Fix Part { get; private set; }
        public override string Kind => "issue_shares";

        public override void Sync(StateSync s)
        {
            Company = s.Value("company", Company);
            Part = s.Value("part", Part);
        }
    }

    /// <summary>Every share of a company becomes several, or several become one. What anybody owns stays worth the same.</summary>
    public sealed class SplitShares : Command
    {
        public SplitShares(string company, int parts, bool merge)
        {
            Company = company;
            Parts = parts;
            Merge = merge;
        }

        public string Company { get; private set; }

        /// <summary>How many new shares one old one becomes, or how many old ones become one new one.</summary>
        public int Parts { get; private set; }
        public bool Merge { get; private set; }
        public override string Kind => "split_shares";

        public override void Sync(StateSync s)
        {
            Company = s.Value("company", Company);
            Parts = s.Value("parts", Parts);
            Merge = s.Value("merge", Merge);
        }
    }
}
