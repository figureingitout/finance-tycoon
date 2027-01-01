using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.Firms
{
    /// <summary>
    /// Building jobs. A client names a lot and a building, builders name a price, and the one who gets the job buys
    /// materials, sends crews and is paid after each stage.
    /// </summary>
    public sealed partial class FirmEngine
    {
        public const int BiddingDays = 5;
        public const int ChoosingDays = 45;
        public const int DaysUntilStopped = 60;

        /// <summary>A building firm in a player's hands gets this part of its work from small repairs. The rest must come from jobs.</summary>
        private static readonly Fix SmallWork = Fix.Ratio(65, 100);

        /// <summary>The part of a price that covers costs when a job is run the usual way.</summary>
        private static readonly Fix CostPart = Fix.Ratio(93, 100);
        private static readonly Fix HurryPart = Fix.Ratio(115, 100);
        private static readonly Fix LateFine = Fix.Ratio(1, 2_000);
        private static readonly Fix MostFine = Fix.Ratio(10, 100);
        private const int LowStoreDays = 12, DaysToResume = 3;

        /// <summary>Finding out what somebody else did costs a little.</summary>
        private static readonly Fix ResumedCosts = Fix.Ratio(106, 100);

        /// <summary>How often a builder that the game does not follow goes bankrupt during a job.</summary>
        private static readonly Fix OutsideFails = Fix.Ratio(2, 100);
        private readonly List<Job> _jobs = new List<Job>();
        private int _lastJob;

        public IReadOnlyList<Job> Jobs => _jobs;
        public List<JobEvent> JobEvents { get; } = new List<JobEvent>();

        public Job? FindJob(int number) => _jobs.Find(job => job.Number == number);

        /// <summary>The oldest job on a lot, or null. A building that stands can have several.</summary>
        public Job? JobOn(int lot) => _jobs.Find(job => job.Lot == lot);

        /// <summary>How much faster the work goes than usual.</summary>
        public static Fix SpeedOf(JobPace pace) => pace == JobPace.DayAndNight ? Fix.FromInt(3) : pace == JobPace.Overtime ? Fix.Ratio(3, 2) : Fix.One;

        /// <summary>What work at this pace costs, compared with the usual pace.</summary>
        private static Fix CostOf(JobPace pace) => pace == JobPace.DayAndNight ? Fix.Ratio(160, 100) : pace == JobPace.Overtime ? Fix.Ratio(120, 100) : Fix.One;

        /// <summary>True if the client's own company does the work.</summary>
        private bool IsOwnWork(Job job) => job.Firm != 0 && job.Client != null && Find(job.Firm)?.Owner == job.Client;

        /// <summary>What a builder wants on top for finishing the rest faster. An own company asks for nothing, but needs crews with time.</summary>
        public Money RushPrice(Job job, JobPace pace) => IsOwnWork(job) || pace <= job.Pace ? Money.Zero : (job.Price - job.Paid) * (CostOf(pace) / CostOf(job.Pace) - Fix.One);

        /// <summary>The day the work would be due at a faster pace.</summary>
        public static GameDate DueAt(Job job, JobPace pace, GameDate today) => today >= job.Due ? job.Due : today.AddDays(Sooner((int)(job.Due.DayNumber - today.DayNumber), SpeedOf(pace) / SpeedOf(job.Pace)));

        private static int Sooner(int days, Fix speed) => (int)(((Fix.FromInt(days) / speed).Raw + Fix.Scale - 1) / Fix.Scale);

        /// <summary>The rest of the job goes faster for more money. The client pays it with the stages that are left.</summary>
        public void Hurry(Job job, JobPace pace, GameDate today)
        {
            if (job.State < JobState.Permit || pace <= job.Pace) return;
            job.Price += RushPrice(job, pace);
            job.Due = DueAt(job, pace, today);
            if (job.Next > today) job.Next = today.AddDays(Sooner((int)(job.Next.DayNumber - today.DayNumber), SpeedOf(pace) / SpeedOf(job.Pace)));
            job.Pace = pace;
        }

        /// <summary>True if this kind of business takes on buildings of this size.</summary>
        public static bool Suits(FirmKind kind, int area) => kind.Builds && area >= kind.SmallestJob && area <= kind.LargestJob;

        /// <summary>The usual price of a job today, with an ordinary builder's profit.</summary>
        public Money UsualPrice(Job job) => UsualPriceOf(job.Value, job.Area, job.Region, job.Lot) * LeftFrom(job) * (job.IsResumed ? ResumedCosts : Fix.One);

        /// <summary>For a lot in another country: what work and materials cost there against the prices of the first year at home. The world sets this.</summary>
        public Func<int, Fix> CostsAbroad { get; set; } = lot => Fix.One;

        /// <summary>The family names of a lot's country, for the builders there. The world sets this.</summary>
        public Func<int, IReadOnlyList<string>> NamesAbroad { get; set; } = lot => Array.Empty<string>();

        /// <param name="region">-1 for a lot in another country.</param>
        public Money UsualPriceOf(Money value, int area, int region, int lot)
        {
            if (region < 0) return value * (CostsAbroad(lot) / CostPart);
            FirmKind? kind = _settings.Kinds.Find(item => Suits(item, area));
            return kind == null ? value : value * (UsualPrice(kind, region) / CostPart);
        }

        /// <summary>The part of all work that the present price covers.</summary>
        private Fix LeftFrom(Job job) => WorkFrom(job.From);

        /// <summary>The part of all work of a new building that a stage and the ones after it take.</summary>
        public Fix WorkFrom(int first)
        {
            Fix left = Fix.One;
            for (int i = 0; i < first; i++) left -= _settings.Stages[i].Share;
            return left;
        }

        /// <summary>The first stage of a kind of work: inside for a renovation, and the frame for floors on top.</summary>
        public int FirstStageOf(JobWork work) => work == JobWork.New ? 0 : IsInside(work) ? Math.Max(0, _settings.Stages.Count - 2) : Math.Min(1, _settings.Stages.Count - 1);

        /// <summary>Work that needs no permit.</summary>
        public static bool IsInside(JobWork work) => work == JobWork.Renovation || work == JobWork.Fitting;

        /// <summary>True if somebody in the game owns such a builder in this region.</summary>
        public bool IsWatched(FirmKind kind, int region) => _firms.Exists(firm => firm.Kind == kind && firm.Region == region && firm.Owner != null);

        /// <summary>Asks builders for prices.</summary>
        /// <param name="value">What it costs in the prices of the era's first year.</param>
        public Job Ask(int lot, int building, int area, string name, int region, Money value, int days, ActorId? client, AccountId account, GameDate today, int style = -1)
        {
            var job = new Job
            {
                Number = ++_lastJob, Lot = lot, Building = building, Style = style, Area = area, Name = name, Region = region, Value = value, UsualDays = days, Client = client, ClientAccount = client == null ? _outside : account,
                Next = today.AddDays(client == null ? BiddingDays * 2 : BiddingDays), Started = today, Due = today, UnpaidSince = today,
            };
            _jobs.Add(job);
            return job;
        }

        /// <summary>Asks builders for prices to change a building that stands.</summary>
        /// <param name="cost">What the work costs at today's prices, before a builder's margin.</param>
        /// <param name="days">How long it takes when all goes well.</param>
        public Job AskToUpgrade(int lot, JobWork work, int goal, int building, int area, string name, int region, Money cost, int days, ActorId client, AccountId account, GameDate today)
        {
            Job job = Ask(lot, building, area, name, region, UpgradeValue(work, cost, region, lot), (int)((Fix.FromInt(days) / WorkFrom(FirstStageOf(work))).Raw / Fix.Scale), client, account, today);
            job.Work = work;
            job.Goal = goal;
            job.First = job.From = job.Stage = FirstStageOf(work);
            return job;
        }

        /// <summary>What usual builders would ask for such work today.</summary>
        public Money UpgradePrice(JobWork work, int area, int region, int lot, Money cost) => UsualPriceOf(UpgradeValue(work, cost, region, lot), area, region, lot) * WorkFrom(FirstStageOf(work));

        private Money UpgradeValue(JobWork work, Money cost, int region, int lot) => cost * (Fix.One / (WorkFrom(FirstStageOf(work)) * (region < 0 ? CostsAbroad(lot) : _macro.PriceLevel)));

        /// <summary>Names a price for a job that is still open. A second price replaces the first; zero takes it back.</summary>
        public FirmOutcome Bid(Firm firm, int number, Money price, out string message)
        {
            Job? job = FindJob(number);
            if (job == null || job.State != JobState.Bidding)
            {
                message = "Bids for this job are closed.";
                return FirmOutcome.NotAvailable;
            }
            if (!Suits(firm.Kind, job.Area) || firm.Region != job.Region)
            {
                message = firm.Region != job.Region ? firm.Name + (job.Region < 0 ? " does not work abroad." : " does not work in that region.") : firm.Name + " does not take on buildings of that size.";
                return FirmOutcome.NotAvailable;
            }
            job.Bids.RemoveAll(bid => bid.Firm == firm.Number);
            if (price <= Money.Zero)
            {
                message = firm.Name + " took back its bid.";
                return FirmOutcome.Done;
            }
            job.Bids.Add(new JobBid(firm.Number, firm.Name, price, DaysFor(firm, job), StandingOf(firm)));
            message = firm.Name + " offers to do the work for " + price + ". The bids are opened on " + job.Next.Words + "." + (CanCarry(firm, job, price) ? "" : " Careful: it may run out of money before the first payments come in.");
            return FirmOutcome.Done;
        }

        /// <summary>How much of its jobs a manager's bid adds to the costs, or below zero when the owner bids.</summary>
        public FirmOutcome SetJobMargin(Firm firm, Fix margin, out string message)
        {
            if (!firm.Kind.Builds)
            {
                message = firm.Name + " does not build.";
                return FirmOutcome.NotAvailable;
            }
            if (margin > Fix.Ratio(60, 100))
            {
                message = "Choose at most 60% above costs.";
                return FirmOutcome.OutOfRange;
            }
            firm.JobMargin = Fix.Max(margin, -Fix.One);
            message = margin < Fix.Zero ? firm.Name + " only bids when you tell it to." : firm.Name + " now bids by itself, at " + margin * Fix.FromInt(100) + "% above its costs.";
            return FirmOutcome.Done;
        }

        private static Fix StandingOf(Firm firm) => (firm.Quality + firm.Reputation) * Half;

        /// <summary>The most work a firm can do on one job in a day is limited by the job, and on all jobs by its crews.</summary>
        private int DaysFor(Firm firm, Job job)
        {
            long perDay = Math.Max(1, SiteMakes(firm.Kind) * Math.Max(1, firm.Sites)), work = WorkOf(firm.Kind, job);
            foreach (Job other in _jobs)
            {
                if (other.Firm == firm.Number && other.State >= JobState.Permit) work += WideMath.MulDiv(WorkOf(firm.Kind, other), ((Fix.One - DoneOf(other)) * WorkFrom(other.First)).Raw, Fix.Scale);
            }
            return DaysBefore(job) + (int)WideMath.MulDiv(Math.Min(4_000, Math.Max(job.UsualDays, work / perDay) * 11 / 10), LeftFrom(job).Raw, Fix.Scale) + 5;
        }

        /// <summary>The whole job in thousandths of what this kind of business sells.</summary>
        private static long WorkOf(FirmKind kind, Job job) => Math.Max(1, WideMath.MulDiv(job.Value.Cents, 1_170, kind.Price.Cents));

        /// <summary>The part of the job's work that is finished.</summary>
        public Fix DoneOf(Job job)
        {
            Fix total = Fix.Zero;
            for (int i = job.First; i < job.Stage && i < _settings.Stages.Count; i++) total += _settings.Stages[i].Share;
            if (job.State != JobState.Building) return Fix.Zero;
            total += _settings.Stages[Math.Min(job.Stage, _settings.Stages.Count - 1)].Share * job.Done;
            return Fix.Min(Fix.One, job.First == 0 ? total : total / WorkFrom(job.First));
        }

        /// <summary>A second builder needs no new permit, and work inside needs none at all.</summary>
        private static int DaysBefore(Job job) => job.IsResumed || IsInside(job.Work) ? DaysToResume : PermitDays(job);

        public static int PermitDays(Job job) => 7 + Math.Min(33, job.UsualDays / 8);

        // ---- Every day -------------------------------------------------------------------------------------

        private void StepJobs(GameDate today)
        {
            for (int i = 0; i < _jobs.Count; i++)
            {
                Job job = _jobs[i];
                switch (job.State)
                {
                    case JobState.Bidding when today >= job.Next: OpenBids(job, today); break;
                    case JobState.Choosing when today >= job.Next: CallOff(job); break;
                    case JobState.Permit when today >= job.Next:
                        job.State = JobState.Building;
                        JobEvents.Add(new JobEvent(JobEventKind.PermitCame, job, job.Firm));
                        AwaitMaterials(job, today);
                        break;
                    case JobState.Building:
                        if (job.Unpaid) AskAgain(job, today);
                        else if (job.Firm == 0 && job.Client != null && _rng.Chance((_macro.InRecession ? OutsideFails * Fix.FromInt(3) : OutsideFails) * Fix.Ratio(1, Math.Max(1, job.UsualDays)))) LoseBuilder(job, today);
                        else if (job.Firm == 0) Advance(job, OutsideStep(job, today), null, today);
                        break;
                }
                if (i < _jobs.Count && _jobs[i] != job) i--;
            }
        }

        private void Drop(Job job) => _jobs.Remove(job);

        private void OpenBids(Job job, GameDate today)
        {
            foreach (Firm firm in _firms)
            {
                // Managers bid by themselves when crews have time.
                if (firm.Owner == null || firm.JobMargin < Fix.Zero || firm.Region != job.Region || !Suits(firm.Kind, job.Area) || firm.Sites == 0 || firm.Bills > Money.Zero || job.Bids.Exists(bid => bid.Firm == firm.Number)) continue;
                if (IsBusy(firm, job) || !CanCarry(firm, job, UsualPrice(job))) continue;
                job.Bids.Add(new JobBid(firm.Number, firm.Name, Rounded(UsualPrice(job) * CostPart * (Fix.One + firm.JobMargin)), DaysFor(firm, job), StandingOf(firm)));
            }
            FirmKind? kind = _settings.Kinds.Find(item => Suits(item, job.Area));
            if (kind != null)
            {
                // In good times builders are busy and ask more.
                Fix mood = Fix.One + Fix.Clamp(_macro.PublicGap * Fix.FromInt(2), Fix.Ratio(-8, 100), Fix.Ratio(8, 100));
                if (job.Client is ActorId client) mood *= BuildersAsk(client);
                for (long left = 2 + _rng.NextBelow(3); left > 0; left--)
                {
                    Fix standing = Between(85, 118), price = mood * Between(98, 116) * (Fix.One + (standing - Fix.One) * Fix.Ratio(3, 10));
                    job.Bids.Add(new JobBid(0, job.Region < 0 ? Pick(NamesAbroad(job.Lot)) + " " + Pick(kind.NameEndings) : NewName(kind), Rounded(UsualPrice(job) * price), DaysBefore(job) + (int)WideMath.MulDiv(job.UsualDays * (100 + _rng.NextBelow(26)) / 100, LeftFrom(job).Raw, Fix.Scale) + 5, standing));
                }
            }
            if (job.Bids.Count == 0)
            {
                JobEvents.Add(new JobEvent(JobEventKind.NoBids, job));
                CallOff(job);
                return;
            }
            if (job.Client != null)
            {
                job.State = JobState.Choosing;
                job.Next = today.AddDays(ChoosingDays);
                JobEvents.Add(new JobEvent(JobEventKind.BidsIn, job));
                return;
            }

            // Other clients take the best price for what they get.
            int best = 0;
            for (int i = 1; i < job.Bids.Count; i++)
            {
                if (Weighed(job.Bids[i]) < Weighed(job.Bids[best])) best = i;
            }
            for (int i = 0; i < job.Bids.Count; i++)
            {
                if (i != best && job.Bids[i].Firm != 0) JobEvents.Add(new JobEvent(JobEventKind.Lost, job, job.Bids[i].Firm, job.Bids[best].Price));
            }
            if (job.Bids[best].Firm == 0) Drop(job);
            else Give(job, best, today);
        }

        private static Money Weighed(JobBid bid) => bid.Price * (Fix.One + (Fix.One - bid.Standing) * Fix.Ratio(3, 10));

        /// <summary>True if open jobs already fill its crews for the time this one takes.</summary>
        private bool IsBusy(Firm firm, Job job) => DaysFor(firm, job) > PermitDays(job) + (job.First == 0 ? job.UsualDays : (int)WideMath.MulDiv(job.UsualDays, WorkFrom(job.First).Raw, Fix.Scale)) * 13 / 10 + 10;

        /// <summary>Wages and materials are paid long before a stage is. A firm should have the money for the largest stage of each of its jobs.</summary>
        public bool CanCarry(Firm firm, Job job, Money price)
        {
            Fix largest = Fix.Zero;
            foreach (BuildStage stage in _settings.Stages) largest = Fix.Max(largest, stage.Share);
            if (job.First > 0) largest = Fix.Min(Fix.One, largest / WorkFrom(job.First));
            Money ahead = price;
            foreach (Job other in _jobs)
            {
                if (other != job && other.Firm == firm.Number) ahead += other.Price - other.Paid;
            }
            return ahead * largest <= CashOf(firm) * Fix.Ratio(75, 100);
        }

        /// <summary>The client gives the job to one of the bidders.</summary>
        public void Give(Job job, int index, GameDate today)
        {
            JobBid bid = job.Bids[index];
            job.Firm = bid.Firm;
            job.Builder = bid.Name;
            job.Standing = bid.Standing;
            job.Price = bid.Price;
            job.Started = today;
            job.Due = today.AddDays(bid.Days);
            job.State = JobState.Permit;
            job.Next = today.AddDays(DaysBefore(job));
            job.Bids.Clear();
            if (job.Firm != 0) JobEvents.Add(new JobEvent(JobEventKind.Won, job, job.Firm, job.Price));
            if (!job.IsResumed) return;
            job.State = JobState.Building;
            job.Paid = Money.Zero;
        }

        /// <summary>A client changes their mind before the work begins.</summary>
        public void CallOff(Job job)
        {
            if (job.IsResumed) JobEvents.Add(new JobEvent(JobEventKind.Abandoned, job));
            Drop(job);
        }

        /// <summary>The builder is gone. The finished stages and half of the open one stay, and new builders are asked for the rest.</summary>
        private void LoseBuilder(Job job, GameDate today)
        {
            job.Firm = 0;
            job.Unpaid = false;
            if (job.State == JobState.Building || job.IsResumed)
            {
                job.IsResumed = true;
                job.From = job.Stage;
                job.Done *= Half;
            }
            job.State = JobState.Bidding;
            job.Pace = JobPace.Usual;
            job.Next = today.AddDays(BiddingDays);
            JobEvents.Add(new JobEvent(JobEventKind.BuilderBroke, job));
        }

        /// <summary>At the start of a stage its materials are ordered. When the region's stores are nearly empty they come late.</summary>
        private void AwaitMaterials(Job job, GameDate today)
        {
            BuildStage stage = _settings.Stages[job.Stage];
            int days = stage.Uses.Count == 0 ? 0 : 1;
            foreach (int good in stage.Uses)
            {
                if (_goods.DaysInStore(good) < Fix.FromInt(LowStoreDays)) days = Math.Max(days, 4 + (int)_rng.NextBelow(9));
            }
            if (days > 1) days = Math.Max(1, Sooner(days, SpeedOf(job.Pace)));
            job.Next = today.AddDays(days);
            if (days > 1) JobEvents.Add(new JobEvent(JobEventKind.Waiting, job, job.Firm));
        }

        /// <summary>What a builder outside the game gets done in a day, as a part of the whole job.</summary>
        private Fix OutsideStep(Job job, GameDate today)
        {
            if (today < job.Next) return Fix.Zero;
            Fix step = Fix.Ratio(1, Math.Max(1, job.UsualDays)) * Between(85, 112) * (Half + job.Standing * Half) * SpeedOf(job.Pace);
            FirmKind? kind = _settings.Kinds.Find(item => Suits(item, job.Area));
            if (kind == null || job.Region < 0) return step;
            long made = WideMath.MulDiv(WorkOf(kind, job), step.Raw, Fix.Scale);
            int k = _settings.Kinds.IndexOf(kind);
            for (int i = 0; i < kind.Inputs.Count; i++)
            {
                long need = Thousandths(WideMath.MulDiv(WideMath.MulDiv(made, _perUnit[k][i].Raw, Fix.Scale / 1_000), UseNow(job, kind.Inputs[i].Good).Raw, Fix.Scale));
                if (need > 0) _goods.Buy(kind.Inputs[i].Good, job.Region, need);
            }
            return step;
        }

        /// <summary>How much of a good this stage takes, against its average over the whole job.</summary>
        private Fix UseNow(Job job, int good)
        {
            bool isStaged = false;
            Fix share = Fix.Zero;
            for (int i = 0; i < _settings.Stages.Count; i++)
            {
                if (!_settings.Stages[i].Uses.Contains(good)) continue;
                isStaged = true;
                share += _settings.Stages[i].Share;
            }
            if (!isStaged) return Fix.One;
            return _settings.Stages[job.Stage].Uses.Contains(good) ? Fix.One / share : Fix.Zero;
        }

        /// <summary>The most of its own jobs a firm can do today, in thousandths of a unit.</summary>
        private long JobsToday(Firm firm, GameDate today)
        {
            long total = 0;
            foreach (Job job in _jobs)
            {
                if (job.Firm == firm.Number && IsMoving(job, today)) total += MostToday(firm, job);
            }
            return total;
        }

        private static bool IsMoving(Job job, GameDate today) => job.State == JobState.Building && !job.Unpaid && today >= job.Next;

        private long MostToday(Firm firm, Job job) => Math.Max(1, WideMath.MulDiv(WorkOf(firm.Kind, job), (HurryPart * SpeedOf(job.Pace)).Raw, Fix.Scale) / Math.Max(1, job.UsualDays));

        /// <summary>Shares the day's work among a firm's jobs, oldest first, and notes what each takes from the store.</summary>
        private void WorkOnJobs(Firm firm, long made, long[] needs, GameDate today)
        {
            int k = _settings.Kinds.IndexOf(firm.Kind);
            for (int j = 0; j < _jobs.Count && made > 0; j++)
            {
                Job job = _jobs[j];
                if (job.Firm != firm.Number || !IsMoving(job, today)) continue;
                long part = Math.Min(made, MostToday(firm, job));
                made -= part;
                for (int i = 0; i < needs.Length; i++)
                    needs[i] += WideMath.MulDiv(WideMath.MulDiv(part, _perUnit[k][i].Raw, Fix.Scale / 1_000), UseNow(job, firm.Kind.Inputs[i].Good).Raw, Fix.Scale);
                Advance(job, Fix.Ratio(part, WorkOf(firm.Kind, job)), firm, today);
                if (j < _jobs.Count && _jobs[j] != job) j--;
            }
        }

        private void Advance(Job job, Fix step, Firm? firm, GameDate today)
        {
            if (step <= Fix.Zero) return;
            job.Done += step / _settings.Stages[job.Stage].Share;
            if (job.Done < Fix.One) return;
            job.Done = Fix.One;
            job.UnpaidSince = today;
            FinishStage(job, firm, today);
        }

        private Money StagePay(Job job, GameDate today)
        {
            if (job.Stage + 1 < _settings.Stages.Count) return (job.Price - job.Paid) * (_settings.Stages[job.Stage].Share / WorkFrom(job.Stage));
            Fix fine = Fix.Min(MostFine, LateFine * Fix.FromInt(Math.Max(0, today.DayNumber - job.Due.DayNumber)));
            return Money.Max(Money.Zero, job.Price - job.Paid - job.Price * fine);
        }

        private void FinishStage(Job job, Firm? firm, GameDate today)
        {
            Money pay = StagePay(job, today);
            if (job.Client != null && _ledger.Get(job.ClientAccount).Balance < pay)
            {
                if (!job.Unpaid) JobEvents.Add(new JobEvent(JobEventKind.ClientCannotPay, job, job.Firm, pay));
                job.Unpaid = true;
                return;
            }
            job.Unpaid = false;
            if (job.Client != null) _ledger.Transfer(job.ClientAccount, _outside, pay);
            if (firm != null)
            {
                firm.Current.Sales += pay;
                Receive(firm, pay);
            }
            job.Paid += pay;
            job.Stage++;
            job.Done = Fix.Zero;
            if (job.Stage < _settings.Stages.Count)
            {
                JobEvents.Add(new JobEvent(JobEventKind.StageDone, job, job.Firm, pay));
                AwaitMaterials(job, today);
                return;
            }
            JobEvents.Add(new JobEvent(JobEventKind.Finished, job, job.Firm, pay));
            Drop(job);

            // Word gets around: builders who finish on time become better known.
            if (firm != null) firm.Reputation = Fix.Clamp(firm.Reputation + Fix.Ratio(today <= job.Due ? 3 : -4, 100), Fix.Ratio(4, 10), Fix.Ratio(2, 1));
        }

        private void AskAgain(Job job, GameDate today)
        {
            FinishStage(job, job.Firm == 0 ? null : Find(job.Firm), today);
            if (!job.Unpaid || today.DayNumber - job.UnpaidSince.DayNumber < DaysUntilStopped) return;
            JobEvents.Add(new JobEvent(JobEventKind.Stopped, job, job.Firm));
            Drop(job);
        }

        /// <summary>When a builder is sold, somebody outside the game finishes its jobs. When it goes bankrupt, clients in the game must find another.</summary>
        private void LeaveJobs(Firm firm, bool broke, GameDate today)
        {
            for (int i = _jobs.Count - 1; i >= 0; i--)
            {
                Job job = _jobs[i];
                job.Bids.RemoveAll(bid => bid.Firm == firm.Number);
                if (job.Firm != firm.Number) continue;
                if (job.Client == null && job.State != JobState.Building) _jobs.RemoveAt(i);
                else if (broke && job.Client != null) LoseBuilder(job, today);
                else
                {
                    // Outside builders do nothing extra for free.
                    if (firm.Owner == job.Client) job.Pace = JobPace.Usual;
                    job.Firm = 0;
                }
            }
        }

        private void SyncJobs(StateSync s)
        {
            _lastJob = s.Value("last_job", _lastJob);
            s.List("jobs", _jobs, Job.Sync);
        }
    }
}
