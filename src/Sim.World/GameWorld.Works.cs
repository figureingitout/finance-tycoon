using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>Building: what clients order on their lots, the jobs of other clients, and what both sides hear about them.</summary>
    public sealed partial class GameWorld
    {
        private const int MostCityJobs = 40;

        /// <summary>What usual builders ask today for a building of this kind.</summary>
        public Money BuildPrice(Holding holding, int building)
        {
            BuildingKind kind = Estate.Map.Buildings[building];
            return Firms.UsualPriceOf(BaseCost(kind), kind.Area, RegionOf(holding.Lot));
        }

        /// <summary>The building job on a lot, or null.</summary>
        public Job? JobOn(int lot) => _firms?.JobOn(lot);

        public int RegionOf(int lot) => Estate.Map.Cities[Estate.Map.Neighborhoods[LotMaker.PlaceOf(lot)].City].Region;

        private static Money BaseCost(BuildingKind kind) => kind.BuildCost * Fix.FromInt(kind.Area);

        /// <summary>Tearing a building down costs a part of what putting it up does.</summary>
        public Money TearDownCost(Holding holding) =>
            Estate.KindOf(holding) is BuildingKind kind ? kind.BuildCost * _macro.PriceLevel * Fix.Ratio(5, 100) * Fix.FromInt(holding.Area) : Money.Zero;

        private void StepWorks()
        {
            if (_estate == null || _firms == null || Hour != GoodsHour) return;
            if (Today.Weekday == 1) OfferCityJobs();
            HandleJobEvents();
        }

        /// <summary>Every week other clients look for builders wherever somebody in the game owns one.</summary>
        private void OfferCityJobs()
        {
            if (Firms.Jobs.Count >= MostCityJobs * Goods.Settings.Regions.Count) return;
            for (int region = 0; region < Goods.Settings.Regions.Count; region++)
            {
                foreach (FirmKind kind in Firms.Settings.Kinds)
                {
                    if (!kind.Builds || !Firms.IsWatched(kind, region)) continue;

                    // A strong economy orders more buildings than a weak one.
                    int count = Estate.JobsThisWeek(_macro.PublicGap);
                    for (int i = 0; i < count; i++)
                    {
                        if (!Estate.FindSite(region, kind.SmallestJob, kind.LargestJob, lot => Firms.JobOn(lot) != null, out Holding? site, out int building)) continue;
                        BuildingKind plan = Estate.Map.Buildings[building];
                        Firms.Ask(site!.Lot, building, plan.Area, plan.Name + ", " + AddressOf(site) + ", " + CityOf(site), region, BaseCost(plan), plan.BuildDays, null, default, Today);
                    }
                }
            }
        }

        private void HandleJobEvents()
        {
            if (_firms == null || _estate == null) return;
            foreach (JobEvent item in Firms.JobEvents)
            {
                Job job = item.Job;
                Holding site = Estate.Find(job.Lot)!;
                Firm? firm = item.Firm == 0 ? null : Firms.Find(item.Firm);
                if (firm?.Owner == null) firm = null;
                bool own = firm != null && firm.Owner == job.Client;
                switch (item.Kind)
                {
                    case JobEventKind.BidsIn:
                        TellClient(job, NoticeKind.Info, job.Bids.Count + " builders named a price for the " + job.Name + ". Choose one by " + job.Next.Words + ".");
                        break;
                    case JobEventKind.NoBids:
                        TellClient(job, NoticeKind.Info, "No builder wants to put up the " + job.Name + " right now. Ask again later.");
                        break;
                    case JobEventKind.Won:
                        if (firm != null && !own) TellOwner(firm, NoticeKind.Info, firm.Name + " won a job: " + job.Name + " for " + job.Price + ", to be finished by " + job.Due.Words + ".", job.Price);
                        break;
                    case JobEventKind.Lost:
                        if (firm != null) TellOwner(firm, NoticeKind.Quiet, firm.Name + " did not get this job: " + job.Name + ". It went for " + item.Amount + ".");
                        break;
                    case JobEventKind.PermitCame:
                        Estate.ClearSite(site);
                        TellClient(job, NoticeKind.Info, "The city approved the " + job.Name + ". " + job.Builder + " starts the foundation.");
                        break;
                    case JobEventKind.StageDone:
                        string stage = Firms.Settings.Stages[job.Stage - 1].Name.ToLowerInvariant();
                        if (job.Client != null) Estate.AddWorks(site, item.Amount);
                        TellClient(job, NoticeKind.Info, "The " + stage + " of the " + job.Name + " is done. You paid " + job.Builder + " " + item.Amount + ".", -item.Amount);
                        if (firm != null && !own) TellOwner(firm, NoticeKind.Quiet, firm.Name + " finished the " + stage + " and was paid " + item.Amount + ": " + job.Name + ".", item.Amount);
                        break;
                    case JobEventKind.Waiting:
                        TellClient(job, NoticeKind.Info, "Materials for the " + job.Name + " are scarce. The work goes on around " + job.Next.Words + ".");
                        if (firm != null && !own) TellOwner(firm, NoticeKind.Info, firm.Name + " waits for materials until about " + job.Next.Words + ": " + job.Name + ".");
                        break;
                    case JobEventKind.ClientCannotPay:
                        TellClient(job, NoticeKind.Urgent, job.Builder + " wants " + item.Amount + " for work on the " + job.Name + ", and you do not have it. The work stands still. After " + FirmEngine.DaysUntilStopped + " days the builder leaves.");
                        break;
                    case JobEventKind.Stopped:
                        Estate.LoseWorks(site);
                        TellClient(job, NoticeKind.Urgent, job.Builder + " was not paid and left the " + job.Name + " unfinished. Half of what was built is lost.");
                        break;
                    case JobEventKind.BuilderBroke:
                        TellClient(job, NoticeKind.Urgent, job.Builder + " is bankrupt and left the " + job.Name + " unfinished. What is built stays yours. Other builders name their prices for the rest by " + job.Next.Words + ".");
                        break;
                    case JobEventKind.Abandoned:
                        Estate.LoseWorks(site);
                        TellClient(job, NoticeKind.Urgent, "Nobody was chosen to finish the " + job.Name + ". Half of what was built is lost.");
                        break;
                    case JobEventKind.Finished:
                        if (job.Client != null) Estate.AddWorks(site, item.Amount);
                        Estate.Raise(site, job.Building, job.Area, job.Standing);
                        TellClient(job, NoticeKind.Info, "The " + job.Name + " is finished. You paid the last " + item.Amount + ". You can now rent it out, use it or sell it.", -item.Amount);
                        if (firm != null && !own) TellOwner(firm, NoticeKind.Income, firm.Name + " finished a job " + (Today <= job.Due ? "on time" : Today.DayNumber - job.Due.DayNumber + " days late") + ": " + job.Name + ". It brought in " + job.Paid + ".", item.Amount);
                        break;
                }
            }
            Firms.JobEvents.Clear();
        }

        private void TellClient(Job job, NoticeKind kind, string text, Money amount = default)
        {
            if (job.Client is ActorId client) Tell(client, kind, text, NoticeTopic.Property, amount, job.Lot);
        }

        /// <summary>A lot that changes hands takes no builder along.</summary>
        private void StopWorks(Holding holding)
        {
            if (JobOn(holding.Lot) is Job job) Firms.CallOff(job);
        }

        // ---- What a client can do --------------------------------------------------------------------------

        private LifeOutcome Order(Person person, Holding holding, int building, string address, out string message)
        {
            Lot ground = Estate.GroundOf(holding);
            if (_firms == null || !Estate.MayBuild(ground, building)) return No("The city does not allow that building here.", out message);
            if (JobOn(holding.Lot) != null) return No("There is already a building job on this lot.", out message);
            if (Estate.AuctionOf(holding.Lot) != null) return No("This lot is going to auction.", out message);
            if (holding.Building >= 0)
            {
                if (holding.IsHome) return No("You live there. Move out first.", out message);
                if (holding.Tenant >= 0) return No(holding.TenantName + " leases the building until " + holding.LeaseUntil.Words + ".", out message);
                if (holding.UsedBy != 0) return No("You use this building yourself. Clear it out first.", out message);
                if (holding.Let > 0) return No("There are still tenants. Stop looking for new ones and wait until they leave.", out message);
                if (holding.Repairing) return No("Wait until the repairs are done.", out message);
                if (LifeEngine.OwedOn(person, holding.Loan) > Money.Zero) return No("The old building stands behind your mortgage. Pay it off before you tear the building down.", out message);
            }
            BuildingKind kind = Estate.Map.Buildings[building];
            Job job = Firms.Ask(holding.Lot, building, kind.Area, kind.Name + " at " + address, RegionOf(holding.Lot), BaseCost(kind), kind.BuildDays, person.Actor, person.Cash, Today);
            message = "Builders will name their prices by " + job.Next.Words + ". Expect about " + Firms.UsualPrice(job) + (holding.Building >= 0 ? ", and " + TearDownCost(holding) + " for tearing down what is there" : "") + ".";
            return LifeOutcome.Done;
        }

        private LifeOutcome Choose(Person person, Holding holding, ChooseBuilder command, out string message)
        {
            Job? job = JobOn(holding.Lot);
            if (job == null || job.Client != person.Actor) return No("There is no building job on this lot.", out message);
            if (command.Bid < 0)
            {
                if (job.State >= JobState.Permit) return No("You already gave the job to " + job.Builder + ".", out message);
                Firms.CallOff(job);
                HandleJobEvents();
                message = "You called off the " + job.Name + ".";
                return LifeOutcome.Done;
            }
            if (job.State != JobState.Choosing || command.Bid >= job.Bids.Count) return No("That offer does not stand.", out message);
            Money clearing = TearDownCost(holding);
            if (holding.Let > 0 || holding.IsHome || holding.Repairing) return No("The building there must be empty first.", out message);
            if (LifeEngine.OwedOn(person, holding.Loan) > Money.Zero && holding.Building >= 0) return No("Pay off the mortgage before you tear the building down.", out message);
            if (_ledger.Get(person.Cash).Balance < clearing) return TooPoor(person, clearing, out message);
            if (clearing > Money.Zero)
            {
                _ledger.Transfer(person.Cash, OutsideAccount, clearing);
                holding.Paid += clearing;
            }
            holding.Letting = false;
            Firms.Give(job, command.Bid, Today);
            message = job.Builder + " builds it for " + job.Price + " and wants to be done by " + job.Due.Words + ". You pay after each of " + Firms.Settings.Stages.Count + " stages.";
            return LifeOutcome.Done;
        }
    }
}
