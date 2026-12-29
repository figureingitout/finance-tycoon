using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    public enum GameMode
    {
        /// <summary>Ends after a chosen number of years. The score is net worth and rich-list rank.</summary>
        TimeBased = 1,

        /// <summary>Won by reaching a net worth, or first place on the rich list.</summary>
        WealthTarget = 2,

        /// <summary>Never ends. Starting cash, events and difficulty can be changed.</summary>
        Sandbox = 3,
    }

    public enum Difficulty
    {
        Easy = 1,
        Normal = 2,
        Hard = 3,
    }

    /// <summary>Unknown is only for people in games saved before the game kept this.</summary>
    public enum Gender
    {
        Unknown = 0,
        Man = 1,
        Woman = 2,
    }

    /// <summary>
    /// The choices made when a run begins. They are saved with the run and never change.
    /// </summary>
    public sealed class RunRules
    {
        public const int LongestName = 24;

        public GameMode Mode = GameMode.Sandbox;

        /// <summary>For time-based runs.</summary>
        public int Years;

        /// <summary>For wealth-target runs. Zero means the goal is first place on the rich list.</summary>
        public Money Target;

        /// <summary>For wealth-target runs: how long the goal must be held. Zero means reaching it is enough.</summary>
        public int HoldDays;

        public string PlayerName = "Player";

        /// <summary>Men date and marry women, and women men.</summary>
        public Gender Gender = Gender.Man;

        /// <summary>Which background from the era pack. Empty means the first.</summary>
        public string Start = "";

        /// <summary>The city the player begins in. Empty means the map's ordinary city.</summary>
        public string City = "";

        /// <summary>Sandbox only: replaces the background's cash. Below zero means no change.</summary>
        public Money StartingCash = Money.FromCents(-1);

        /// <summary>Sandbox only: false turns off life events and layoffs.</summary>
        public bool Surprises = true;

        /// <summary>Sandbox only: false turns off recessions, booms and everything else that happens to the whole world.</summary>
        public bool WorldEvents = true;

        /// <summary>Sandbox only: how kind everyday life is. Markets are the same at every level.</summary>
        public Difficulty Difficulty = Difficulty.Normal;

        /// <summary>
        /// Any mode: true if people grow old and die, and a child can carry on. The start screen turns it on. Runs from before
        /// there were families have it off.
        /// </summary>
        public bool Aging;

        public static RunRules TimeBased(int years) => new RunRules { Mode = GameMode.TimeBased, Years = years };
        public static RunRules WealthTarget(Money target, int holdDays = 0) => new RunRules { Mode = GameMode.WealthTarget, Target = target, HoldDays = holdDays };

        /// <summary>Returns what is wrong with these choices, or null if they are fine.</summary>
        public string? Problem()
        {
            if (Gender < Gender.Unknown || Gender > Gender.Woman) return "Choose man or woman.";
            if (PlayerName.Trim().Length == 0 || PlayerName.Length > LongestName) return "Choose a name of 1 to " + LongestName + " letters.";
            switch (Mode)
            {
                case GameMode.TimeBased:
                    if (Years < 1 || Years > 100) return "Choose from 1 to 100 years.";
                    break;
                case GameMode.WealthTarget:
                    if (Target < Money.Zero) return "The goal must be above $0.00.";
                    if (HoldDays < 0 || HoldDays > 3_650) return "The goal can be held for up to 10 years.";
                    break;
                case GameMode.Sandbox:
                    if (StartingCash > Money.FromUnits(1_000_000_000_000)) return "Starting cash can be at most $1 trillion.";
                    return null;
                default:
                    return "Choose a game mode.";
            }
            if (StartingCash >= Money.Zero || !Surprises || !WorldEvents || Difficulty != Difficulty.Normal)
                return "Starting cash, events and difficulty can only be changed in sandbox.";
            return null;
        }

        public RunRules Copy() => (RunRules)MemberwiseClone();

        public void Sync(StateSync s)
        {
            Mode = (GameMode)s.Value("mode", (int)Mode);
            Years = s.Value("years", Years);
            Target = s.Value("target", Target);
            HoldDays = s.Value("hold_days", HoldDays);
            PlayerName = s.Value("player_name", PlayerName);
            Gender = (Gender)s.Value("gender", (int)Gender);
            Start = s.Value("start", Start);
            City = s.Value("city", City);
            StartingCash = s.Value("starting_cash", StartingCash);
            Surprises = s.Value("surprises", Surprises);
            WorldEvents = s.Value("world_events", WorldEvents);
            Aging = s.Value("aging", Aging);
            Difficulty = (Difficulty)s.Value("difficulty", (int)Difficulty);
        }
    }
}
