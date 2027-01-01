using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>Something a person does with a giant project.</summary>
    public abstract class GiantCommand : Command
    {
        protected GiantCommand(int number) { Number = number; }

        /// <summary>Which project it is, or 0 for a new one.</summary>
        public int Number { get; private set; }
        public override void Sync(StateSync s) => Number = s.Value("number", Number);
    }

    /// <summary>Starts a project with its first step.</summary>
    public sealed class BeginGiant : GiantCommand
    {
        public BeginGiant(string type, string name, string city, int plan, string sport = "", int color = 0, int secondColor = 0) : base(0)
        {
            Type = type;
            Name = name;
            City = city;
            Plan = plan;
            Sport = sport;
            Color = color;
            SecondColor = secondColor;
        }

        public string Type { get; private set; }
        public string Name { get; private set; }
        public string City { get; private set; }
        public int Plan { get; private set; }
        public string Sport { get; private set; }
        public int Color { get; private set; }
        public int SecondColor { get; private set; }
        public override string Kind => "begin_giant";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Type = s.Value("type", Type);
            Name = s.Value("name", Name);
            City = s.Value("city", City);
            Plan = s.Value("plan", Plan);
            Sport = s.Value("sport", Sport);
            Color = s.Value("color", Color);
            SecondColor = s.Value("second_color", SecondColor);
        }
    }

    /// <summary>Starts the next step.</summary>
    public sealed class BuildGiant : GiantCommand
    {
        public BuildGiant(int number, int plan) : base(number) { Plan = plan; }
        public int Plan { get; private set; }
        public override string Kind => "build_giant";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Plan = s.Value("plan", Plan);
        }
    }

    /// <summary>Sends the workers home, or calls them back.</summary>
    public sealed class PauseGiant : GiantCommand
    {
        public PauseGiant(int number, bool pause) : base(number) { Pause = pause; }
        public bool Pause { get; private set; }
        public override string Kind => "pause_giant";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Pause = s.Value("pause", Pause);
        }
    }

    /// <summary>Decides what to do about trouble.</summary>
    public sealed class AnswerGiant : GiantCommand
    {
        public AnswerGiant(int number, int answer) : base(number) { Answer = answer; }
        public int Answer { get; private set; }
        public override string Kind => "answer_giant";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Answer = s.Value("answer", Answer);
        }
    }

    /// <summary>Sets what a team spends on players and asks for tickets.</summary>
    public sealed class RunTeam : GiantCommand
    {
        public RunTeam(int number, int pay, int tickets) : base(number)
        {
            Pay = pay;
            Tickets = tickets;
        }

        public int Pay { get; private set; }
        public int Tickets { get; private set; }
        public override string Kind => "run_team";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Pay = s.Value("pay", Pay);
            Tickets = s.Value("tickets", Tickets);
        }
    }

    public sealed class RenameGiant : GiantCommand
    {
        public RenameGiant(int number, string name) : base(number) { Name = name; }
        public string Name { get; private set; }
        public override string Kind => "rename_giant";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Name = s.Value("name", Name);
        }
    }

    /// <summary>A week off there, or a party.</summary>
    public sealed class VisitGiant : GiantCommand
    {
        public VisitGiant(int number, bool party) : base(number) { Party = party; }
        public bool Party { get; private set; }
        public override string Kind => "visit_giant";

        public override void Sync(StateSync s)
        {
            base.Sync(s);
            Party = s.Value("party", Party);
        }
    }

    /// <summary>Sells all of it, finished or not.</summary>
    public sealed class SellGiant : GiantCommand
    {
        public SellGiant(int number) : base(number) { }
        public override string Kind => "sell_giant";
    }
}
