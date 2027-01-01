using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.Banks
{
    public enum BankOutcome
    {
        Done = 0,
        NotEnoughMoney = 1,
        OutOfRange = 2,
        NotAvailable = 3,
    }

    /// <summary>Someone who could run a bank for its owner.</summary>
    public readonly struct BankManagerOffer
    {
        public readonly int Level;
        public readonly string Words;
        public readonly Fix Skill;
        public readonly Money YearlyPay;

        public BankManagerOffer(int level, string words, Fix skill, Money yearlyPay)
        {
            Level = level;
            Words = words;
            Skill = skill;
            YearlyPay = yearlyPay;
        }
    }

    /// <summary>Opening, buying, selling and everything else an owner decides.</summary>
    public sealed partial class BankEngine
    {
        public const int MostOwned = 10, LongestName = 40, DaysForMoney = 60, ReviewToBuy = 60;
        private const int TalksPause = 30;
        private static readonly string[] ManagerWords = { "New to the job", "Experienced", "Among the best" };
        private static readonly int[] ManagerSkills = { 35, 60, 85 }, ManagerPrices = { 70, 100, 190 };
        private static readonly Fix QuickPart = Fix.Ratio(80, 100), NewBranch = Fix.Ratio(25, 100);

        // ---- What a bank is worth ------------------------------------------------------------------------------

        /// <summary>Whoever inherits a bank counts as having paid what their part is worth today.</summary>
        public void StepUp(Bank bank) => bank.Basis = Money.Max(bank.Basis, ValueOf(bank) * bank.OwnerPart);

        /// <summary>
        /// What a careful buyer would pay: half for what is left after all debts, with bonds at today's price, and half
        /// for what the bank usually earns. What its own owner pays above the base rate does not count: that is money going round in a circle.
        /// Capital far beyond what the bank needs is worth little less than itself, as a buyer could take it out.
        /// </summary>
        public Money ValueOf(Bank bank)
        {
            Money own = CapitalOf(bank) + BondGain(bank);
            if (own <= Money.Zero) return Money.Zero;
            int count = Math.Min(8, bank.Reports.Count);
            if (count == 0) return own * Fix.Ratio(95, 100);
            Money earned = Money.Zero;
            for (int i = bank.Reports.Count - count; i < bank.Reports.Count; i++) earned += bank.Reports[i].Profit - bank.Reports[i].Aside * (Fix.One - _world.ProfitTax());
            earned = earned * Fix.Ratio(4, count);
            Fix years = Fix.FromInt(11) * Fix.Clamp(Fix.One - (_macro.Yield10Year - Fix.Ratio(4, 100)) * Fix.FromInt(4), Fix.Ratio(6, 10), Fix.Ratio(12, 10));
            Money spare = SpareOf(bank);
            own -= spare;
            return spare * Fix.Ratio(95, 100) + Money.Min(Money.Max(own * Half + earned * (years * Half), own * Fix.Ratio(40, 100)), own * Fix.Ratio(5, 2));
        }

        /// <summary>Capital that the bank would not need if its owner paid back what they borrowed from it.</summary>
        private Money SpareOf(Bank bank)
        {
            Money risk = Money.Max(Weighted(bank) - bank.OwnerLoans * _settings.OwnerWeight, AssetsOf(bank) * LeastWeight);
            return Money.Max(Money.Zero, CapitalOf(bank) - risk * (NeededBy(bank) + Fix.Ratio(4, 100)));
        }

        /// <summary>What the owner would get for a sale today.</summary>
        public Money QuickPrice(Bank bank) => ValueOf(bank) * bank.OwnerPart * QuickPart;

        /// <summary>What the family that has it wants to hear before it talks. Zero if it is not for sale at all.</summary>
        public Money WantedFor(Bank bank) => bank.Owner != null || bank.IsListed || bank.OwnerPart < Fix.One ? Money.Zero : Rounded(ValueOf(bank) * Fix.Ratio(140, 100));
        private Money LowestFor(Bank bank, Fix talks) => ValueOf(bank) * (Fix.Ratio(128, 100) - bank.Appetite * Fix.Ratio(12, 100) - talks * Fix.Ratio(8, 100));

        private static Money Rounded(Money amount)
        {
            long step = 100;
            while (amount.Cents / step >= 1_000) step *= 10;
            return Money.FromCents(amount.Cents / step * step);
        }

        public int OwnedBy(ActorId person)
        {
            int count = 0;
            foreach (Bank bank in _banks) if (bank.Owner == person) count++;
            return count;
        }

        // ---- Asking the Central Bank ---------------------------------------------------------------------------

        /// <summary>How much more capital than usual someone must show. A past with fines, failed banks or unpaid debts can be made up for with money.</summary>
        public static Fix FitFactor(int points) => Fix.One + Fix.Ratio(Math.Min(points, 8), 4);

        public Money CapitalFor(BankSize size, int points) => size.Capital * (Scale * FitFactor(points));
        public Money SetupFor(BankSize size) => size.Setup * Scale;
        public Money FeeFor(BankSize size) => size.Fee * Scale;
        public Money BranchPriceFor(BankSize size) => size.BranchPrice * Scale;

        /// <summary>What a buyer must still have after paying, if their past calls for it.</summary>
        public Money CushionFor(Bank bank, int points) => Money.Max(Money.Zero, CapitalOf(bank)) * (FitFactor(points) - Fix.One) + (bank.Stage == BankStage.Sound ? Money.Zero : MissingFor(bank, NeededBy(bank)));

        private BankOutcome No(string why, out string message, BankOutcome outcome = BankOutcome.NotAvailable)
        {
            message = why;
            return outcome;
        }

        private bool MayApply(ActorId person, out string message)
        {
            message = Applications.Exists(item => item.Person == person) ? "You are already waiting for an answer. Take that application back first."
                : OwnedBy(person) >= MostOwned ? "You can own at most " + MostOwned + " banks." : "";
            return message.Length == 0;
        }

        private string CheckName(ref string name, Bank? own = null)
        {
            string wanted = name = (name ?? "").Trim();
            if (wanted.Length < 2 || wanted.Length > LongestName) return "The name can have from 2 to " + LongestName + " letters.";
            foreach (char letter in wanted) if (letter < ' ') return "The name has a letter that cannot be used.";
            return _banks.Exists(bank => bank != own && bank.Name == wanted) || _world.IsNameTaken(wanted) ? "That name is taken." : "";
        }

        public bool IsNameFree(string name) => CheckName(ref name).Length == 0;

        /// <param name="points">What in the person's past counts against them.</param>
        public BankOutcome ApplyToOpen(ActorId person, AccountId account, string sizeId, int region, string name, Money capital, int points, GameDate today, out string message)
        {
            BankSize? size = _settings.FindSize(sizeId);
            if (size == null || region < -1 || region >= _settings.Regions.Count || (size.OneRegion && region < 0)) return No("Choose a size and a region.", out message);
            if (!MayApply(person, out message)) return BankOutcome.NotAvailable;
            string problem = CheckName(ref name);
            if (problem.Length > 0) return No(problem, out message, BankOutcome.OutOfRange);
            Money least = CapitalFor(size, points), fee = FeeFor(size), all = capital + SetupFor(size) + fee, cash = _ledger.Get(account).Balance;
            if (capital < least) return No("The Central Bank asks for at least " + least + " of capital.", out message, BankOutcome.OutOfRange);
            if (cash < all) return No("With the fee and the setup you need " + (all - cash) + " more.", out message, BankOutcome.NotEnoughMoney);
            _ledger.Transfer(account, _world.Government, fee);
            Add(new BankApplication { Ask = BankAsk.Open, Person = person, Size = size.Id, Region = size.OneRegion ? region : -1, Name = name, Money = capital, Answer = today.AddDays(size.ReviewDays) });
            message = "You applied. The Central Bank answers on " + today.AddDays(size.ReviewDays).Words + ". Keep " + (capital + SetupFor(size)) + " ready until then.";
            return BankOutcome.Done;
        }

        private void Add(BankApplication item)
        {
            item.Number = ++_lastApplication;
            Applications.Add(item);
        }

        public Money FeeToBuy(Money price) => price * Fix.Ratio(2, 100);

        public BankOutcome ApplyToBuy(Bank bank, ActorId person, AccountId account, Money offer, Fix talks, int points, GameDate today, out string message)
        {
            if (bank.Owner != null || bank.OwnerPart < Fix.One) return No("That bank is not for sale.", out message);
            if (bank.IsListed) return No("Its shares trade on the stock market.", out message);
            if (!MayApply(person, out message)) return BankOutcome.NotAvailable;
            if (today < bank.TalksFrom) return No("The owners turned down your last offer and will talk again on " + bank.TalksFrom.Words + ".", out message);
            Money wanted = WantedFor(bank);
            if (offer <= Money.Zero || offer > Money.Max(wanted, Money.FromUnits(1_000))) return No("Offer up to " + wanted + ".", out message, BankOutcome.OutOfRange);
            Money fee = FeeToBuy(offer), all = offer + fee + CushionFor(bank, points), cash = _ledger.Get(account).Balance;
            if (cash < all) return No("The Central Bank wants to see " + all + " in your account: the price, the costs and what the bank may need. You have " + (all - cash) + " too little.", out message, BankOutcome.NotEnoughMoney);
            Money lowest = LowestFor(bank, talks);
            if (offer < lowest)
            {
                bank.TalksFrom = today.AddDays(TalksPause);
                return No("The owners said no. They hinted that about " + Rounded(lowest * Fix.Ratio(103, 100)) + " would do, and will talk again in " + TalksPause + " days.", out message);
            }
            _ledger.Transfer(account, _world.Outside, fee);
            Add(new BankApplication { Ask = BankAsk.Buy, Person = person, Size = bank.Size.Id, Region = bank.Region, Name = bank.Name, Bank = bank.Number, Money = offer, Answer = today.AddDays(ReviewToBuy) });
            message = "The owners agree. The Central Bank answers on " + today.AddDays(ReviewToBuy).Words + ". Keep " + offer + " ready until then.";
            return BankOutcome.Done;
        }

        public BankOutcome ApplyToGrow(Bank bank, int points, GameDate today, out string message)
        {
            int place = _settings.PlaceOf(bank.Size);
            if (place + 1 >= _settings.Sizes.Count) return No("There is no larger size.", out message);
            if (!MayApplyToGrow(bank, out message)) return BankOutcome.NotAvailable;
            BankSize next = _settings.Sizes[place + 1];
            Money least = CapitalFor(next, points), fee = FeeFor(next) + SetupFor(next);
            if (CountedCapital(bank) - fee < least) return No("The bank needs " + (least + fee) + " of capital for that: " + least + ", and " + fee + " for the fee and new systems. It has " + CountedCapital(bank) + ".", out message, BankOutcome.NotEnoughMoney);
            if (CashOf(bank) - ReservesNeeded(bank) < fee) return No("The bank needs " + fee + " in cash for the fee and new systems.", out message, BankOutcome.NotEnoughMoney);
            Give(bank, fee);
            bank.Current.Costs += fee;
            Add(new BankApplication { Ask = BankAsk.Grow, Person = bank.Owner!.Value, Size = next.Id, Region = -1, Name = bank.Name, Bank = bank.Number, Answer = today.AddDays(next.ReviewDays) });
            message = "The bank applied. The Central Bank answers on " + today.AddDays(next.ReviewDays).Words + ".";
            return BankOutcome.Done;
        }

        private bool MayApplyToGrow(Bank bank, out string message)
        {
            message = Applications.Exists(item => item.Person == bank.Owner) ? "You are already waiting for an answer. Take that application back first."
                : bank.Stage != BankStage.Sound ? "The Central Bank only looks at this once the bank has enough capital." : "";
            return message.Length == 0;
        }

        public BankOutcome TakeBack(ActorId person, out string message)
        {
            int count = Applications.RemoveAll(item => item.Person == person);
            return count == 0 ? No("You are not waiting for an answer.", out message) : No("Your application has ended. Fees are not paid back.", out message, BankOutcome.Done);
        }

        private void Drop(BankApplication item, string text)
        {
            Applications.Remove(item);
            Events.Add(new BankEvent(BankEventKind.Told, null, text));
            _dropped.Add(item.Person);
        }

        /// <summary>For each event without a bank, whom it is for.</summary>
        private readonly List<ActorId> _dropped = new List<ActorId>();

        /// <summary>The world sets these, so that answers can look at the person as they are on that day.</summary>
        public Func<ActorId, int> PointsOf { get; set; } = _ => 0;
        public Func<ActorId, AccountId> AccountOf { get; set; } = _ => default;

        /// <summary>Whether the person has the hours to run a bank.</summary>
        public Func<ActorId, bool> HasTime { get; set; } = _ => true;

        private void StepApplications(GameDate today)
        {
            foreach (BankApplication item in Applications.ToArray())
            {
                if (!Applications.Contains(item)) continue;
                if (item.WaitsForMoney && today > item.Answer) Drop(item, "The money for " + item.Name + " did not come in time, so the Central Bank's yes has ended.");
                else if (item.WaitsForMoney || today >= item.Answer) Answer(item, today);
            }
        }

        /// <summary>The Central Bank answers. By hand it can also say yes or no before the day.</summary>
        public void Answer(BankApplication item, GameDate today)
        {
            BankSize size = _settings.FindSize(item.Size)!;
            AccountId account = AccountOf(item.Person);
            Money cash = _ledger.Get(account).Balance;
            int points = PointsOf(item.Person);
            Bank? bank = item.Bank == 0 ? null : Find(item.Bank);
            switch (item.Ask)
            {
                case BankAsk.Open:
                    if (item.Money < CapitalFor(size, points) && !item.WaitsForMoney)
                    {
                        Drop(item, "The Central Bank said no to " + item.Name + ". With what it found in your past, it asks for " + CapitalFor(size, points) + " of capital.");
                        return;
                    }
                    if (cash < item.Money + SetupFor(size))
                    {
                        Wait(item, "The Central Bank says yes to " + item.Name + ". You need " + (item.Money + SetupFor(size)) + " in your account.", today);
                        return;
                    }
                    Applications.Remove(item);
                    Open(item, size, account, today);
                    return;

                case BankAsk.Buy:
                    if (bank == null || bank.Owner != null || bank.OwnerPart < Fix.One)
                    {
                        Drop(item, item.Name + " is not for sale any more, so your application has ended.");
                        return;
                    }
                    if (cash < item.Money + CushionFor(bank, points))
                    {
                        Wait(item, "The Central Bank says yes to your purchase of " + item.Name + ". You need " + (item.Money + CushionFor(bank, points)) + " in your account.", today);
                        return;
                    }
                    Applications.Remove(item);
                    HandTo(bank, item, account, today);
                    return;

                default:
                    Applications.Remove(item);
                    if (bank == null || bank.Owner != item.Person) return;
                    if (CountedCapital(bank) < CapitalFor(size, points))
                    {
                        Tell(bank, "The Central Bank said no: " + bank.Name + " no longer has the " + CapitalFor(size, points) + " of capital that a " + size.Name.ToLowerInvariant() + " needs.");
                        return;
                    }
                    bank.Size = size;
                    if (!size.OneRegion) bank.Region = -1;
                    bank.Note(today, "It became a " + size.Name.ToLowerInvariant() + ".");
                    Tell(bank, bank.Name + " is now a " + size.Name.ToLowerInvariant() + ".");
                    return;
            }
        }

        public void Refuse(BankApplication item) => Drop(item, "The Central Bank said no to your application for " + item.Name + ".");

        private void Wait(BankApplication item, string text, GameDate today)
        {
            if (item.WaitsForMoney) return;
            item.WaitsForMoney = true;
            item.Answer = today.AddDays(DaysForMoney);
            Events.Add(new BankEvent(BankEventKind.Warned, null, text + " It waits until " + item.Answer.Words + "."));
            _dropped.Add(item.Person);
        }

        /// <summary>The person an event without a bank is for. Each can be asked for once, in order.</summary>
        public ActorId? TakeAddressee()
        {
            if (_dropped.Count == 0) return null;
            ActorId first = _dropped[0];
            _dropped.RemoveAt(0);
            return first;
        }

        private Bank NewBank(string name, BankSize size, int region, GameDate today)
        {
            var bank = new Bank { Number = ++_lastNumber, Name = name, Size = size, Region = region, Since = today, RescuedOn = today, NextExam = today.AddDays(365), RaiseBy = today, StoppedUntil = today, TalksFrom = today, Plan = BankPlan.Usual, Skill = Half, Appetite = Half, ControlScore = Fix.FromInt(67), Known = NewBranch, BondYears = Fix.FromInt(5), Trust = Fix.One };
            bank.Actor = _world.Register(name);
            bank.Account = _ledger.Open(bank.Actor, AccountKind.Cash);
            _banks.Add(bank);
            return bank;
        }

        private void Open(BankApplication item, BankSize size, AccountId account, GameDate today)
        {
            Bank bank = NewBank(item.Name, size, item.Region, today);
            bank.Owner = item.Person;
            bank.OwnerAccount = account;
            bank.Basis = item.Money + SetupFor(size);
            _ledger.Transfer(account, _world.Outside, SetupFor(size));
            CountPaidIn(bank, item.Money);
            _ledger.Transfer(account, bank.Account, item.Money);
            bank.Current.PaidIn = item.Money;
            Money branch = BranchPriceFor(size);
            Give(bank, branch);
            bank.Property = branch;
            bank.Branches = 1;
            bank.ManagerLevel = 1; // So that its own hours do not count yet.
            bool runs = HasTime(item.Person);
            SetManager(bank, runs ? 0 : 2);
            bank.Note(today, "The Central Bank gave the bank its charter.");
            Tell(bank, "The Central Bank said yes. " + bank.Name + " is open, with " + item.Money + " of capital and one branch." + (runs ? "" : " You have no time for it, so " + bank.Manager + " runs it."));
            Announce(bank, bank.Name + " opens its doors.");
        }

        private void HandTo(Bank bank, BankApplication item, AccountId account, GameDate today)
        {
            _ledger.Transfer(account, _world.Outside, item.Money);
            Take(bank, bank.OwnerLoans); // The family pays back what it owed.
            bank.OwnerLoans = Money.Zero;
            bank.Owner = item.Person;
            bank.OwnerAccount = account;
            bank.Basis = item.Money;
            bank.Since = today;
            bank.PaidWhileOwing = Money.Zero;
            bank.Control = PlanControl.Asks;
            bank.Asking = Money.Zero;
            SetManager(bank, 2);
            bank.Note(today, "The bank has a new owner.");
            Tell(bank, "The Central Bank said yes. " + bank.Name + " is yours. " + bank.Manager + " runs it until you decide otherwise.", item.Money);
            Announce(bank, bank.Name + " has a new owner.");
        }

        // ---- Running it ----------------------------------------------------------------------------------------

        public List<BankManagerOffer> ManagersFor(Bank bank)
        {
            var offers = new List<BankManagerOffer>();
            for (int i = 0; i < ManagerWords.Length; i++) offers.Add(new BankManagerOffer(i + 1, ManagerWords[i], Fix.Ratio(ManagerSkills[i], 100), bank.Size.ManagerPay * (Scale * Fix.Ratio(ManagerPrices[i], 100))));
            return offers;
        }

        public Money ManagerPay(Bank bank) => bank.RunByOwner ? Money.Zero : bank.Size.ManagerPay * (Scale * Fix.Ratio(ManagerPrices[Math.Max(1, bank.ManagerLevel) - 1], 100));

        private void SetManager(Bank bank, int level)
        {
            bank.ManagerLevel = level;
            bank.Manager = level == 0 ? "" : _settings.People[(int)_rng.NextBelow(_settings.People.Count)];
            if (level > 0) bank.Skill = Fix.Ratio(ManagerSkills[level - 1], 100);
        }

        public BankOutcome SetBoss(Bank bank, int level, out string message)
        {
            if (level < 0 || level > ManagerWords.Length) return No("Choose who runs the bank.", out message, BankOutcome.OutOfRange);
            if (level != bank.ManagerLevel) SetManager(bank, level);
            return No(level == 0 ? "You run " + bank.Name + " yourself. It takes " + Bank.HoursNeeded + " hours a week." : bank.Manager + " now runs " + bank.Name + ".", out message, BankOutcome.Done);
        }

        /// <summary>Someone who runs their own bank brings their own skill.</summary>
        public void SetOwnerSkill(ActorId owner, Fix skill)
        {
            foreach (Bank bank in _banks) if (bank.Owner == owner && bank.RunByOwner) bank.Skill = skill;
        }

        public BankOutcome SetPlan(Bank bank, BankPlan plan, bool automatic, out string message)
        {
            string problem = plan.Problem();
            if (problem.Length > 0) return No(problem, out message, BankOutcome.OutOfRange);
            if (bank.Stage == BankStage.Managed) return No("The Central Bank runs this bank now.", out message);
            bank.Plan = plan;
            bank.HasIdea = false;
            LeaveStyle(bank);
            if (automatic) bank.Control = PlanControl.Manager;
            else if (bank.Control == PlanControl.Manager) bank.Control = PlanControl.Asks;
            return No(automatic ? "Your managers now adjust the plan every quarter." : "Done. Rates change today, and the books follow month by month.", out message, BankOutcome.Done);
        }

        public BankOutcome SetControl(Bank bank, PlanControl control, out string message)
        {
            if (control != PlanControl.Owner && control != PlanControl.Asks && control != PlanControl.Manager) return No("Choose who decides.", out message, BankOutcome.OutOfRange);
            bank.Control = control;
            if (control == PlanControl.Owner) LeaveStyle(bank);
            if (control != PlanControl.Asks) bank.HasIdea = false;
            string boss = bank.RunByOwner ? "Your staff" : bank.Manager;
            return No(control == PlanControl.Owner ? "From now on only you change the plan." : control == PlanControl.Asks ? boss + " will ask you before anything changes." : boss + (bank.RunByOwner ? " now adjust" : " now adjusts") + " the plan every quarter.", out message, BankOutcome.Done);
        }

        /// <summary>The owner answers a suggestion.</summary>
        public BankOutcome Answer(Bank bank, bool yes, out string message)
        {
            if (!bank.HasIdea) return No("Nothing is waiting for your answer.", out message);
            if (bank.Stage == BankStage.Managed) return No("The Central Bank runs this bank now.", out message);
            bank.HasIdea = false;
            if (!yes) return No("Everything stays as it is.", out message, BankOutcome.Done);
            bank.Plan = bank.Idea;
            string done = "Done. The new plan starts today.";
            if (bank.IdeaBranches > 0)
            {
                OpenBranches(bank, bank.IdeaBranches, out string about);
                done += " " + about;
            }
            return No(done, out message, BankOutcome.Done);
        }

        /// <summary>Notes that the owner puts in money while owing one of their own banks.</summary>
        private void CountPaidIn(Bank bank, Money amount)
        {
            if (OwedToOwn(bank.Owner!.Value) > Money.Zero) bank.PaidWhileOwing += amount;
        }

        public BankOutcome PutMoneyIn(Bank bank, Money amount, out string message)
        {
            Money cash = _ledger.Get(bank.OwnerAccount).Balance;
            if (amount <= Money.Zero) return No("Enter an amount above $0.00.", out message, BankOutcome.OutOfRange);
            if (cash < amount) return No("You need " + (amount - cash) + " more.", out message, BankOutcome.NotEnoughMoney);
            CountPaidIn(bank, amount);
            _ledger.Transfer(bank.OwnerAccount, bank.Account, amount);
            bank.Basis += amount;
            bank.Current.PaidIn += amount;
            Money lost = NotCounted(bank);
            return No("You put " + amount + " into " + bank.Name + "." + (lost > Money.Zero ? " While you owe your own banks, " + lost + " of what you put in does not count as capital." : ""), out message, BankOutcome.Done);
        }

        public BankOutcome TakeMoneyOut(Bank bank, Money amount, out string message)
        {
            Money most = MostOut(bank);
            if (amount <= Money.Zero || amount > most) return No(most > Money.Zero ? "You can take out up to " + most + " now." : "The bank needs all of its capital and cash.", out message, BankOutcome.OutOfRange);
            Money mine = amount * bank.OwnerPart, kept = Money.Max(Money.Zero, CapitalOf(bank) - Money.Max(Money.Zero, bank.Basis)), taxed = Money.Min(mine, kept);
            _ledger.Transfer(bank.Account, bank.OwnerAccount, mine);
            _ledger.Transfer(bank.Account, _world.CentralBank, amount - mine);
            bank.Basis -= mine - taxed;
            bank.PaidWhileOwing = Money.Max(Money.Zero, bank.PaidWhileOwing - amount);
            bank.Current.PaidOut += amount;
            Events.Add(new BankEvent(BankEventKind.PaidOut, bank, bank.Name + " paid you " + mine + ".", mine, taxed));
            return No("You took " + mine + " out of " + bank.Name + "." + (taxed > Money.Zero ? " " + taxed + " of it is taxed as a dividend." : ""), out message, BankOutcome.Done);
        }

        public BankOutcome OpenBranches(Bank bank, int count, out string message)
        {
            if (count < 1 || bank.Branches + count > bank.Size.MostBranches) return No("A " + bank.Size.Name.ToLowerInvariant() + " can have up to " + bank.Size.MostBranches + " branches.", out message, BankOutcome.OutOfRange);
            if (bank.Stage != BankStage.Sound) return No("The Central Bank does not allow new branches until there is enough capital.", out message);
            Money price = BranchPriceFor(bank.Size) * Fix.FromInt(count), start = price * Fix.Ratio(1, 5), cash = Liquid(bank) - ReservesNeeded(bank);
            if (cash < price + start) return No(bank.Name + " needs " + (price + start - cash) + " more cash for that.", out message, BankOutcome.NotEnoughMoney);
            GetCash(bank, price + start);
            Grow(bank, count, price, start);
            return No(bank.Name + " opened " + (count == 1 ? "a new branch" : count + " new branches") + ". People there must get to know it first.", out message, BankOutcome.Done);
        }

        private void Grow(Bank bank, int count, Money price, Money start)
        {
            Give(bank, price + start);
            bank.Property += price;
            bank.Current.Costs += start;
            bank.Known = (bank.Known * Fix.FromInt(bank.Branches) + NewBranch * Fix.FromInt(count)) / Fix.FromInt(bank.Branches + count);
            bank.Branches += count;
        }

        public BankOutcome CloseBranches(Bank bank, int count, out string message)
        {
            if (count < 1 || count >= bank.Branches) return No("At least one branch must stay open.", out message, BankOutcome.OutOfRange);
            Money books = bank.Property * Fix.Ratio(count, bank.Branches), brings = books * Fix.Ratio(70, 100);
            bank.Property -= books;
            bank.Branches -= count;
            bank.Current.Costs += books - brings;
            Take(bank, brings);
            return No(bank.Name + " closed " + (count == 1 ? "a branch" : count + " branches") + " and got " + brings + " for the buildings. Customers there will leave.", out message, BankOutcome.Done);
        }

        public BankOutcome SellSomeBonds(Bank bank, Money amount, out string message)
        {
            Money most = bank.Bonds * BondPrice(bank);
            if (amount <= Money.Zero || amount > most) return No("The bonds would bring up to " + most + ".", out message, BankOutcome.OutOfRange);
            Money before = bank.Current.BondSales, got = SellBonds(bank, amount), gain = bank.Current.BondSales - before;
            return No("The bank sold bonds for " + got + (gain < Money.Zero ? " and lost " + -gain + " on them." : "."), out message, BankOutcome.Done);
        }

        public BankOutcome Rename(Bank bank, string name, out string message)
        {
            string problem = CheckName(ref name, bank);
            if (problem.Length > 0) return No(problem, out message, BankOutcome.OutOfRange);
            bank.Name = name;
            return No("The bank is now called " + name + ".", out message, BankOutcome.Done);
        }

        public BankOutcome AskWindow(Bank bank, Money amount, out string message)
        {
            Money most = WindowRoom(bank);
            if (amount <= Money.Zero || amount > most) return No(most > Money.Zero ? "The Central Bank would lend up to " + most + " more against its loans." : "The bank has too little that could stand behind a loan.", out message, BankOutcome.OutOfRange);
            if (!_world.Window(bank, amount)) return No("The Central Bank does not lend to this bank.", out message);
            bank.Emergency += amount;
            bank.EmergencyRate = _macro.BaseRate + _settings.WindowSpread;
            Take(bank, amount);
            return No("The Central Bank lent " + amount + " at " + Percent(bank.EmergencyRate) + ". The bank pays it back as soon as it has cash to spare.", out message, BankOutcome.Done);
        }

        /// <summary>A loan from the Central Bank that somebody decided by hand. The world has made the money.</summary>
        public void TakeWindowLoan(Bank bank, Money amount, Fix rate)
        {
            bank.Emergency += amount;
            bank.EmergencyRate = rate;
            Take(bank, amount);
        }

        /// <summary>The Central Bank wants its money now. Bonds are sold for it, and all cash above half of the reserves goes out.</summary>
        public Money CallWindow(Bank bank)
        {
            Money spare = CashOf(bank) - ReservesNeeded(bank) * Half;
            if (spare < bank.Emergency) spare += SellBonds(bank, bank.Emergency - spare);
            return spare > Money.Zero ? RepayWindow(bank, spare) : Money.Zero;
        }

        public BankOutcome RepayWindow(Bank bank, Money amount, out string message)
        {
            if (bank.Emergency <= Money.Zero) return No("The bank owes the Central Bank nothing.", out message);
            Money most = Money.Min(bank.Emergency, CashOf(bank));
            if (amount <= Money.Zero) return No("Enter an amount above $0.00.", out message, BankOutcome.OutOfRange);
            Money back = RepayWindow(bank, Money.Min(amount, most));
            return No("The bank paid back " + back + ".", out message, BankOutcome.Done);
        }

        // ---- Loans to the owner --------------------------------------------------------------------------------

        /// <summary>
        /// What the bank could lend its owner now. There is no limit of its own. The cash must be there, and capital must
        /// stand behind it, much more than behind other loans.
        /// </summary>
        public Money MostToOwner(Bank bank)
        {
            if (bank.Stage != BankStage.Sound || bank.Emergency > Money.Zero || OwedToBanks(bank) > Money.Zero) return Money.Zero;
            if (RatioOf(bank) < NeededBy(bank)) return Money.Zero;
            Fix behind = Fix.One / NeededBy(bank), price = BondPrice(bank), cost = price < Fix.One ? Fix.One / price - Fix.One : Fix.Zero;
            Money spare = CashOf(bank) - ReservesNeeded(bank), room = CountedCapital(bank) * behind - Weighted(bank);
            Money most = room * (Fix.One / _settings.OwnerWeight);
            // Past the cash that is there, bonds must be sold. Below what the books say, each sale costs capital too.
            if (most > spare) most = Money.Max(spare, (room + spare * (cost * behind)) * (Fix.One / (_settings.OwnerWeight + cost * behind)));
            return Money.Max(Money.Zero, Money.Min(most, Liquid(bank) - ReservesNeeded(bank)));
        }

        /// <summary>Capital that must stand behind a loan to the owner.</summary>
        public Money CapitalBehind(Bank bank, Money amount) => amount * (_settings.OwnerWeight * NeededBy(bank));

        public string? WhyNoOwnerLoan(Bank bank) =>
            bank.Stage != BankStage.Sound ? "A bank with too little capital may not lend to its owner." : bank.Emergency > Money.Zero || OwedToBanks(bank) > Money.Zero ? "First the bank must pay back what it borrowed in a pinch." : null;

        /// <summary>Sells bonds until there is this much cash above the reserves, if there are enough.</summary>
        private void GetCash(Bank bank, Money amount)
        {
            Money spare = CashOf(bank) - ReservesNeeded(bank);
            if (spare < amount) SellBonds(bank, amount - spare);
        }

        /// <summary>The money leaves the bank. The caller has checked the amount and gives it to the person.</summary>
        public void LendToOwner(Bank bank, int account, Money amount, Fix rate, GameDate today)
        {
            GetCash(bank, amount);
            Give(bank, amount);
            bank.OwnerLoans += amount;
            OwnerLoans.Add(new OwnerLoan { Lender = bank.Number, Person = bank.Owner!.Value, Account = account, Left = amount, Booked = amount, Rate = rate, Began = today });
        }

        /// <summary>
        /// Looks at what is still owed on a loan and moves what was paid. Interest that was not paid is no income, and a
        /// loan that is long overdue is worth less every month.
        /// </summary>
        /// <param name="interest">Interest that was added to the debt since the last look.</param>
        public void FollowOwnerLoan(OwnerLoan loan, Money left, Money interest, bool longOverdue)
        {
            Bank bank = Find(loan.Lender)!;
            Money paid = Money.Max(Money.Zero, loan.Left - left + interest), booked = Money.Min(loan.Booked, left);
            if (longOverdue) booked = booked * Fix.Ratio(9, 10);
            Take(bank, paid);
            Money gain = paid + booked - loan.Booked;
            if (gain >= Money.Zero)
            {
                bank.Current.Interest += gain;
                bank.Current.Aside += AboveUsual(gain, loan.Rate);
            }
            else bank.Current.Losses -= gain;
            bank.OwnerLoans += booked - loan.Booked;
            loan.Booked = booked;
            loan.Left = left;
            if (left <= Money.Zero) OwnerLoans.Remove(loan);
        }

        /// <summary>After payments, money that the owner put in counts again up to what they paid back.</summary>
        public void RecountPaidIn()
        {
            foreach (Bank bank in _banks)
            {
                if (bank.PaidWhileOwing > Money.Zero && bank.Owner is ActorId owner) bank.PaidWhileOwing = Money.Min(bank.PaidWhileOwing, OwedToOwn(owner));
            }
        }

        // ---- Selling -------------------------------------------------------------------------------------------

        public Money OwedTo(Bank bank)
        {
            Money total = Money.Zero;
            foreach (OwnerLoan loan in OwnerLoans) if (loan.Lender == bank.Number) total += loan.Left;
            return total;
        }

        /// <summary>The part of an owner's interest that the money would not earn if it were lent at the base rate.</summary>
        private Money AboveUsual(Money interest, Fix rate) => rate <= _macro.BaseRate ? Money.Zero : interest * (Fix.One - _macro.BaseRate / rate);

        public BankOutcome Offer(Bank bank, Money lowest, out string message)
        {
            if (lowest < Money.Zero) return No("Enter an amount above $0.00.", out message, BankOutcome.OutOfRange);
            if (lowest > Money.Zero && bank.Stage == BankStage.Managed) return No("The Central Bank runs this bank now.", out message);
            if (lowest > Money.Zero && OwedTo(bank) > Money.Zero) return No("Buyers want you to pay back " + OwedTo(bank) + " to the bank first.", out message);
            if (lowest > Money.Zero && bank.OwnerPart < Fix.One) return No("The Central Bank owns most of it. Buy that part back first.", out message);
            bank.Asking = lowest;
            return No(lowest == Money.Zero ? "The bank is not for sale any more." : "Buyers can now make offers. The first who pays at least " + lowest + " gets it.", out message, BankOutcome.Done);
        }

        public BankOutcome SellNow(Bank bank, GameDate today, out string message)
        {
            if (OwedTo(bank) > Money.Zero) return No("Buyers want you to pay back " + OwedTo(bank) + " to the bank first.", out message);
            Money price = QuickPrice(bank);
            if (price <= Money.Zero) return No("Nobody would pay anything for it.", out message);
            if (bank.OwnerPart < Fix.One) return No("The Central Bank owns most of it. Buy that part back first.", out message);
            _ledger.Transfer(_world.Outside, bank.OwnerAccount, price);
            message = "You sold " + bank.Name + " for " + price + ".";
            LeaveOwner(bank, today, price, message);
            return BankOutcome.Done;
        }

        /// <summary>Another lender takes over what the owner owes the bank.</summary>
        private void PassOnLoans(Bank bank)
        {
            Take(bank, bank.OwnerLoans);
            bank.OwnerLoans = Money.Zero;
            OwnerLoans.RemoveAll(loan => loan.Lender == bank.Number);
        }

        /// <summary>In a bankruptcy the bank goes to others at once. So do its loans to the person, who still owes them.</summary>
        public void GiveUp(Bank bank, GameDate today)
        {
            PassOnLoans(bank);
            Money price = bank.Stage == BankStage.Managed ? Money.Zero : QuickPrice(bank);
            _ledger.Transfer(_world.Outside, bank.OwnerAccount, price);
            LeaveOwner(bank, today, price, "You gave up " + bank.Name + (price > Money.Zero ? " and got " + price + "." : "."));
        }

        /// <summary>The bank gets new owners, a family of the game's own. The caller has paid the old one.</summary>
        private void LeaveOwner(Bank bank, GameDate today, Money got, string text)
        {
            PassOnLoans(bank);
            foreach (BankApplication item in Applications.FindAll(item => item.Bank == bank.Number)) Applications.Remove(item);
            Events.Add(new BankEvent(BankEventKind.Gone, bank, text, got, got - bank.Basis));
            bank.Owner = null;
            bank.Family = _settings.People[(int)_rng.NextBelow(_settings.People.Count)];
            bank.Basis = bank.PaidWhileOwing = bank.Asking = Money.Zero;
            bank.Since = today;
            SetManager(bank, 2);
            bank.Appetite = Fix.Ratio(20 + _rng.NextBelow(60), 100);
            bank.Style = BankStyle.Own;
            bank.Control = PlanControl.Manager;
            bank.HasIdea = false;
            bank.TalksFrom = today.AddDays(180);
            bank.Note(today, "The bank has a new owner.");
        }

        /// <summary>What the Central Bank wants for its part of a rescued bank.</summary>
        public Money BuyBackPrice(Bank bank) => ValueOf(bank) * (Fix.One - bank.OwnerPart);

        public BankOutcome BuyBack(Bank bank, out string message)
        {
            if (bank.OwnerPart == Fix.One) return No("All of it is already yours.", out message);
            if (bank.Stage != BankStage.Sound) return No("The Central Bank sells its part once the bank is sound again.", out message);
            Money price = BuyBackPrice(bank), cash = _ledger.Get(bank.OwnerAccount).Balance;
            if (cash < price) return No("You need " + (price - cash) + " more.", out message, BankOutcome.NotEnoughMoney);
            _ledger.Transfer(bank.OwnerAccount, _world.CentralBank, price);
            Events.Add(new BankEvent(BankEventKind.StakeSold, bank, "", price));
            bank.OwnerPart = Fix.One;
            bank.Basis += price;
            return No("You bought back the Central Bank's part for " + price + ". All of " + bank.Name + " is yours again.", out message, BankOutcome.Done);
        }

        private void StepSales(GameDate today)
        {
            if (today.Day == 2) SellStakes(today);
            if (today.Weekday != 3) return;
            foreach (Bank bank in _banks.ToArray())
            {
                if (bank.Owner == null || bank.Asking <= Money.Zero) continue;
                if (bank.Stage == BankStage.Managed || bank.OwnerPart < Fix.One || OwedTo(bank) > Money.Zero)
                {
                    bank.Asking = Money.Zero;
                    continue;
                }
                bool comes = _rng.Chance(Fix.Ratio(25, 100));
                Money offer = Rounded(ValueOf(bank) * Fix.Ratio(84 + _rng.NextBelow(22), 100));
                if (!comes || offer <= Money.Zero) continue;
                if (offer < bank.Asking)
                {
                    Tell(bank, "A buyer offered " + offer + " for " + bank.Name + ". That is below your lowest price of " + bank.Asking + ".", offer);
                    continue;
                }
                _ledger.Transfer(_world.Outside, bank.OwnerAccount, offer);
                LeaveOwner(bank, today, offer, "You sold " + bank.Name + " for " + offer + ".");
            }
        }
    }
}
