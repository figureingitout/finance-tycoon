using System;
using System.Collections.Generic;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.World
{
    /// <summary>Funds and bonds: when they pay, when they end, and how they fit into the trading day.</summary>
    public sealed partial class GameWorld
    {
        /// <summary>A fund below $5 is merged, ten units into one, so that a cent is never a big part of its price.</summary>
        private const long MergeBelow = 50_000;
        private const int MergeParts = 10;

        private AssetEngine? _assets;
        private AssetTraders? _assetTraders;
        private readonly List<FundChange> _fundChanges = new List<FundChange>();

        public bool HasAssets => _assets != null;
        public AssetEngine Assets => _assets ?? throw new InvalidOperationException("This world has no funds or bonds.");

        private void OpenAssets(AssetsSettings settings)
        {
            _assets = new AssetEngine(settings, Rng.ForStream(Seed, "assets"), _macro, Companies, Exchange, Today);
            _assetTraders = new AssetTraders(Exchange, _assets, _ledger, OutsideAccount, Rng.ForStream(Seed, "asset traders"));
            _assetTraders.HandOut();
            _crowd!.SettleClientMoney();
            _crowd.ForFunds = _assets.SharesForFunds;
            AssetHistory.Fill(Exchange, _assets, Rng.ForStream(Seed, "asset history"));
        }

        private void SyncAssets(StateSync s)
        {
            bool open = s.Value("open", HasAssets);
            if (!open)
            {
                // A game saved before there were funds and bonds. They are listed now, at today's prices and rates.
                if (s.Loading && Settings.Assets != null) OpenAssets(Settings.Assets);
                return;
            }
            if (!HasAssets) throw new ArgumentException("This save has funds and bonds, but these settings have none.");
            s.Group("engine", Assets.Sync);
            s.Group("traders", _assetTraders!.Sync);
        }

        private bool PaysInterest(int listing)
        {
            if (_assets == null) return false;
            Fund? fund = _assets.FundAt(listing);
            return fund == null ? _assets.BondAt(listing) != null : fund.Settings.Kind == FundKind.GovernmentBonds || fund.Settings.Kind == FundKind.CompanyBonds;
        }

        /// <summary>Shares open first. Funds are then priced from the shares inside them, so nobody can trade on an old price.</summary>
        private void OpenExchange()
        {
            for (int i = 0; i < Exchange.Listings.Count; i++)
            {
                if (IsShare(i)) Exchange.OpenPart(i, 1);
            }
            if (_assets != null)
            {
                _assets.Update();
                _assetTraders!.Trade(Hour);
                for (int i = 0; i < Exchange.Listings.Count; i++)
                {
                    if (!IsShare(i)) Exchange.OpenPart(i, 1);
                }
            }
            Exchange.FinishOpening();
        }

        private void TradeAssets()
        {
            if (_assets == null) return;
            _assets.StepHour();
            _assetTraders!.Trade(Hour);
        }

        private void CloseAssets()
        {
            if (_assets == null) return;
            _assets.Close(Today, _fundChanges);
            _assetTraders!.SwapUnits();
            foreach (FundChange change in _fundChanges)
                _companyNews.Add(new CompanyNews(change.Company, change.Joined ? CompanyNewsKind.JoinedFund : CompanyNewsKind.LeftFund, Fix.FromInt(change.Fund)));
            _fundChanges.Clear();
            AnnounceCompanies();
        }

        /// <summary>Payouts, repayments, splits and missed payments, before trading starts.</summary>
        private void AssetMorning(bool weekday)
        {
            if (_assets == null) return;
            _assets.StepDay(Today);
            if (!weekday) return;
            foreach (Company company in Companies.Companies)
            {
                if (company.Rating != CreditRating.D || company.State != CompanyState.Listed) continue;
                if (Companies.IsSmall(company) && !Assets.HasBonds(company.Listing)) BeginToFail(company);
                else MissPayment(company);
            }
            foreach (Fund fund in _assets.Funds)
            {
                if (fund.PaysOut && Today >= fund.NextPayout) PayOut(fund);
                Resize(fund);
            }
            foreach (Bond bond in _assets.Bonds)
            {
                if (Today >= bond.NextPayment) PayInterest(bond);
            }
        }

        private void PayOut(Fund fund)
        {
            long perUnit = fund.Collected;
            if (perUnit > 0) Exchange.PayDividend(fund.Listing, OutsideAccount, perUnit, (trader, amount) => Broker.RecordDividend(trader, fund.Listing, amount));
            Assets.RecordPayout(fund, perUnit);
        }

        private void PayInterest(Bond bond)
        {
            Exchange.PayDividend(bond.Listing, OutsideAccount, bond.Payment, (trader, amount) => Broker.RecordDividend(trader, bond.Listing, amount));
            Assets.RecordPayment(bond);
            if (bond.PaymentsLeft == 0) PayBack(bond, Bond.Face);
        }

        private void PayBack(Bond bond, long perUnit)
        {
            Exchange.Redeem(bond.Listing, OutsideAccount, perUnit, (trader, held, amount) => Broker.RecordClosing(trader, bond.Listing, held, amount, true));
            Broker.DropOrders(bond.Listing);

            // Messages about the old bond go out before the new one takes its place.
            HandleBrokerEvents();
            Assets.Renew(bond);
            Exchange.Reissue(bond.Listing, bond.Value);
            _assetTraders!.BuyNew(bond);
        }

        /// <summary>A company cannot pay its lenders. They settle for part of the money, and the company carries on.</summary>
        private void MissPayment(Company company)
        {
            Companies.AgreeOnLess(company, Fix.One - AssetEngine.PaidInDefault);
            Assets.RecordDefault();
            foreach (Bond bond in Assets.Bonds)
            {
                if (bond.Issuer == company.Listing) PayBack(bond, WideMath.MulDiv(Bond.Face, AssetEngine.PaidInDefault.Raw, Fix.Scale));
            }
            _companyNews.Add(new CompanyNews(company.Listing, CompanyNewsKind.MissedPayment, AssetEngine.PaidInDefault - Fix.One));
        }

        /// <summary>Splits units that became dear and merges ones that became too cheap.</summary>
        private void Resize(Fund fund)
        {
            int listing = fund.Listing;
            long price = Exchange.Listings[listing].Last;
            bool holds = PlayerBroker != null && Broker.SharesOf(PlayerBroker, listing) != 0;
            if (price >= SplitFrom)
            {
                int parts = (int)Math.Min(20, price / PriceAfterSplit);
                Exchange.Split(listing, parts);
                Broker.RecordSplit(listing, parts);
                Assets.RecordFundSplit(fund, parts, false);
                if (holds) Tell(Player, NoticeKind.Info, "Each of your " + NameOf(listing) + " shares became " + parts + " shares, each worth that much less. Your total is the same.", NoticeTopic.Orders, Money.Zero, listing);
            }
            else if (price < MergeBelow)
            {
                Exchange.Merge(listing, MergeParts, OutsideAccount, (trader, held, amount) => Broker.RecordClosing(trader, listing, held, amount, false));
                Broker.RecordMerge(listing, MergeParts);
                Assets.RecordFundSplit(fund, MergeParts, true);
                if (holds) Tell(Player, NoticeKind.Info, "Every " + MergeParts + " of your " + NameOf(listing) + " shares became 1 share worth " + MergeParts + " times as much. Any left over were paid out.", NoticeTopic.Orders, Money.Zero, listing);
            }
        }
    }
}
