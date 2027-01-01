using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// Projects that take years: an island, a space company, a sports team, a new part of a city. Each has steps that are paid
    /// month by month, and the work stands still when the money runs out. Now and then something goes wrong and the owner
    /// decides. How a risk turns out is drawn when the owner takes it, so that loading a save again changes nothing.
    /// </summary>
    public sealed partial class GameWorld
    {
        public const int LongestGiantName = 30;
        private static readonly Fix MonthlyNoise = Fix.Ratio(5, 100), LeastDemand = Fix.Ratio(3, 10), MostDemand = Fix.Ratio(16, 10);
        private static readonly Fix CheapestGoods = Fix.Ratio(7, 10), DearestGoods = Fix.Ratio(18, 10);

        private readonly List<Giant> _giants = new List<Giant>();
        private Rng? _giantRng;
        private int _lastGiant;

        public bool HasGiants => _giantRng != null;
        public IReadOnlyList<Giant> Giants => _giants;
        private GiantsSettings GiantPack => Settings.Giants!;

        private void OpenGiants() => _giantRng = Rng.ForStream(Seed, "giants");

        private void SyncGiants(StateSync s)
        {
            bool open = s.Value("open", HasGiants);
            if (!open)
            {
                // A game saved before there were any. From now on they can be begun.
                if (s.Loading && Settings.Giants != null && !HasGiants) OpenGiants();
                return;
            }
            if (Settings.Giants == null) throw new ArgumentException("This save has giant projects, but these settings have none.");
            _giantRng ??= Rng.ForStream(Seed, "giants");
            s.Group("random", _giantRng.Sync);
            _lastGiant = s.Value("last_number", _lastGiant);
            s.List("all", _giants, Giant.Sync);
            s.List("stadiums", _stadiums, StadiumGround.Sync);
            if (!s.Loading) return;
            foreach (Giant giant in _giants)
            {
                GiantKind? kind = GiantPack.Find(giant.Kind);
                bool known = kind != null && giant.Parts.Count + (giant.IsBuilding ? 1 : 0) <= kind.Steps.Count && Map.FindCity(giant.City) >= 0 && kind.IsTeam == (giant.Team != null)
                    && (giant.Trouble.Length == 0 || kind.FindTrouble(giant.Trouble) != null) && (giant.Risk.Length == 0 || kind.FindTrouble(giant.Risk)?.Answers.Count > giant.RiskAnswer);
                for (int i = 0; known && i < giant.Parts.Count; i++) known = giant.Parts[i].Plan >= 0 && giant.Parts[i].Plan < kind!.Steps[i].Plans.Count;
                if (known && giant.IsBuilding) known = giant.Plan >= 0 && giant.Plan < kind!.Steps[giant.Parts.Count].Plans.Count;
                if (known && giant.Team != null) known = IsKnown(giant.Team);
                if (!known) throw new ArgumentException("This save has a giant project this version of the game does not know.");
                if (!_life.IsPerson(giant.Owner)) throw new ArgumentException("This save has a giant project without its owner.");
            }
            foreach (StadiumGround ground in _stadiums)
            {
                if (ground.Neighborhood < 0 || ground.Neighborhood >= Map.Neighborhoods.Count || Map.IsRange(ground.Neighborhood) || ground.Block < 0 || ground.Block >= LotMaker.Blocks || GiantPack.League.Find(ground.Sport) == null)
                    throw new ArgumentException("This save has a stadium in a place that does not exist.");
            }
        }

        // ---- What they cost and bring ----------------------------------------------------------------------

        public GiantKind KindOf(Giant giant) => GiantPack.Find(giant.Kind)!;
        public Giant? GiantOf(ActorId owner, string kind) => _giants.Find(giant => giant.Owner == owner && giant.Kind == kind);
        public int CityOf(Giant giant) => Map.FindCity(giant.City);

        /// <summary>The step that is being built or comes next, or null if all of them stand.</summary>
        public GiantStep? StepOf(Giant giant) => giant.Parts.Count < KindOf(giant).Steps.Count ? KindOf(giant).Steps[giant.Parts.Count] : null;

        /// <summary>A city at the sea has a neighborhood with a beach.</summary>
        public bool IsAtSea(int city)
        {
            for (int i = 0; i < MapSettings.PerCity; i++) if (Map.Neighborhoods[Map.Cities[city].First + i].Shore >= 0) return true;
            return false;
        }

        /// <summary>How large this step is, after all that was chosen before it.</summary>
        private Fix SizeAt(Giant giant, int step)
        {
            GiantKind kind = KindOf(giant);
            Fix size = giant.Team == null ? Fix.One : SportOf(giant.Team).Size;
            for (int i = 0; i < step && i < giant.Parts.Count; i++) size *= kind.Steps[i].Plans[giant.Parts[i].Plan].Size;
            return size;
        }

        /// <summary>How large the next step would be, or all of it once it is finished.</summary>
        public Fix SizeNow(Giant giant) => SizeAt(giant, giant.Parts.Count);

        /// <summary>What a step costs in normal times at today's prices.</summary>
        public Money UsualPrice(GiantStep step) => AtToday(step.Price);

        /// <summary>What the materials of a step cost today in this part of the country, compared with normal times and the prices of everything else.</summary>
        private Fix MaterialsNow(GiantStep step, int city)
        {
            Fix all = Fix.One;
            if (_goods == null) return all;
            foreach (GiantMaterial item in step.Materials) all += item.Share * (Fix.Clamp(_goods.PriceIndex(item.Good, Map.Cities[city].Region) / _macro.PriceLevel, CheapestGoods, DearestGoods) - Fix.One);
            return all;
        }

        private Money PriceOf(GiantStep step, GiantPlan plan, Fix size, int city) => AtToday(step.Price) * (size * plan.Price) * MaterialsNow(step, city);

        /// <summary>What a whole step would cost at today's prices.</summary>
        public Money PriceOf(Giant giant, GiantPlan plan) => PriceOf(StepOf(giant)!, plan, SizeAt(giant, giant.Parts.Count), CityOf(giant));

        /// <summary>What the first step of a new one would cost in a city.</summary>
        public Money FirstPrice(GiantKind kind, GiantPlan plan, int city, Sport? sport) => PriceOf(kind.Steps[0], plan, sport?.Size ?? Fix.One, city);

        public static int MonthsOf(GiantStep step, GiantPlan plan) => step.Months == 0 ? 0 : Math.Max(1, (int)((Fix.FromInt(step.Months) * plan.Months + Fix.Ratio(1, 2)).Raw / Fix.Scale));

        /// <summary>What a month of work costs now, or zero if nothing is being built.</summary>
        public Money MonthlyPrice(Giant giant)
        {
            if (!giant.IsBuilding) return Money.Zero;
            GiantStep step = StepOf(giant)!;
            GiantPlan plan = step.Plans[giant.Plan];
            return PriceOf(giant, plan) * Fix.Ratio(1, MonthsOf(step, plan));
        }

        /// <summary>Months of work that are left, without trouble.</summary>
        public int MonthsLeft(Giant giant)
        {
            if (!giant.IsBuilding) return 0;
            GiantStep step = StepOf(giant)!;
            int months = MonthsOf(step, step.Plans[giant.Plan]);
            long left = ((Fix.One - giant.Done) * Fix.FromInt(months) + Fix.Ratio(1, 2)).Raw / Fix.Scale;
            return giant.Waits + (int)Math.Max(1, left);
        }

        /// <summary>From 0 when it opens to 1 when everybody knows it.</summary>
        private Fix KnownOf(GiantPart part)
        {
            int months = (Today.Year - part.Opened.Year) * 12 + Today.Month - part.Opened.Month;
            return Fix.Clamp(Fix.Ratio(Math.Max(0, months) + 3, GiantPack.GrowsMonths), Fix.Zero, Fix.One);
        }

        /// <summary>What one finished step takes in over a year as things are now, and what it costs to run.</summary>
        public Money YearlySales(Giant giant, int step)
        {
            GiantStep info = KindOf(giant).Steps[step];
            GiantPart part = giant.Parts[step];
            if (info.Earns <= Money.Zero) return Money.Zero;
            Fix demand = Fix.Clamp(Fix.One + info.Swing * _macro.OutputGap, LeastDemand, MostDemand);
            return AtToday(info.Earns) * (SizeAt(giant, step) * info.Plans[part.Plan].Earns) * (KnownOf(part) * demand);
        }

        public Money YearlyKeep(Giant giant, int step) => AtToday(KindOf(giant).Steps[step].Keep) * SizeAt(giant, step);

        /// <summary>What all of it brings in a year as things are now, after costs and before tax. Below zero if it costs money.</summary>
        public Money YearlyProfit(Giant giant)
        {
            Money total = giant.Team == null ? Money.Zero : TeamProfit(giant);
            for (int i = 0; i < giant.Parts.Count; i++) total += YearlySales(giant, i) - YearlyKeep(giant, i);
            return total;
        }

        public Money WorthOf(Giant giant, int step)
        {
            GiantStep info = KindOf(giant).Steps[step];
            GiantPart part = giant.Parts[step];
            Money worth = AtToday(part.Price) * info.Worth;
            if (info.Growth > Fix.Zero) worth *= FixMath.Exp(info.Growth * Fix.Ratio(Today.DayNumber - part.Opened.DayNumber, 365));
            if (giant.Team != null) worth *= FansMatter(giant.Team);
            return worth;
        }

        /// <summary>What a buyer would pay for all of it, finished or not.</summary>
        public Money WorthOf(Giant giant)
        {
            Money total = giant.IsBuilding ? giant.Paid * GiantPack.Unfinished : Money.Zero;
            for (int i = 0; i < giant.Parts.Count; i++) total += WorthOf(giant, i);
            return total;
        }

        /// <summary>What the owner would get today, after the brokers and lawyers.</summary>
        public Money SalePriceOf(Giant giant) => WorthOf(giant) * (Fix.One - KindOf(giant).SellingFee);

        public Money GiantsWorth(Person person)
        {
            Money total = Money.Zero;
            foreach (Giant giant in _giants) if (giant.Owner == person.Actor) total += WorthOf(giant);
            return total;
        }

        private Money QuickGiantsWorth(Person person)
        {
            Money total = Money.Zero;
            foreach (Giant giant in _giants) if (giant.Owner == person.Actor) total += SalePriceOf(giant);
            return total;
        }

        /// <summary>A house on an own island makes life better. The best part of each project counts.</summary>
        private Fix GiantComfort(Person person)
        {
            int all = 0;
            foreach (Giant giant in _giants)
            {
                if (giant.Owner != person.Actor) continue;
                int best = 0;
                for (int i = 0; i < giant.Parts.Count; i++) best = Math.Max(best, KindOf(giant).Steps[i].Comfort);
                all += best;
            }
            return Fix.FromInt(all);
        }

        // ---- As time passes --------------------------------------------------------------------------------

        private void StepGiants()
        {
            if (_giantRng == null || Hour != 0) return;
            for (int i = 0; i < _giants.Count; i++)
            {
                Giant giant = _giants[i];
                Person owner = _life.PersonOf(giant.Owner);
                if (owner.IsGone) continue;
                if (giant.Team != null && Today.Weekday == 1) PlayWeek(giant, giant.Team);
                if (giant.Trouble.Length > 0 && Today.DayNumber - giant.Since.DayNumber >= GiantPack.AnswerDays) DecideAlone(giant, owner);
                if (Today.Day != 1) continue;
                if (giant.Team != null) TeamMonth(giant, giant.Team);
                if (giant.IsBuilding) Work(giant, owner);
                RunFinished(giant, owner);
            }
        }

        /// <summary>A month of work on the next step, if nothing stops it.</summary>
        private void Work(Giant giant, Person owner)
        {
            if (giant.Risk.Length > 0 && giant.RiskEnds <= Today) EndRisk(giant);
            if (giant.Trouble.Length > 0 || giant.IsPaused) return;
            if (giant.Waits > 0)
            {
                giant.Waits--;
                return;
            }
            GiantStep step = StepOf(giant)!;
            Money cost = MonthlyPrice(giant);
            if (_ledger.Get(owner.Cash).Balance < cost || owner.Credit.Filing)
            {
                if (!giant.IsShort) Tell(owner.Actor, NoticeKind.Urgent, "The work on " + giant.Name + " stands still. This month costs " + cost + ", and there is not enough in your bank account. It goes on by itself when there is.", NoticeTopic.Giants, default, giant.Number);
                giant.IsShort = true;
                return;
            }
            if (giant.IsShort) Tell(owner.Actor, NoticeKind.Info, "The work on " + giant.Name + " goes on.", NoticeTopic.Giants, default, giant.Number);
            giant.IsShort = false;
            PayFor(giant, owner, cost);
            UseMaterials(giant, step, cost);
            giant.Done += Fix.Ratio(1, MonthsOf(step, step.Plans[giant.Plan]));
            Tell(owner.Actor, NoticeKind.Quiet, "A month of work on " + giant.Name + " cost " + cost + ".", NoticeTopic.Giants, -cost, giant.Number);

            // The last month may be a hair short after all the rounding.
            if (giant.Done >= Fix.One - Fix.Ratio(1, 1_000))
            {
                if (giant.Risk.Length > 0) EndRisk(giant);
                if (giant.Done >= Fix.One - Fix.Ratio(1, 1_000)) Finish(giant, owner, step);
                return;
            }
            if (giant.Risk.Length == 0 && _giantRng!.Chance(step.Trouble * step.Plans[giant.Plan].Trouble)) BeginTrouble(giant, owner, step.Id);
        }

        private void PayFor(Giant giant, Person owner, Money cost)
        {
            _ledger.Transfer(owner.Cash, OutsideAccount, cost);
            giant.Paid += cost;
            giant.Spent += cost;
            giant.Basis += cost;
        }

        /// <summary>Steel, concrete and chips come from the same market that everybody else buys on.</summary>
        private void UseMaterials(Giant giant, GiantStep step, Money cost)
        {
            if (_goods == null) return;
            int region = Map.Cities[CityOf(giant)].Region;
            foreach (GiantMaterial item in step.Materials)
            {
                Money price = _goods.PriceOf(item.Good, region);
                if (price > Money.Zero) _goods.Buy(item.Good, region, WideMath.MulDiv((cost * item.Share).Cents, 1_000, price.Cents));
            }
        }

        private void Finish(Giant giant, Person owner, GiantStep step)
        {
            GiantPlan plan = step.Plans[giant.Plan];
            int at = giant.Parts.Count;

            // Money spent to be quicker or safer is not worth anything to a buyer.
            giant.Parts.Add(new GiantPart { Plan = giant.Plan, Opened = Today, Paid = giant.Paid, Price = step.Price * (SizeAt(giant, at) * Fix.Min(plan.Price, plan.Earns)) });
            giant.IsBuilding = giant.IsPaused = false;
            giant.Done = Fix.Zero;
            giant.Paid = Money.Zero;
            giant.Plan = giant.Waits = 0;
            if (step.Fame > 0) owner.Reputation = LifeEngine.Grow(owner.Reputation, Fix.FromInt(step.Fame));
            if (giant.Team != null && at > 0) OpenStadium(giant);
            if (HasFamilies) Refresh(FamilyOf(owner.Actor), owner);
            if (step.Months == 0) return;
            bool last = giant.Parts.Count == KindOf(giant).Steps.Count;
            Tell(owner.Actor, NoticeKind.Info, step.Done.Replace("{name}", giant.Name) + (last ? "" : " The next step is yours to begin, whenever you want."), NoticeTopic.Giants, default, giant.Number);
            AnnounceRich(Actors.NameOf(owner.Actor) + ": " + step.Done.Replace("{name}", giant.Name));
        }

        /// <summary>What finished parts bring in and cost. Profit is income for tax, and losses wait for later profits of the same project.</summary>
        private void RunFinished(Giant giant, Person owner)
        {
            if (giant.Parts.Count == 0) return;
            Money profit = YearlyProfit(giant) * YearTwelfth;
            profit += Money.FromCents(Math.Abs(profit.Cents)) * (_giantRng!.NextNormal() * MonthlyNoise);
            giant.LastProfit = profit;
            giant.Earned += profit;
            if (profit == Money.Zero) return;
            if (profit > Money.Zero)
            {
                _ledger.Transfer(OutsideAccount, owner.Cash, profit);
                Money used = Money.Min(profit, giant.Loss);
                giant.Loss -= used;
                _taxes.FileOf(owner.Actor).Year.PassedProfit += profit - used;
                Tell(owner.Actor, NoticeKind.Quiet, giant.Name + " brought in " + profit + " last month after costs.", NoticeTopic.Giants, profit, giant.Number);
                return;
            }
            giant.Loss -= profit;
            _life.PayBill(owner, giant.Name, -profit, Today, _notices);
            Tell(owner.Actor, NoticeKind.Quiet, giant.Name + " cost " + -profit + " last month.", NoticeTopic.Giants, profit, giant.Number);
        }

        // ---- Trouble ---------------------------------------------------------------------------------------

        /// <param name="step">The step that is being built, or empty for a team that plays.</param>
        private void BeginTrouble(Giant giant, Person owner, string step)
        {
            List<GiantTrouble> fits = KindOf(giant).Troubles.FindAll(item => step.Length == 0 ? item.Steps.Count == 0 : item.Steps.Contains(step));
            if (fits.Count == 0) return;
            GiantTrouble trouble = fits[(int)_giantRng!.NextBelow(fits.Count)];
            giant.Trouble = trouble.Id;
            giant.Since = Today;
            Tell(owner.Actor, NoticeKind.Urgent, giant.Name + ": " + trouble.Title + ". " + (step.Length == 0 ? "What do you do?" : "The work waits for your answer."), NoticeTopic.Giants, default, giant.Number);
        }

        public GiantTrouble? TroubleOf(Giant giant) => giant.Trouble.Length == 0 ? null : KindOf(giant).FindTrouble(giant.Trouble);

        /// <summary>What an answer costs at once, or below zero what it brings.</summary>
        public Money CostOf(Giant giant, GiantAnswer answer) =>
            answer.Cost == Fix.Zero ? Money.Zero : (TroubleOf(giant)!.Steps.Count == 0 ? Payroll(giant.Team!) : PriceOf(giant, StepOf(giant)!.Plans[giant.Plan])) * answer.Cost;

        /// <summary>The last day on which the owner can answer.</summary>
        public GameDate AnswerBy(Giant giant) => giant.Since.AddDays(GiantPack.AnswerDays);

        /// <summary>Somebody has to go on in the end. They take the way that costs nothing.</summary>
        private void DecideAlone(Giant giant, Person owner)
        {
            GiantTrouble trouble = TroubleOf(giant)!;
            int last = trouble.Answers.Count - 1;
            Take(giant, trouble, last);
            Tell(owner.Actor, NoticeKind.Info, giant.Name + ": nobody heard from you, so your people decided. " + trouble.Answers[last].Name + ".", NoticeTopic.Giants, default, giant.Number);
        }

        private void Take(Giant giant, GiantTrouble trouble, int number)
        {
            GiantAnswer answer = trouble.Answers[number];
            giant.Trouble = "";
            giant.Waits += answer.Months;
            if (giant.Team != null && trouble.Steps.Count == 0)
            {
                giant.Team.Strength = Level(giant.Team.Strength + Fix.FromInt(answer.Strength));
                giant.Team.Fans = Level(giant.Team.Fans + Fix.FromInt(answer.Fans));
            }
            if (answer.Risk <= Fix.Zero) return;
            giant.Risk = trouble.Id;
            giant.RiskAnswer = number;
            giant.RiskEnds = Today.AddDays(answer.LaterMonths * 30L);
            giant.RiskIsBad = _giantRng!.Chance(answer.Risk);
        }

        private void EndRisk(Giant giant)
        {
            GiantAnswer answer = KindOf(giant).FindTrouble(giant.Risk)!.Answers[giant.RiskAnswer];
            bool bad = giant.RiskIsBad;
            giant.Risk = "";
            giant.RiskAnswer = 0;
            giant.RiskIsBad = false;
            if (bad) giant.Done = Fix.Max(Fix.Zero, giant.Done - answer.Again);
            Tell(giant.Owner, bad ? NoticeKind.Urgent : NoticeKind.Info, giant.Name + ": " + (bad ? answer.Later : answer.Luck), NoticeTopic.Giants, default, giant.Number);
        }

        // ---- What people can do ----------------------------------------------------------------------------

        private CommandCode ApplyToGiants(Person person, GiantCommand command, out string message)
        {
            if (!HasGiants) return Deny("Nobody builds anything like that in this world.", out message);
            CommandCode code;
            if (command is BeginGiant begin) code = Begin(person, begin, out message);
            else
            {
                Giant? giant = _giants.Find(item => item.Number == command.Number && item.Owner == person.Actor);
                if (giant == null) return Deny("That is not yours.", out message);
                switch (command)
                {
                    case BuildGiant c: code = Build(person, giant, c.Plan, out message); break;
                    case PauseGiant c: code = Pause(giant, c.Pause, out message); break;
                    case AnswerGiant c: code = Answer(person, giant, c.Answer, out message); break;
                    case RunTeam c: code = Run(giant, c, out message); break;
                    case RenameGiant c: code = Rename(giant, c.Name, out message); break;
                    case VisitGiant c: code = Visit(person, giant, c.Party, out message); break;
                    case SellGiant _: code = Sell(person, giant, out message); break;
                    default: return Deny("This version of the game does not know that action.", out message);
                }
            }
            if (HasFamilies) Refresh(FamilyOf(person.Actor), person);
            AnnounceNotices();
            return code;
        }

        private CommandCode Begin(Person person, BeginGiant command, out string message)
        {
            GiantKind? kind = GiantPack.Find(command.Type);
            if (kind == null) return Deny("Nobody can build that.", out message);
            if (person.IsMinor) return Deny("You can do that when you are 18.", out message);
            if (GiantOf(person.Actor, kind.Id) != null) return Deny("You already have " + kind.Noun + ". You can begin another one after you sell it.", out message);
            if (!FitsOnSign(command.Name, out string name, out message)) return CommandCode.OutOfRange;
            int city = Map.FindCity(command.City);
            if (city < 0) return Deny("Choose a city.", out message, CommandCode.OutOfRange);
            if (Map.IsAbroad(city)) return Deny("Giant projects stand in the United States. Choose a city there.", out message, CommandCode.OutOfRange);
            if (kind.NeedsSea && !IsAtSea(city)) return Deny(Map.Cities[city].Name + " is not at the sea. Choose a city with a coast.", out message, CommandCode.OutOfRange);
            var giant = new Giant { Kind = kind.Id, Owner = person.Actor, Name = name, City = command.City, Started = Today };
            if (kind.IsTeam)
            {
                Sport? sport = GiantPack.League.Find(command.Sport);
                if (sport == null) return Deny("Choose a sport.", out message, CommandCode.OutOfRange);
                if (!FreeGround(city, out _, out _)) return Deny("There is no ground left for " + sport.Ground + " in " + Map.Cities[city].Name + ". Choose another city.", out message);
                giant.Team = NewTeam(sport, city, command.Color, command.SecondColor);
            }
            CommandCode code = Build(person, giant, command.Plan, out message);
            if (code != CommandCode.Accepted) return code;
            giant.Number = ++_lastGiant;
            _giants.Add(giant);
            AnnounceRich(Actors.NameOf(person.Actor) + " begins " + kind.Noun + " and calls it " + name + ".");
            return CommandCode.Accepted;
        }

        private CommandCode Build(Person person, Giant giant, int number, out string message)
        {
            GiantStep? step = StepOf(giant);
            if (step == null) return Deny(giant.Name + " is finished. There is nothing left to build.", out message);
            if (giant.IsBuilding) return Deny("That is already being built.", out message);
            if (number < 0 || number >= step.Plans.Count) return Deny("Choose how to do it.", out message, CommandCode.OutOfRange);
            GiantPlan plan = step.Plans[number];
            int months = MonthsOf(step, plan);
            Money price = PriceOf(giant, plan), cost = months == 0 ? price : price * Fix.Ratio(1, months);
            if (_ledger.Get(person.Cash).Balance < cost) return Deny((months == 0 ? "That costs " : "The first month costs ") + cost + ". You have " + _ledger.Get(person.Cash).Balance + " in the bank.", out message, CommandCode.NotEnoughMoney);
            if (giant.Team != null && months > 0 && !BreakGround(giant)) return Deny("There is no ground left in " + Map.Cities[CityOf(giant)].Name + ".", out message);
            giant.IsBuilding = true;
            giant.IsPaused = giant.IsShort = false;
            giant.Plan = number;
            giant.Done = Fix.Zero;
            PayFor(giant, person, cost);
            if (months == 0)
            {
                Finish(giant, person, step);
                message = step.Done.Replace("{name}", giant.Name);
                return CommandCode.Accepted;
            }
            giant.Done = Fix.Ratio(1, months);
            UseMaterials(giant, step, cost);
            message = "The work has begun. " + step.Name + " takes about " + YearsWords(months) + " and costs about " + cost + " a month.";
            return CommandCode.Accepted;
        }

        private static string YearsWords(int months)
        {
            int years = months / 12, rest = months % 12;
            string month = rest + (rest == 1 ? " month" : " months");
            if (years == 0) return month;
            return years + (years == 1 ? " year" : " years") + (rest == 0 ? "" : " and " + month);
        }

        private static CommandCode Pause(Giant giant, bool pause, out string message)
        {
            if (!giant.IsBuilding) return Deny("Nothing is being built there now.", out message);
            if (giant.IsPaused == pause) return Deny(pause ? "The work already stands still." : "The work already goes on.", out message);
            giant.IsPaused = pause;
            giant.IsShort = false;
            message = pause ? "The workers went home. Nothing costs money until you call them back." : "The workers are back. The next month is paid on the 1st.";
            return CommandCode.Accepted;
        }

        private CommandCode Answer(Person person, Giant giant, int number, out string message)
        {
            GiantTrouble? trouble = TroubleOf(giant);
            if (trouble == null) return Deny("There is nothing to decide any more.", out message);
            if (number < 0 || number >= trouble.Answers.Count) return Deny("That is not one of the ways to answer.", out message, CommandCode.OutOfRange);
            GiantAnswer answer = trouble.Answers[number];
            Money cost = CostOf(giant, answer);
            if (cost > Money.Zero && _ledger.Get(person.Cash).Balance < cost) return Deny("That costs " + cost + ". You have " + _ledger.Get(person.Cash).Balance + " in the bank.", out message, CommandCode.NotEnoughMoney);
            if (trouble.Steps.Count > 0 && cost > Money.Zero) PayFor(giant, person, cost);
            else if (cost != Money.Zero) TeamMoney(giant, person, -cost);
            Take(giant, trouble, number);
            message = answer.Risk > Fix.Zero ? "Your people take the risk. You will hear how it turns out." : answer.Months > 0 ? "The work waits for " + YearsWords(answer.Months) + "." : trouble.Steps.Count > 0 ? "The work goes on." : "It is done.";
            return CommandCode.Accepted;
        }

        /// <summary>Money that comes in or goes out once, outside of the monthly accounts.</summary>
        private void TeamMoney(Giant giant, Person owner, Money amount)
        {
            giant.Earned += amount;
            if (amount < Money.Zero)
            {
                _ledger.Transfer(owner.Cash, OutsideAccount, -amount);
                giant.Loss -= amount;
                return;
            }
            _ledger.Transfer(OutsideAccount, owner.Cash, amount);
            Money used = Money.Min(amount, giant.Loss);
            giant.Loss -= used;
            _taxes.FileOf(owner.Actor).Year.PassedProfit += amount - used;
        }

        private static bool FitsOnSign(string typed, out string name, out string message)
        {
            name = (typed ?? "").Trim();
            message = name.Length < 2 || name.Length > LongestGiantName ? "The name can have from 2 to " + LongestGiantName + " letters." : "";
            foreach (char letter in name) if (letter < ' ') message = "The name has a letter that cannot be used.";
            return message.Length == 0;
        }

        private CommandCode Rename(Giant giant, string typed, out string message)
        {
            if (!FitsOnSign(typed, out string name, out message)) return CommandCode.OutOfRange;
            giant.Name = name;
            if (_stadiums.Find(ground => ground.Giant == giant.Number) is StadiumGround stadium) stadium.Name = name;
            message = "From now on it is called " + name + ".";
            return CommandCode.Accepted;
        }

        /// <summary>The finished part that is best for a week off, or for a party.</summary>
        public GiantStep? PlaceFor(Giant giant, bool party)
        {
            GiantStep? best = null;
            for (int i = 0; i < giant.Parts.Count; i++)
            {
                GiantStep step = KindOf(giant).Steps[i];
                if (party ? step.PartyFame > (best?.PartyFame ?? 0) : step.Rest > (best?.Rest ?? 0)) best = step;
            }
            return best;
        }

        public Money PartyCost(GiantStep step) => AtToday(step.Party);

        private CommandCode Visit(Person person, Giant giant, bool party, out string message)
        {
            GiantStep? place = PlaceFor(giant, party);
            if (place == null) return Deny(party ? "There is no place for a party yet." : "Nobody can spend a week there yet.", out message);
            return party ? Invite(person, place.Party, place.PartyFame, "on " + giant.Name, out message) : Rest(person, place.Rest, "on " + giant.Name, out message);
        }

        private CommandCode Sell(Person person, Giant giant, out string message)
        {
            Money gets = SalePriceOf(giant);
            LetGo(person, giant, gets);
            message = "You sold " + giant.Name + " for " + gets + ".";
            AnnounceRich(Actors.NameOf(person.Actor) + " sells " + giant.Name + " for " + gets.Said + ".");
            return CommandCode.Accepted;
        }

        private void LetGo(Person person, Giant giant, Money gets)
        {
            _ledger.Transfer(OutsideAccount, person.Cash, gets);
            Money gain = gets - giant.Basis - giant.Loss;
            if (gain > Money.Zero)
            {
                Tax.TaxYear year = _taxes.FileOf(person.Actor).Year;
                if (Today.DayNumber - giant.Started.DayNumber > DaysForLongGain) year.LongGains += gain;
                else year.ShortGains += gain;
            }
            LeaveGround(giant);
            _giants.Remove(giant);
        }

        private void GiveUpGiants(Person person)
        {
            for (int i = _giants.Count - 1; i >= 0; i--) if (_giants[i].Owner == person.Actor) LetGo(person, _giants[i], SalePriceOf(_giants[i]));
        }
    }
}
