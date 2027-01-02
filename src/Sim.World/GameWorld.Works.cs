using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>Building: what clients order on their lots, the jobs of other clients, and what both sides hear about them.</summary>
    public sealed partial class GameWorld
    {
        private const int MostCityJobs = 40, MostNoise = 10;

        /// <summary>What usual builders ask today for a building of this kind.</summary>
        public Money BuildPrice(Holding holding, int building)
        {
            BuildingKind kind = Estate.Map.Buildings[building];
            return Firms.UsualPriceOf(BaseCost(kind), kind.Area, RegionOf(holding.Lot), holding.Lot);
        }

        /// <summary>The oldest building job on a lot, or null.</summary>
        public Job? JobOn(int lot) => _firms?.JobOn(lot);

        /// <summary>All building jobs on a lot, the oldest first.</summary>
        public List<Job> JobsOn(int lot)
        {
            var list = new List<Job>();
            if (_firms == null) return list;
            foreach (Job job in _firms.Jobs) if (job.Lot == lot) list.Add(job);
            return list;
        }

        private bool AnyJob(int lot, Predicate<Job> such)
        {
            if (_firms == null) return false;
            foreach (Job job in _firms.Jobs) if (job.Lot == lot && such(job)) return true;
            return false;
        }

        /// <summary>True once a builder has any job on this lot.</summary>
        public bool IsWorkedOn(int lot) => AnyJob(lot, job => job.State >= JobState.Permit);

        /// <summary>True if nobody can move in because a new building goes up.</summary>
        private bool MustStayEmpty(int lot) => AnyJob(lot, job => job.State >= JobState.Permit && job.Work == JobWork.New);

        /// <summary>The comfort a family loses. Builders are loud, and most of all when they open the roof or dig up the garden.</summary>
        private int NoiseAt(int lot)
        {
            int noise = 0;
            if (_firms != null) foreach (Job job in _firms.Jobs) if (job.Lot == lot && job.State == JobState.Building) noise += FirmEngine.IsInside(job.Work) ? 3 : 6;
            return Math.Min(MostNoise, noise);
        }

        /// <summary>The part of the country a lot lies in, or -1 abroad.</summary>
        public int RegionOf(int lot) => Estate.Map.Cities[Estate.Map.Neighborhoods[LotMaker.PlaceOf(lot)].City].Region;

        private static Money BaseCost(BuildingKind kind) => kind.BuildCost * Fix.FromInt(kind.Area);

        /// <summary>Tearing a building down costs a part of what putting it up does.</summary>
        public Money TearDownCost(Holding holding) =>
            Estate.KindOf(holding) is BuildingKind kind ? kind.BuildCost * (RegionOf(holding.Lot) < 0 ? BuildingAbroad(holding.Lot) : _macro.PriceLevel) * Fix.Ratio(5, 100) * Fix.FromInt(holding.Area) : Money.Zero;

        /// <summary>What usual builders ask today for bringing a building to a finish.</summary>
        public Money RenovationPrice(Holding holding, int finish) => Firms.UpgradePrice(JobWork.Renovation, holding.Area, RegionOf(holding.Lot), holding.Lot, Estate.FinishCost(holding, finish));

        /// <summary>What usual builders ask today for floors on top, without what the city wants.</summary>
        public Money FloorPrice(Holding holding, int floors) => Firms.UpgradePrice(JobWork.Floors, Estate.FloorArea(holding, floors), RegionOf(holding.Lot), holding.Lot, Estate.FloorCost(holding, floors));

        /// <summary>What the city asks today for the right to build that much higher.</summary>
        public Money FloorFee(Holding holding, int floors) => Estate.SpaceFee(holding, Estate.FloorArea(holding, floors), FloorPrice(holding, floors));

        private static JobWork WorkOf(Extra extra) => extra.Outside ? JobWork.Addition : JobWork.Fitting;

        /// <summary>What usual builders ask today for a pool, a side wing or another thing to add, without what the city wants.</summary>
        public Money ExtraPrice(Holding holding, int extra)
        {
            Extra plan = Estate.Map.Extras[extra];
            return Firms.UpgradePrice(WorkOf(plan), holding.Area, RegionOf(holding.Lot), holding.Lot, Estate.ExtraCost(holding, extra));
        }

        /// <summary>What the city asks today for more space beside a house. Other things cost no fee.</summary>
        public Money ExtraFee(Holding holding, int extra) =>
            Estate.ExtraArea(holding, extra) is int area && area > 0 ? Estate.SpaceFee(holding, area, ExtraPrice(holding, extra)) : Money.Zero;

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
                        if (!Estate.FindSite(region, kind.SmallestJob, kind.LargestJob, lot => Firms.JobOn(lot) != null || IsKnownOwner(lot), out Holding? site, out int building)) continue;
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
                NoteJob(job, item.Kind);
                switch (item.Kind)
                {
                    case JobEventKind.BidsIn:
                        TellClient(job, NoticeKind.Info, job.Bids.Count + " builders named a price for the " + job.Name + ". Choose one by " + job.Next.Words + ".");
                        break;
                    case JobEventKind.NoBids:
                        TellClient(job, NoticeKind.Info, "No builder wants the job right now: " + job.Name + ". Ask again later.");
                        break;
                    case JobEventKind.Won:
                        if (firm != null && !own) TellOwner(firm, NoticeKind.Info, firm.Name + " won a job: " + job.Name + " for " + job.Price + ", to be finished by " + job.Due.Words + ".", job.Price);
                        break;
                    case JobEventKind.Lost:
                        if (firm != null) TellOwner(firm, NoticeKind.Quiet, firm.Name + " did not get this job: " + job.Name + ". It went for " + item.Amount + ".");
                        break;
                    case JobEventKind.PermitCame:
                        if (job.Work == JobWork.New) Estate.ClearSite(site);
                        TellClient(job, NoticeKind.Info, FirmEngine.IsInside(job.Work) ? job.Builder + " starts the " + job.Name + "." :
                            "The city approved the " + job.Name + ". " + job.Builder + (job.Work == JobWork.New ? " starts the foundation." : job.Work == JobWork.Floors ? " starts the frame." + (site.Let > 0 ? " Until it is done your tenants pay a quarter less, and some may leave." : "") : " starts the work."));
                        break;
                    case JobEventKind.StageDone:
                        string stage = Firms.Settings.Stages[job.Stage - 1].Name.ToLowerInvariant();
                        if (job.Client != null) Estate.AddWorks(site, item.Amount, job.Work == JobWork.New);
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
                        TellClient(job, NoticeKind.Urgent, job.Builder + " was not paid and left the " + job.Name + " unfinished. " + GiveUp(job, site));
                        break;
                    case JobEventKind.BuilderBroke:
                        TellClient(job, NoticeKind.Urgent, job.Builder + " is bankrupt and left the " + job.Name + " unfinished. What is built stays yours. Other builders name their prices for the rest by " + job.Next.Words + ".");
                        break;
                    case JobEventKind.Abandoned:
                        TellClient(job, NoticeKind.Urgent, "Nobody was chosen to finish the " + job.Name + ". " + GiveUp(job, site));
                        break;
                    case JobEventKind.Finished:
                        if (job.Client != null) Estate.AddWorks(site, item.Amount, job.Work == JobWork.New);
                        if (job.Work == JobWork.Renovation) Estate.Improve(site, job.Goal, Fix.One, job.Standing);
                        else if (job.Work == JobWork.Floors) Estate.RaiseHigher(site, job.Goal, job.Area);
                        else if (job.Work != JobWork.New) Estate.Attach(site, job.Goal, job.Area);
                        else Estate.Raise(site, job.Building, job.Area, job.Standing, job.Style);
                        TellClient(job, NoticeKind.Info, "The " + job.Name + " is finished. You paid the last " + item.Amount + ". " + (site.IsHome ? "Your home is worth more now." : job.Work == JobWork.New || (job.Work == JobWork.Floors && site.Let == 0 && site.UsedBy == 0) ? "You can now rent it out, use it or sell it." : job.Work == JobWork.Floors && Estate.KindOf(site)?.Units > 1 ? "The new floors are ready to use." : "It is worth more now, and tenants pay more as their leases are renewed."), -item.Amount);
                        if (firm != null && !own) TellOwner(firm, NoticeKind.Income, firm.Name + " finished a job " + (Today <= job.Due ? "on time" : Today.DayNumber - job.Due.DayNumber + " days late") + ": " + job.Name + ". It brought in " + job.Paid + ".", item.Amount);
                        break;
                }
                if (site.IsHome && job.Client is ActorId client) _life.PersonOf(client).HomeComfort = ComfortOf(site);
            }
            Firms.JobEvents.Clear();
        }

        /// <summary>What is left of a job that nobody finishes.</summary>
        private string GiveUp(Job job, Holding site)
        {
            switch (job.Work)
            {
                case JobWork.Renovation:
                    bool any = job.Stage > job.First;
                    Estate.Improve(site, job.Goal, any ? Fix.Ratio(1, 2) : Fix.Zero, job.Standing);
                    return any ? "Half of the improvement is lost." : "Nothing changed in the building.";
                case JobWork.Floors:
                    return "What was begun on the roof is taken down again. The building stands as before.";
                case JobWork.Addition:
                case JobWork.Fitting:
                    return "What was begun is taken away again. The building stands as before.";
                default:
                    Estate.LoseWorks(site);
                    return "Half of what was built is lost.";
            }
        }

        private void TellClient(Job job, NoticeKind kind, string text, Money amount = default)
        {
            if (job.Client is ActorId client) Tell(client, kind, text, NoticeTopic.Property, amount, job.Lot);
        }

        /// <summary>A lot that changes hands takes no builder along.</summary>
        private void StopWorks(Holding holding)
        {
            foreach (Job job in JobsOn(holding.Lot)) Firms.CallOff(job);
        }

        /// <summary>Why a building cannot be upgraded in any way now, or nothing.</summary>
        public string WhyNoUpgrade(Holding holding)
        {
            if (_firms == null || holding.Building < 0) return "There is no building to upgrade.";
            if (AnyJob(holding.Lot, job => job.Work == JobWork.New)) return "A new building is planned on this lot.";
            if (Estate.AuctionOf(holding.Lot) != null) return "This lot is going to auction.";
            if (holding.Tenant >= 0) return holding.TenantName + " leases the building until " + holding.LeaseUntil.Words + ".";
            return holding.Repairing ? "Wait until the repairs are done." : "";
        }

        /// <summary>
        /// True if this very work is planned or under way. Different work can go on side by side, but a building gets only one
        /// renovation and one set of floors at a time.
        /// </summary>
        public bool IsPlanned(Holding holding, JobWork work, int goal) => AnyJob(holding.Lot, job => job.Work == work && (job.Goal == goal || work == JobWork.Renovation || work == JobWork.Floors));

        // ---- What a client can do --------------------------------------------------------------------------

        private LifeOutcome Upgrade(Person person, Holding holding, UpgradeLot command, string address, out string message)
        {
            string why = WhyNoUpgrade(holding);
            if (why.Length == 0 && IsPlanned(holding, command.Work, command.Goal))
                why = command.Work == JobWork.Renovation ? "There is already a renovation here. Wait until it is done." : command.Work == JobWork.Floors ? "There are already plans for more floors here. Wait until they are done." : "That is already on its way.";
            if (why.Length > 0) return No(why, out message);
            Job job;
            if (command.Work == JobWork.Renovation)
            {
                if (command.Goal <= Estate.FinishOf(holding) || command.Goal >= Estate.Finishes) return No("The building is already that nice.", out message);
                job = Firms.AskToUpgrade(holding.Lot, command.Work, command.Goal, holding.Building, holding.Area, "Renovation at " + address, RegionOf(holding.Lot), Estate.FinishCost(holding, command.Goal), Estate.FinishDays(holding, command.Goal), person.Actor, person.Cash, Today);
                message = "Builders will name their prices by " + job.Next.Words + ". Expect about " + Firms.UsualPrice(job) + ".";
                return LifeOutcome.Done;
            }
            if (command.Work == JobWork.Addition || command.Work == JobWork.Fitting)
            {
                if (!Estate.CanAdd(holding, command.Goal) || WorkOf(Estate.Map.Extras[command.Goal]) != command.Work) return No(command.Goal >= 0 && command.Goal < Estate.Map.Extras.Count && Estate.HasExtra(holding, command.Goal) ? "The building already has that." : "That does not fit this building.", out message);
                Extra extra = Estate.Map.Extras[command.Goal];
                Money fee = ExtraFee(holding, command.Goal);
                job = Firms.AskToUpgrade(holding.Lot, command.Work, command.Goal, holding.Building, holding.Area, extra.Name + " at " + address, RegionOf(holding.Lot), Estate.ExtraCost(holding, command.Goal), extra.Days, person.Actor, person.Cash, Today);
                message = "Builders will name their prices by " + job.Next.Words + ". Expect about " + Firms.UsualPrice(job) + (fee > Money.Zero ? ", and " + fee + " for the city" : "") + ".";
                return LifeOutcome.Done;
            }
            if (command.Work != JobWork.Floors) return No("This version of the game does not know that action.", out message);
            if (command.Goal < 1 || command.Goal > Estate.FloorsLeft(holding)) return No("The city does not allow that many more floors.", out message);
            job = Firms.AskToUpgrade(holding.Lot, command.Work, command.Goal, holding.Building, Estate.FloorArea(holding, command.Goal), "Extension on top of " + address, RegionOf(holding.Lot), Estate.FloorCost(holding, command.Goal), Estate.FloorDays(holding, command.Goal), person.Actor, person.Cash, Today);
            message = "Builders will name their prices by " + job.Next.Words + ". Expect about " + Firms.UsualPrice(job) + ", and " + FloorFee(holding, command.Goal) + " for the city.";
            return LifeOutcome.Done;
        }

        private LifeOutcome Order(Person person, Holding holding, int building, int style, string address, out string message)
        {
            Lot ground = Estate.GroundOf(holding);
            if (_firms == null || !Estate.MayBuild(ground, building)) return No("The city does not allow that building here.", out message);
            if (JobOn(holding.Lot) != null) return No("There is already a building job on this lot.", out message);
            if (Estate.AuctionOf(holding.Lot) != null) return No("This lot is going to auction.", out message);
            if (holding.Building >= 0)
            {
                if (holding.IsHome) return No("You live there. Move out first.", out message);
                if (holding.Tenant >= 0) return No(holding.TenantName + " leases the building until " + holding.LeaseUntil.Words + ".", out message);
                if (holding.HasOffice) return No("Your own office is there. Move it first.", out message);
                if (holding.UsedBy != 0) return No("You use this building yourself. Clear it out first.", out message);
                if (holding.Let > 0) return No("There are still tenants. Stop looking for new ones and wait until they leave.", out message);
                if (holding.Repairing) return No("Wait until the repairs are done.", out message);
                if (LifeEngine.OwedOn(person, holding.Loan) > Money.Zero) return No("The old building stands behind your mortgage. Pay it off before you tear the building down.", out message);
            }
            BuildingKind kind = Estate.Map.Buildings[building];
            if (style < 0 || style > kind.Styles.Count) return No("Builders do not know that style.", out message);
            Job job = Firms.Ask(holding.Lot, building, kind.Area, (kind.StyleAt(style)?.Name ?? kind.Name) + " at " + address, RegionOf(holding.Lot), BaseCost(kind), kind.BuildDays, person.Actor, person.Cash, Today, style);
            message = "Builders will name their prices by " + job.Next.Words + ". Expect about " + Firms.UsualPrice(job) + (holding.Building >= 0 ? ", and " + TearDownCost(holding) + " for tearing down what is there" : "") + ".";
            return LifeOutcome.Done;
        }

        private LifeOutcome Paint(Person person, Holding holding, PaintLot command, string address, out string message)
        {
            if (Estate.KindOf(holding)?.TakesPaint != true) return No("Painters only work on houses.", out message);
            if (!Estate.Map.Paints.Knows(command.Paint)) return No("The painters do not have that color.", out message);
            if (MustStayEmpty(holding.Lot)) return No("Builders are at work there.", out message);
            if (holding.Painting) return No("Painters are at work until " + holding.PaintedOn.Words + ".", out message);
            if (command.Paint.Equals(holding.Paint)) return No("The house already has those colors.", out message);
            Money cost = Estate.PaintPrice(holding, command.Paint);
            if (_ledger.Get(person.Cash).Balance < cost) return TooPoor(person, cost, out message);
            _ledger.Transfer(person.Cash, OutsideAccount, cost);
            Estate.StartPainting(holding, command.Paint, cost);
            message = "The painters at " + address + " cost " + cost + " and are done on " + holding.PaintedOn.Words + ".";
            return LifeOutcome.Done;
        }

        private LifeOutcome Choose(Person person, Holding holding, ChooseBuilder command, out string message)
        {
            List<Job> jobs = JobsOn(holding.Lot);
            Job? job = command.Job != 0 ? jobs.Find(item => item.Number == command.Job) : jobs.Find(item => item.State < JobState.Permit) ?? (jobs.Count > 0 ? jobs[0] : null);
            if (job == null || job.Client != person.Actor) return No("There is no such building job on this lot.", out message);
            if (command.Bid < 0)
            {
                if (job.State >= JobState.Permit) return No("You already gave the job to " + job.Builder + ".", out message);
                Firms.CallOff(job);
                HandleJobEvents();
                message = "You called off the " + job.Name + ".";
                return LifeOutcome.Done;
            }
            if (job.State != JobState.Choosing || command.Bid >= job.Bids.Count) return No("That offer does not stand.", out message);
            if (job.Work != JobWork.New && job.Work != JobWork.Floors)
            {
                if (holding.Repairing) return No("Wait until the repairs are done.", out message);
                Money right = job.Work == JobWork.Addition ? ExtraFee(holding, job.Goal) : Money.Zero;
                if (_ledger.Get(person.Cash).Balance < right) return TooPoor(person, right, out message);
                PayTheCity(person, holding, right);
                holding.Renovating = job.Work == JobWork.Renovation;
                Firms.Give(job, command.Bid, Today);
                message = job.Builder + " does the work for " + job.Price + " and wants to be done by " + job.Due.Words + ". You pay in " + (Firms.Settings.Stages.Count - job.First) + " parts.";
                return LifeOutcome.Done;
            }
            Money clearing = job.Work == JobWork.Floors ? FloorFee(holding, job.Goal) : TearDownCost(holding);
            if (holding.Repairing) return No("Wait until the repairs are done.", out message);
            if (job.Work == JobWork.New && (holding.Let > 0 || holding.IsHome)) return No("The building there must be empty first.", out message);
            if (job.Work == JobWork.New && LifeEngine.OwedOn(person, holding.Loan) > Money.Zero && holding.Building >= 0) return No("Pay off the mortgage before you tear the building down.", out message);
            if (_ledger.Get(person.Cash).Balance < clearing) return TooPoor(person, clearing, out message);
            PayTheCity(person, holding, clearing);
            if (job.Work == JobWork.New) holding.Letting = false;
            Firms.Give(job, command.Bid, Today);
            message = job.Builder + " builds it for " + job.Price + " and wants to be done by " + job.Due.Words + ". You pay after each of " + (Firms.Settings.Stages.Count - job.First) + " stages.";
            return LifeOutcome.Done;
        }

        private LifeOutcome Rush(Person person, Holding holding, RushJob command, out string message)
        {
            Job? job = JobsOn(holding.Lot).Find(item => item.Number == command.Job);
            if (job == null || job.Client != person.Actor) return No("There is no such building job on this lot.", out message);
            if (job.State < JobState.Permit) return No("Choose a builder first.", out message);
            if (job.Unpaid) return No(job.Builder + " wants to be paid for the last stage first.", out message);
            if (command.Pace != JobPace.Overtime && command.Pace != JobPace.DayAndNight) return No("This version of the game does not know that action.", out message);
            if (command.Pace <= job.Pace) return No(job.Builder + " already works that fast.", out message);
            Money extra = Firms.RushPrice(job, command.Pace);
            Firms.Hurry(job, command.Pace, Today);
            message = job.Builder + (extra > Money.Zero ? " works faster for " + extra + " more" : " puts more crews on it, if it has any to spare") + " and wants to be done by " + job.Due.Words + ".";
            return LifeOutcome.Done;
        }

        /// <summary>What has to be paid before the work can begin: a permit to build more, or tearing down.</summary>
        private void PayTheCity(Person person, Holding holding, Money amount)
        {
            if (amount <= Money.Zero) return;
            _ledger.Transfer(person.Cash, OutsideAccount, amount);
            holding.Paid += amount;
        }
    }
}
