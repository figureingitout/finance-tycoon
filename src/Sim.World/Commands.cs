using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Tax;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// A request to change the world. Players, AI and admins all use these. A command never states a role or
    /// says it is allowed: the engine works that out from the actor.
    /// </summary>
    public abstract class Command
    {
        /// <summary>A stable name used in logs, saves and replay files. Never change one after release.</summary>
        public abstract string Kind { get; }

        /// <summary>Lists the command's fields once, for the log's fingerprint and for reading and writing files.</summary>
        public abstract void Sync(StateSync s);

        /// <summary>Returns an empty command of the given kind, or null if this version does not know it.</summary>
        public static Command? Create(string kind)
        {
            switch (kind)
            {
                case "transfer_money": return new TransferMoney(default, default, default);
                case "set_base_rate": return new SetBaseRate(default);
                case "set_rate_policy": return new SetRatePolicy(false);
                case "trigger_macro_shock": return new TriggerMacroShock(default, default);
                case "set_tax_rate": return new SetTaxRate(default, 0, default);
                case "apply_for_job": return new ApplyForJob("");
                case "quit_job": return new QuitJob();
                case "work_shift": return new WorkShift("");
                case "plan_side_work": return new PlanSideWork("", 0);
                case "start_course": return new StartCourse("", 0);
                case "set_study_hours": return new SetStudyHours(0);
                case "drop_course": return new DropCourse();
                case "choose_living": return new ChooseLiving("", "");
                case "set_retirement_share": return new SetRetirementShare(default);
                case "withdraw_retirement": return new WithdrawRetirement(default);
                case "set_accountant": return new SetAccountant(false);
                case "set_tax_saving": return new SetTaxSaving(false);
                case "pay_taxes": return new PayTaxes();
                case "pay_debt": return new PayDebt(0, default);
                case "take_loan": return new TakeLoan("", default, 0);
                case "open_card": return new OpenCard("", default);
                case "set_card": return new SetCard(0, default, false);
                case "take_card_cash": return new TakeCardCash(0, default);
                case "close_card": return new CloseCard(0);
                case "file_bankruptcy": return new FileBankruptcy();
                case "open_brokerage": return new OpenBrokerage(default);
                case "place_order": return new PlaceOrder("", default, default, 0, 0, false);
                case "cancel_order": return new CancelOrder(0);
                case "change_order": return new ChangeOrder(0, 0, 0, false);
                case "roll_future": return new RollFuture("", default);
                case "trade_options": return new TradeOptions("", 0, null, false);
                case "cancel_option_order": return new CancelOptionOrder(0);
                case "use_options": return new UseOptions("", false, 0, default, 0);
                case "move_coins": return new MoveCoins("", CoinMove.ToWallet, 0);
                case "move_brokerage_cash": return new MoveBrokerageCash(default, false);
                case "set_margin": return new SetMargin(false);
                case "watch_market": return new WatchMarket();
                case "buy_goods": return new BuyGoods("", "", 0);
                case "sell_goods": return new SellGoods("", "", 0);
                case "send_goods": return new SendGoods("", "", "", "", 0);
                case "buy_abroad": return new BuyAbroad("", "", "", "", 0);
                case "send_abroad": return new SendAbroad("", "", "", "", 0);
                case "order_materials": return new OrderMaterials(0, "", "", "", 0);
                case "buy_firm": return new BuyFirm(0, default);
                case "set_firm_plan": return new SetFirmPlan(0, FirmPlan.Usual, false);
                case "set_firm_control": return new SetFirmControl(0, default);
                case "answer_firm_idea": return new AnswerFirmIdea(0, false);
                case "set_firm_boss": return new SetFirmBoss(0, 0, 0);
                case "move_firm_money": return new MoveFirmMoney(0, default, false);
                case "borrow_for_firm": return new BorrowForFirm(0, default, false);
                case "repay_firm_loan": return new RepayFirmLoan(0, default);
                case "sign_contract": return new SignContract(0, "", 0, default);
                case "stock_up": return new StockUp(0, "", 0);
                case "open_firm_sites": return new OpenFirmSites(0, 0);
                case "close_firm_site": return new CloseFirmSite(0);
                case "offer_firm": return new OfferFirm(0, default);
                case "sell_firm": return new SellFirm(0);
                case "close_firm": return new CloseFirm(0);
                case "found_firm": return new FoundFirm("", "", "", default, 0);
                case "bid_for_launch": return new BidForLaunch(0, 0, 0);
                case "add_launches": return new AddLaunches("", new List<LaunchEntry>());
                case "make_offer": return new MakeOffer("", 0, default);
                case "withdraw_offer": return new WithdrawOffer("");
                case "set_company_plan": return new SetCompanyPlan("", default, false);
                case "issue_shares": return new IssueShares("", default);
                case "split_shares": return new SplitShares("", 2, false);
                case "go_public": return new GoPublic(0, "", default, 0);
                case "move_firm": return new MoveFirm(0, 0);
                case "rename_firm": return new RenameFirm(0, "");
                case "set_firm_tax": return new SetFirmTax(0, false);
                case "buy_lot": return new BuyLot(0, default, default, 0, false);
                case "bid_at_auction": return new BidAtAuction(0, default);
                case "sell_lot": return new SellLot(0, default);
                case "close_sale": return new CloseSale(0, default);
                case "set_letting": return new SetLetting(0, false, default, default, false);
                case "repair_lot": return new RepairLot(0);
                case "paint_lot": return new PaintLot(0, default);
                case "move_into": return new MoveInto(0);
                case "take_mortgage": return new TakeMortgage(0, default, 0);
                case "use_lot": return new UseLot(0, 0);
                case "upgrade_lot": return new UpgradeLot(0, default, 0);
                case "order_building": return new OrderBuilding(0, 0);
                case "choose_builder": return new ChooseBuilder(0, 0);
                case "rush_job": return new RushJob(0, 0, default);
                case "ask_reserve_for_firm": return new AskReserveForFirm(0, default);
                case "ask_reserve_for_lot": return new AskReserveForLot(0, default);
                case "owner_action": return new OwnerAction(default, null);
                case "set_bond_goal": return new SetBondGoal(default, false);
                case "lend_by_hand": return new LendByHand(default, 0, default, default);
                case "call_loan": return new CallLoan(0);
                case "ask_out": return new AskOut(0);
                case "say_gender": return new SayGender(0, Gender.Unknown);
                case "go_out": return new GoOut("");
                case "stop_dating": return new StopDating();
                case "marry": return new Marry("");
                case "plan_child": return new PlanChild(false, "");
                case "rename_child": return new RenameChild(0, "");
                case "choose_school": return new ChooseSchool(0, "");
                case "choose_college": return new ChooseCollege(0, "");
                case "set_family_hours": return new SetFamilyHours(0);
                case "choose_heir": return new ChooseHeir(0);
                case "continue_as": return new ContinueAs(0);
                case "make_living_trust": return new MakeLivingTrust();
                case "open_trust": return new OpenTrust("", "", default);
                case "give_to_trust": return new GiveToTrust(0, default);
                case "set_trust": return new SetTrust(0, "", false);
                case "take_from_trust": return new TakeFromTrust(0, default);
                case "age_family": return new AgeFamily(default, 0);
                case "move_to_city": return new MoveToCity("");
                case "take_trip": return new TakeTrip("", default, 0);
                case "go_home": return new GoHome();
                case "open_office": return new OpenOffice("", 0);
                case "staff_office": return new StaffOffice("", default, 0);
                case "close_office": return new CloseOffice("");
                case "answer_rival": return new AnswerRival(0, RivalAnswer.None);
                case "race_rivals": return new RaceRivals(false);
                case "give_named": return new GiveNamed("", "", "", "", false);
                case "give_to_cause": return new GiveToCause("", "", default);
                case "pay_pledge": return new PayPledge(0);
                case "buy_thing": return new BuyThing("");
                case "sell_thing": return new SellThing(0);
                case "start_fund": return new StartFund("", default);
                case "move_fund_money": return new MoveFundMoney(default, false);
                case "set_fund_clients": return new SetFundClients(false);
                case "close_fund": return new CloseFund();
                case "start_manager": return new StartManager("");
                case "move_manager_money": return new MoveManagerMoney(default, false);
                case "launch_etf": return new LaunchEtf("", "", default, default, new long[0], null, default);
                case "change_etf": return new ChangeEtf("", default, new long[0], null);
                case "set_etf_fee": return new SetEtfFee("", default);
                case "close_etf": return new CloseEtf("");
                case "sell_manager": return new SellManager();
                case "rest_on_board": return new RestOnBoard(0);
                case "throw_party": return new ThrowParty(0);
                case "give_thing": return new GiveThing(0);
                case "visit_casino": return new VisitCasino("");
                case "leave_casino": return new LeaveCasino();
                case "deal_blackjack": return new DealBlackjack(default);
                case "play_blackjack": return new PlayBlackjack(default);
                case "deal_holdem": return new DealHoldem(default);
                case "play_holdem": return new PlayHoldem(default);
                case "spin_roulette": return new SpinRoulette();
                case "pull_slots": return new PullSlots(default);
                case "set_table_limits": return new SetTableLimits(0, default);
                case "begin_giant": return new BeginGiant("", "", "", 0);
                case "build_giant": return new BuildGiant(0, 0);
                case "pause_giant": return new PauseGiant(0, false);
                case "answer_giant": return new AnswerGiant(0, 0);
                case "run_team": return new RunTeam(0, 0, 0);
                case "rename_giant": return new RenameGiant(0, "");
                case "visit_giant": return new VisitGiant(0, false);
                case "sell_giant": return new SellGiant(0);
                case "buy_animals": return new BuyAnimals(0, "", 0);
                case "sell_animals": return new SellAnimals(0, "", 0);
                case "set_herd": return new SetHerd(0, "", false);
                case "decide": return new Decide(0, 0);
                case "apply_for_bank": return new ApplyForBank("", "", "", default);
                case "apply_to_buy_bank": return new ApplyToBuyBank(0, default);
                case "apply_for_bank_size": return new ApplyForBankSize(0);
                case "withdraw_bank_application": return new WithdrawBankApplication();
                case "set_bank_plan": return new SetBankPlan(0, default, false);
                case "set_bank_style": return new SetBankStyle(0, default);
                case "set_bank_control": return new SetBankControl(0, default);
                case "answer_bank_idea": return new AnswerBankIdea(0, false);
                case "set_bank_boss": return new SetBankBoss(0, 0);
                case "move_bank_money": return new MoveBankMoney(0, default, false);
                case "change_branches": return new ChangeBranches(0, 0);
                case "sell_bank_bonds": return new SellBankBonds(0, default);
                case "borrow_from_bank": return new BorrowFromBank(0, default, 0);
                case "offer_bank": return new OfferBank(0, default);
                case "sell_bank": return new SellBank(0);
                case "rename_bank": return new RenameBank(0, "");
                case "ask_reserve_for_bank": return new AskReserveForBank(0, default);
                case "repay_reserve_for_bank": return new RepayReserveForBank(0, default);
                case "buy_back_bank": return new BuyBackBank(0);
                case "set_bank_rules": return new SetBankRules(default, default, default, default, false);
                case "decide_bank": return new DecideBank(0, default);
                case "decide_bank_application": return new DecideBankApplication(0, false);
                case "set_credit_stop": return new SetCreditStop(default, 0, false);
                case "decide_company": return new DecideCompany("", default);
                case "rename_company": return new RenameCompany("", "", "");
                case "set_launch_approval": return new SetLaunchApproval(false);
                case "decide_launch": return new DecideLaunch(0, false);
                case "set_account_state": return new SetAccountState(default, default);
                case "correct_score": return new CorrectScore(default, 0);
                case "give_money": return new GiveMoney(default, default);
                case "take_back": return new TakeBack(default, default);
                case "start_event": return new StartEvent("", "", false);
                case "stop_makers": return new StopMakers("", "", default, 0);
                case "grant_role": return new GrantRole(default, default);
                case "note_rollback": return new NoteRollback(default, 0, "", "");
                case "bid_for_job": return new BidForJob(0, 0, default);
                case "set_job_margin": return new SetJobMargin(0, default);
                default: return null;
            }
        }
    }

    public sealed class TransferMoney : Command
    {
        public TransferMoney(AccountId from, AccountId to, Money amount)
        {
            From = from;
            To = to;
            Amount = amount;
        }

        public AccountId From { get; private set; }
        public AccountId To { get; private set; }
        public Money Amount { get; private set; }
        public override string Kind => "transfer_money";

        public override void Sync(StateSync s)
        {
            From = new AccountId(s.Value("from", From.Value));
            To = new AccountId(s.Value("to", To.Value));
            Amount = s.Value("cents", Amount);
        }
    }

    /// <summary>Central Bank only. Also switches off the AI rate policy, or it would undo the change.</summary>
    public sealed class SetBaseRate : Command
    {
        public SetBaseRate(Fix rate) { Rate = rate; }
        public Fix Rate { get; private set; }
        public override string Kind => "set_base_rate";
        public override void Sync(StateSync s) => Rate = s.Value("rate", Rate);
    }

    /// <summary>Central Bank only.</summary>
    public sealed class SetRatePolicy : Command
    {
        public SetRatePolicy(bool automatic) { Automatic = automatic; }
        public bool Automatic { get; private set; }
        public override string Kind => "set_rate_policy";
        public override void Sync(StateSync s) => Automatic = s.Value("automatic", Automatic);
    }

    /// <summary>Admin only.</summary>
    public sealed class TriggerMacroShock : Command
    {
        public TriggerMacroShock(MacroShockKind shock, Fix size)
        {
            Shock = shock;
            Size = size;
        }

        public MacroShockKind Shock { get; private set; }
        public Fix Size { get; private set; }
        public override string Kind => "trigger_macro_shock";

        public override void Sync(StateSync s)
        {
            Shock = (MacroShockKind)s.Value("shock", (int)Shock);
            Size = s.Value("size", Size);
        }
    }

    /// <summary>Central Bank and admins only. Applies to everyone.</summary>
    public sealed class SetTaxRate : Command
    {
        public SetTaxRate(TaxRateKind tax, int bracket, Fix rate)
        {
            Tax = tax;
            Bracket = bracket;
            Rate = rate;
        }

        public TaxRateKind Tax { get; private set; }

        /// <summary>Which bracket, counting from 0, for taxes that have brackets.</summary>
        public int Bracket { get; private set; }
        public Fix Rate { get; private set; }
        public override string Kind => "set_tax_rate";

        public override void Sync(StateSync s)
        {
            Tax = (TaxRateKind)s.Value("tax", (int)Tax);
            Bracket = s.Value("bracket", Bracket);
            Rate = s.Value("rate", Rate);
        }
    }

    public sealed class ApplyForJob : Command
    {
        public ApplyForJob(string job) { Job = job; }
        public string Job { get; private set; }
        public override string Kind => "apply_for_job";
        public override void Sync(StateSync s) => Job = s.Value("job", Job);
    }

    public sealed class QuitJob : Command
    {
        public override string Kind => "quit_job";
        public override void Sync(StateSync s) { }
    }

    /// <summary>One tap, one shift, paid at once.</summary>
    public sealed class WorkShift : Command
    {
        public WorkShift(string work) { Work = work; }
        public string Work { get; private set; }
        public override string Kind => "work_shift";
        public override void Sync(StateSync s) => Work = s.Value("work", Work);
    }

    public sealed class PlanSideWork : Command
    {
        public PlanSideWork(string work, int weeklyHours)
        {
            Work = work;
            WeeklyHours = weeklyHours;
        }

        public string Work { get; private set; }
        public int WeeklyHours { get; private set; }
        public override string Kind => "plan_side_work";

        public override void Sync(StateSync s)
        {
            Work = s.Value("work", Work);
            WeeklyHours = s.Value("weekly_hours", WeeklyHours);
        }
    }

    public sealed class StartCourse : Command
    {
        public StartCourse(string course, int weeklyHours)
        {
            Course = course;
            WeeklyHours = weeklyHours;
        }

        public string Course { get; private set; }
        public int WeeklyHours { get; private set; }
        public override string Kind => "start_course";

        public override void Sync(StateSync s)
        {
            Course = s.Value("course", Course);
            WeeklyHours = s.Value("weekly_hours", WeeklyHours);
        }
    }

    public sealed class SetStudyHours : Command
    {
        public SetStudyHours(int weeklyHours) { WeeklyHours = weeklyHours; }
        public int WeeklyHours { get; private set; }
        public override string Kind => "set_study_hours";
        public override void Sync(StateSync s) => WeeklyHours = s.Value("weekly_hours", WeeklyHours);
    }

    public sealed class DropCourse : Command
    {
        public override string Kind => "drop_course";
        public override void Sync(StateSync s) { }
    }

    public sealed class ChooseLiving : Command
    {
        public ChooseLiving(string living, string option)
        {
            Living = living;
            Option = option;
        }

        public string Living { get; private set; }
        public string Option { get; private set; }
        public override string Kind => "choose_living";

        public override void Sync(StateSync s)
        {
            Living = s.Value("living", Living);
            Option = s.Value("option", Option);
        }
    }

    public sealed class SetRetirementShare : Command
    {
        public SetRetirementShare(Fix share) { Share = share; }
        public Fix Share { get; private set; }
        public override string Kind => "set_retirement_share";
        public override void Sync(StateSync s) => Share = s.Value("share", Share);
    }

    public sealed class WithdrawRetirement : Command
    {
        public WithdrawRetirement(Money amount) { Amount = amount; }
        public Money Amount { get; private set; }
        public override string Kind => "withdraw_retirement";
        public override void Sync(StateSync s) => Amount = s.Value("cents", Amount);
    }

    public sealed class SetAccountant : Command
    {
        public SetAccountant(bool hired) { Hired = hired; }
        public bool Hired { get; private set; }
        public override string Kind => "set_accountant";
        public override void Sync(StateSync s) => Hired = s.Value("hired", Hired);
    }

    /// <summary>The one-tap "set aside for taxes" switch.</summary>
    public sealed class SetTaxSaving : Command
    {
        public SetTaxSaving(bool on) { On = on; }
        public bool On { get; private set; }
        public override string Kind => "set_tax_saving";
        public override void Sync(StateSync s) => On = s.Value("on", On);
    }

    public sealed class PayTaxes : Command
    {
        public override string Kind => "pay_taxes";
        public override void Sync(StateSync s) { }
    }

    public sealed class PayDebt : Command
    {
        public PayDebt(int debt, Money amount)
        {
            Debt = debt;
            Amount = amount;
        }

        /// <summary>The number of the loan or card.</summary>
        public int Debt { get; private set; }
        public Money Amount { get; private set; }
        public override string Kind => "pay_debt";

        public override void Sync(StateSync s)
        {
            Debt = s.Value("debt", Debt);
            Amount = s.Value("cents", Amount);
        }
    }

    public sealed class TakeLoan : Command
    {
        public TakeLoan(string loan, Money amount, int months)
        {
            Loan = loan;
            Amount = amount;
            Months = months;
        }

        public string Loan { get; private set; }
        public Money Amount { get; private set; }
        public int Months { get; private set; }
        public override string Kind => "take_loan";

        public override void Sync(StateSync s)
        {
            Loan = s.Value("loan", Loan);
            Amount = s.Value("cents", Amount);
            Months = s.Value("months", Months);
        }
    }

    public sealed class OpenCard : Command
    {
        public OpenCard(string card, Money deposit)
        {
            Card = card;
            Deposit = deposit;
        }

        public string Card { get; private set; }

        /// <summary>For secured cards only.</summary>
        public Money Deposit { get; private set; }
        public override string Kind => "open_card";

        public override void Sync(StateSync s)
        {
            Card = s.Value("card", Card);
            Deposit = s.Value("cents", Deposit);
        }
    }

    /// <summary>Chooses which bills a card pays, and whether it is paid in full each month.</summary>
    public sealed class SetCard : Command
    {
        public SetCard(int card, CardUse use, bool paysInFull)
        {
            Card = card;
            Use = use;
            PaysInFull = paysInFull;
        }

        public int Card { get; private set; }
        public CardUse Use { get; private set; }
        public bool PaysInFull { get; private set; }
        public override string Kind => "set_card";

        public override void Sync(StateSync s)
        {
            Card = s.Value("card", Card);
            Use = (CardUse)s.Value("use", (int)Use);
            PaysInFull = s.Value("pays_in_full", PaysInFull);
        }
    }

    public sealed class TakeCardCash : Command
    {
        public TakeCardCash(int card, Money amount)
        {
            Card = card;
            Amount = amount;
        }

        public int Card { get; private set; }
        public Money Amount { get; private set; }
        public override string Kind => "take_card_cash";

        public override void Sync(StateSync s)
        {
            Card = s.Value("card", Card);
            Amount = s.Value("cents", Amount);
        }
    }

    public sealed class CloseCard : Command
    {
        public CloseCard(int card) { Card = card; }
        public int Card { get; private set; }
        public override string Kind => "close_card";
        public override void Sync(StateSync s) => Card = s.Value("card", Card);
    }

    /// <summary>Sells what the person owns, pays what it can and clears the rest.</summary>
    public sealed class FileBankruptcy : Command
    {
        public override string Kind => "file_bankruptcy";
        public override void Sync(StateSync s) { }
    }

    public sealed class OpenBrokerage : Command
    {
        public OpenBrokerage(Money deposit) { Deposit = deposit; }
        public Money Deposit { get; private set; }
        public override string Kind => "open_brokerage";
        public override void Sync(StateSync s) => Deposit = s.Value("cents", Deposit);
    }

    /// <summary>Buys, sells, sells short or covers a company's shares.</summary>
    public sealed class PlaceOrder : Command
    {
        public PlaceOrder(string company, TradeSide side, TradeType type, long shares, long price, bool lasting, int firm = 0, long exitStop = 0, long exitTarget = 0)
        {
            Firm = firm;
            ExitStop = exitStop;
            ExitTarget = exitTarget;
            Company = company;
            Side = side;
            Type = type;
            Shares = shares;
            Price = price;
            Lasting = lasting;
        }

        /// <summary>The business that pays, or 0 for the player's own account, or <see cref="GameWorld.FundNumber"/> for their hedge fund.</summary>
        public int Firm { get; private set; }
        public string Company { get; private set; }
        public TradeSide Side { get; private set; }
        public TradeType Type { get; private set; }
        public long Shares { get; private set; }

        /// <summary>The limit or stop price in ten-thousandths of a dollar. Zero for market orders.</summary>
        public long Price { get; private set; }

        /// <summary>True to keep it until cancelled. Otherwise it ends at the next close.</summary>
        public bool Lasting { get; private set; }

        /// <summary>Where to get out by itself at a loss and with a profit, or 0. For exit orders, and for orders that open a position.</summary>
        public long ExitStop { get; private set; }
        public long ExitTarget { get; private set; }
        public override string Kind => "place_order";

        public override void Sync(StateSync s)
        {
            Company = s.Value("company", Company);
            Firm = s.Value("firm", Firm);
            Side = (TradeSide)s.Value("side", (int)Side);
            Type = (TradeType)s.Value("type", (int)Type);
            Shares = s.Value("shares", Shares);
            Price = s.Value("price", Price);
            Lasting = s.Value("lasting", Lasting);
            ExitStop = s.Value("exit_stop", ExitStop);
            ExitTarget = s.Value("exit_target", ExitTarget);
        }
    }

    /// <summary>Gives a waiting order another amount, other prices or another end.</summary>
    public sealed class ChangeOrder : Command
    {
        public ChangeOrder(long order, long shares, long price, bool lasting, int firm = 0, long exitStop = 0, long exitTarget = 0)
        {
            Order = order;
            Shares = shares;
            Price = price;
            Lasting = lasting;
            Firm = firm;
            ExitStop = exitStop;
            ExitTarget = exitTarget;
        }

        public long Order { get; private set; }

        /// <summary>How many are still to trade.</summary>
        public long Shares { get; private set; }

        /// <summary>The limit or stop price in ten-thousandths of a dollar. Zero for exit orders.</summary>
        public long Price { get; private set; }

        /// <summary>True to keep it until cancelled. Otherwise it ends at the next close.</summary>
        public bool Lasting { get; private set; }

        /// <summary>The business whose order it is, or 0 for the player's own.</summary>
        public int Firm { get; private set; }
        public long ExitStop { get; private set; }
        public long ExitTarget { get; private set; }
        public override string Kind => "change_order";

        public override void Sync(StateSync s)
        {
            Order = s.Value("order", Order);
            Shares = s.Value("shares", Shares);
            Price = s.Value("price", Price);
            Lasting = s.Value("lasting", Lasting);
            Firm = s.Value("firm", Firm);
            ExitStop = s.Value("exit_stop", ExitStop);
            ExitTarget = s.Value("exit_target", ExitTarget);
        }
    }

    public sealed class CancelOrder : Command
    {
        public CancelOrder(long order, int firm = 0)
        {
            Order = order;
            Firm = firm;
        }

        /// <summary>The business whose order it is, or 0 for the player's own.</summary>
        public int Firm { get; private set; }
        public long Order { get; private set; }
        public override string Kind => "cancel_order";

        public override void Sync(StateSync s)
        {
            Order = s.Value("order", Order);
            Firm = s.Value("firm", Firm);
        }
    }

    public enum RollChoice
    {
        /// <summary>Move the whole position into the next one now.</summary>
        Now = 0,

        /// <summary>Have the broker do it by itself before each last day, or no longer.</summary>
        Always = 1,
        Never = 2,
    }

    /// <summary>Moves a position in a future into the same one with a later last day.</summary>
    public sealed class RollFuture : Command
    {
        public RollFuture(string contract, RollChoice choice)
        {
            Contract = contract;
            Choice = choice;
        }

        public string Contract { get; private set; }
        public RollChoice Choice { get; private set; }
        public override string Kind => "roll_future";

        public override void Sync(StateSync s)
        {
            Contract = s.Value("contract", Contract);
            Choice = (RollChoice)s.Value("choice", (int)Choice);
        }
    }

    /// <summary>Buys or sells one to four kinds of options on one share or fund, at one price for all together.</summary>
    public sealed class TradeOptions : Command
    {
        /// <summary>Each part of the order is this many numbers.</summary>
        public const int NumbersEach = 4;

        /// <param name="limit">The most to pay for one set, or below zero for the least to get. Null for today's price.</param>
        public TradeOptions(string company, long sets, Money? limit, bool lasting)
        {
            Company = company;
            Sets = sets;
            HasLimit = limit != null;
            Limit = limit ?? Money.Zero;
            Lasting = lasting;
        }

        /// <summary>Adds a part to one set: so many contracts, below zero to sell them.</summary>
        public TradeOptions Add(bool call, long strike, GameDate lastDay, long contracts)
        {
            Legs.Add(call ? 1 : 0);
            Legs.Add(strike);
            Legs.Add(lastDay.DayNumber);
            Legs.Add(contracts);
            return this;
        }

        public string Company { get; private set; }

        /// <summary>For each part: 1 for a call or 0 for a put, the strike in ten-thousandths of a dollar, the last day and the contracts.</summary>
        public List<long> Legs { get; } = new List<long>();
        public long Sets { get; private set; }
        public bool HasLimit { get; private set; }
        public Money Limit { get; private set; }

        /// <summary>True to keep it until cancelled. Otherwise it ends at the next close.</summary>
        public bool Lasting { get; private set; }
        public override string Kind => "trade_options";

        public override void Sync(StateSync s)
        {
            Company = s.Value("company", Company);
            s.Packed("legs", Legs);
            Sets = s.Value("sets", Sets);
            HasLimit = s.Value("has_limit", HasLimit);
            Limit = s.Value("limit", Limit);
            Lasting = s.Value("lasting", Lasting);
        }
    }

    public sealed class CancelOptionOrder : Command
    {
        public CancelOptionOrder(long order) { Order = order; }
        public long Order { get; private set; }
        public override string Kind => "cancel_option_order";
        public override void Sync(StateSync s) => Order = s.Value("order", Order);
    }

    /// <summary>Uses options that the player holds, before their last day.</summary>
    public sealed class UseOptions : Command
    {
        public UseOptions(string company, bool call, long strike, GameDate lastDay, long contracts)
        {
            Company = company;
            Call = call;
            Strike = strike;
            LastDay = lastDay;
            Contracts = contracts;
        }

        public string Company { get; private set; }
        public bool Call { get; private set; }
        public long Strike { get; private set; }
        public GameDate LastDay { get; private set; }
        public long Contracts { get; private set; }
        public override string Kind => "use_options";

        public override void Sync(StateSync s)
        {
            Company = s.Value("company", Company);
            Call = s.Value("call", Call);
            Strike = s.Value("strike", Strike);
            LastDay = s.Value("last_day", LastDay);
            Contracts = s.Value("contracts", Contracts);
        }
    }

    /// <summary>Moves money between the player's bank and brokerage accounts.</summary>
    public sealed class MoveBrokerageCash : Command
    {
        public MoveBrokerageCash(Money amount, bool toBroker)
        {
            Amount = amount;
            ToBroker = toBroker;
        }

        public Money Amount { get; private set; }
        public bool ToBroker { get; private set; }
        public override string Kind => "move_brokerage_cash";

        public override void Sync(StateSync s)
        {
            Amount = s.Value("amount", Amount);
            ToBroker = s.Value("to_broker", ToBroker);
        }
    }

    /// <summary>Turns borrowing from the broker on or off.</summary>
    public sealed class SetMargin : Command
    {
        public SetMargin(bool on) { On = on; }
        public bool On { get; private set; }
        public override string Kind => "set_margin";
        public override void Sync(StateSync s) => On = s.Value("on", On);
    }

    /// <summary>
    /// Says what the player looks at closely, by place on the exchange. Those things trade minute by minute until the next
    /// such command. An empty list ends it.
    /// </summary>
    public sealed class WatchMarket : Command
    {
        public WatchMarket(params long[] listings) { Listings.AddRange(listings); }

        public List<long> Listings { get; } = new List<long>();
        public override string Kind => "watch_market";
        public override void Sync(StateSync s) => s.Packed("listings", Listings);
    }

    public enum CommandCode
    {
        Accepted = 0,
        UnknownActor = 1,
        AlreadyHandled = 2,
        NotAllowed = 3,
        NotYourAccount = 4,
        InvalidAmount = 5,
        UnknownAccount = 6,
        NotEnoughMoney = 7,
        OutOfRange = 8,
        UnknownCommand = 9,
        SameAccount = 10,
        NotEnoughTime = 11,

        /// <summary>It makes no sense right now, such as leaving a job you do not have.</summary>
        NotAvailable = 12,
    }

    public readonly struct CommandResult
    {
        public readonly CommandCode Code;

        /// <summary>A plain-language reason, ready to show the player.</summary>
        public readonly string Message;

        /// <summary>Position in the command log, or -1 if the engine ignored a repeat.</summary>
        public readonly long LogIndex;

        public CommandResult(CommandCode code, string message, long logIndex)
        {
            Code = code;
            Message = message;
            LogIndex = logIndex;
        }

        public bool Accepted => Code == CommandCode.Accepted;
    }

    /// <summary>One line of the permanent log. Each entry's chain value covers every entry before it.</summary>
    public readonly struct LoggedCommand
    {
        public readonly long Tick;

        /// <summary>The minute of that hour. It is only above zero for someone who looks closely, because time passes in hours otherwise.</summary>
        public readonly int Minute;
        public readonly ActorId Actor;

        /// <summary>The sender's own counter. It must rise, so a double tap or network retry applies once.</summary>
        public readonly long Number;
        public readonly Command Command;
        public readonly CommandCode Code;
        public readonly ulong Chain;

        public LoggedCommand(long tick, int minute, ActorId actor, long number, Command command, CommandCode code, ulong chain)
        {
            Tick = tick;
            Minute = minute;
            Actor = actor;
            Number = number;
            Command = command;
            Code = code;
            Chain = chain;
        }
    }
}
