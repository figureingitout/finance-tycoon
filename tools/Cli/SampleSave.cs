using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Cli
{
    /// <summary>
    /// Plays the life behind the sample saves in tests/Tycoon.Tests/golden/saves. Each released save format keeps
    /// its file for good, so run this once per format and never overwrite an older one.
    /// </summary>
    internal static class SampleSave
    {
        public static byte[] Make(EraPack pack)
        {
            for (ulong seed = 1; ; seed++)
            {
                LocalGameService game = Play(pack, seed);
                GameWorld world = game.World;
                if (world.PlayerPerson.Job == "office_clerk" && world.PlayerBroker?.Lots.Count >= 4 && world.PlayerBroker.Orders.Count > 0 && world.PlayerPerson.Credit.Accounts.Count >= 3
                    && world.Broker.SharesOf(world.PlayerBroker, world.Assets.Find("gold_fund")) > 0 && world.Broker.SharesOf(world.PlayerBroker, world.Assets.Find("peach_bond")) > 0
                    && FirmOf(world) is Firm firm && firm.Contracts.Count > 0 && firm.Debt > Money.Zero && firm.Reports.Count > 4) return Pack(pack, game);
            }
        }

        private static LocalGameService Play(EraPack pack, ulong seed)
        {
            var game = new LocalGameService(seed, pack, new RunRules { Start = "graduate", PlayerName = "Riley" });
            GameWorld world = game.World;
            GameDate end = GameDate.Of(2029, 1, 1);
            while (world.Today < end)
            {
                game.Step();
                Act(world);
                if (world.Hour == 12 && world.Today.Day == 5) game.NoteNewestOrderAsync(TradeReason.TryingItOut, "Sample note").AsTask().Wait();
            }
            return game;
        }

        private static byte[] Pack(EraPack pack, LocalGameService game)
        {
            GameWorld world = game.World;
            var header = new SaveHeader
            {
                RunId = "sample", PlayerName = "Riley", Mode = world.Rules.Mode, EraId = pack.Id, EraName = pack.Name, Seed = world.Seed,
                GameDate = world.Today, NetWorth = world.NetWorthOf(world.PlayerPerson), PlayMilliseconds = 7_200_000,
            };
            header.Devices["phone"] = 1;
            return SaveFile.Create(header, world, game.Record, true).ToBytes();
        }

        // Touches every part of a life, so that the save has something in every field.
        private static void Act(GameWorld world)
        {
            if (world.Hour != 12 || world.Today.Day != 5) return;
            if (world.PlayerPerson.Job != "office_clerk" && world.PlayerPerson.Applications.Count == 0) Do(world, new ApplyForJob("office_clerk"));
            Do(world, new WorkShift("delivery"));
            Do(world, new PlanSideWork("delivery", 8));
            Do(world, new SetRetirementShare(Fix.Ratio(5, 100)));
            Do(world, new SetTaxSaving(true));
            Do(world, new OpenBrokerage(Money.FromUnits(1_000)));
            Do(world, new StartCourse("money_basics", 4));
            Do(world, new MoveBrokerageCash(Money.FromUnits(100), true));
            Do(world, new SetMargin(true));
            Do(world, new OpenCard("secured_card", Money.FromUnits(300)));
            Do(world, new TakeLoan("starter_loan", Money.FromUnits(500), 12));
            if (world.Today.Year == 2027 && world.Today.Month == 6)
                world.Submit(world.CentralBank, world.Actors.LastNumber(world.CentralBank) + 1, new TransferMoney(world.MoneyIssuer, world.PlayerCash, Money.FromUnits(400_000)));
            RunFirm(world);
            Do(world, new PlaceOrder("gold_fund", TradeSide.Buy, TradeType.Market, 1, 0, false));
            Do(world, new PlaceOrder("peach_bond", TradeSide.Buy, TradeType.Market, 1, 0, false));
            Do(world, new PlaceOrder(Company(world, 5), TradeSide.Buy, TradeType.Market, 1, 0, false));
            Do(world, new PlaceOrder(Company(world, 6), TradeSide.Short, TradeType.Market, 1, 0, false));
            Do(world, new PlaceOrder(Company(world, 7), TradeSide.Buy, TradeType.Limit, 1, 10_000, true));
        }

        private static Firm? FirmOf(GameWorld world)
        {
            foreach (Firm firm in world.Firms.Firms) if (firm.Owner == world.Player) return firm;
            return null;
        }

        private static void RunFirm(GameWorld world)
        {
            Firm? mine = FirmOf(world);
            if (mine == null)
            {
                foreach (Firm firm in world.Firms.Firms)
                {
                    if (!firm.IsForSale || firm.Sites > 3 || firm.LastYear(q => q.OperatingProfit) < firm.Asking * Fix.Ratio(1, 5) || firm.Asking > world.GetAccount(world.PlayerCash).Balance * Fix.Ratio(8, 10)) continue;
                    Do(world, new BuyFirm(firm.Number, firm.Asking));
                    return;
                }
                return;
            }
            if (mine.Contracts.Count == 0 && mine.Kind.Inputs.Count > 0) Do(world, new SignContract(mine.Number, world.Goods.Settings.Goods[mine.Kind.Inputs[0].Good].Id, 24, Fix.Ratio(1, 2)));
            if (mine.Debt == Money.Zero) Do(world, new BorrowForFirm(mine.Number, Money.FromUnits(10_000), true));
            Do(world, new SetFirmPlan(mine.Number, mine.NextPlan, true));
        }

        private static string Company(GameWorld world, int index) => world.Companies.Companies[index].Settings.Id;

        private static void Do(GameWorld world, Command command) =>
            world.Submit(world.Player, world.Actors.LastNumber(world.Player) + 1, command);
    }
}
