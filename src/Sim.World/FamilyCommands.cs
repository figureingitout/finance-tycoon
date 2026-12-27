using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>Anything a person decides for their family.</summary>
    public abstract class FamilyCommand : Command
    {
        /// <summary>True if it can cost money or move it.</summary>
        public virtual bool MovesMoney => false;
        public override void Sync(StateSync s) { }
    }

    /// <summary>Asks somebody the person has met to go out with them.</summary>
    public sealed class AskOut : FamilyCommand
    {
        public AskOut(int number) { Number = number; }
        public int Number { get; private set; }
        public override string Kind => "ask_out";
        public override void Sync(StateSync s) => Number = s.Value("number", Number);
    }

    /// <summary>Says if the player, or a child, is a man or a woman, in a game saved before that was known.</summary>
    public sealed class SayGender : FamilyCommand
    {
        /// <param name="number">The child, or 0 for the player.</param>
        public SayGender(int number, Gender gender)
        {
            Number = number;
            Gender = gender;
        }

        public int Number { get; private set; }
        public Gender Gender { get; private set; }
        public override string Kind => "say_gender";

        public override void Sync(StateSync s)
        {
            Number = s.Value("number", Number);
            Gender = (Gender)s.Value("gender", (int)Gender);
        }
    }

    /// <summary>Spends time with the family. Once a week.</summary>
    public sealed class GoOut : FamilyCommand
    {
        public GoOut(string outing) { Outing = outing; }
        public string Outing { get; private set; }
        public override bool MovesMoney => true;
        public override string Kind => "go_out";
        public override void Sync(StateSync s) => Outing = s.Value("outing", Outing);
    }

    /// <summary>Ends things with somebody they date. A marriage cannot be ended.</summary>
    public sealed class StopDating : FamilyCommand
    {
        public override string Kind => "stop_dating";
    }

    /// <summary>Marries whoever they date.</summary>
    public sealed class Marry : FamilyCommand
    {
        public Marry(string wedding) { Wedding = wedding; }
        public string Wedding { get; private set; }
        public override bool MovesMoney => true;
        public override string Kind => "marry";
        public override void Sync(StateSync s) => Wedding = s.Value("wedding", Wedding);
    }

    /// <summary>A baby, or adoption.</summary>
    public sealed class PlanChild : FamilyCommand
    {
        /// <param name="girlName">Left out if the first name is meant for either.</param>
        public PlanChild(bool adopt, string boyName, string? girlName = null)
        {
            Adopt = adopt;
            BoyName = boyName;
            GirlName = girlName ?? boyName;
        }

        public bool Adopt { get; private set; }
        public string BoyName { get; private set; }
        public string GirlName { get; private set; }
        public override bool MovesMoney => true;
        public override string Kind => "plan_child";

        public override void Sync(StateSync s)
        {
            Adopt = s.Value("adopt", Adopt);
            BoyName = s.Value("boy_name", BoyName);
            GirlName = s.Value("girl_name", GirlName);
        }
    }

    /// <summary>Gives a child under 18 another first name.</summary>
    public sealed class RenameChild : FamilyCommand
    {
        public RenameChild(int number, string name)
        {
            Number = number;
            Name = name;
        }

        public int Number { get; private set; }
        public string Name { get; private set; }
        public override string Kind => "rename_child";

        public override void Sync(StateSync s)
        {
            Number = s.Value("number", Number);
            Name = s.Value("name", Name);
        }
    }

    /// <summary>Chooses the school of a child.</summary>
    public sealed class ChooseSchool : FamilyCommand
    {
        public ChooseSchool(int number, string school)
        {
            Number = number;
            School = school;
        }

        public int Number { get; private set; }
        public string School { get; private set; }
        public override string Kind => "choose_school";

        public override void Sync(StateSync s)
        {
            Number = s.Value("number", Number);
            School = s.Value("school", School);
        }
    }

    /// <summary>Chooses what comes after school. It can change until the studies are over.</summary>
    public sealed class ChooseCollege : FamilyCommand
    {
        public ChooseCollege(int number, string college)
        {
            Number = number;
            College = college;
        }

        public int Number { get; private set; }
        public string College { get; private set; }
        public override string Kind => "choose_college";

        public override void Sync(StateSync s)
        {
            Number = s.Value("number", Number);
            College = s.Value("college", College);
        }
    }

    /// <summary>Keeps hours free for the family every week.</summary>
    public sealed class SetFamilyHours : FamilyCommand
    {
        public SetFamilyHours(int weeklyHours) { WeeklyHours = weeklyHours; }
        public int WeeklyHours { get; private set; }
        public override string Kind => "set_family_hours";
        public override void Sync(StateSync s) => WeeklyHours = s.Value("weekly_hours", WeeklyHours);
    }

    /// <summary>Names the child who takes over if nobody chooses in time.</summary>
    public sealed class ChooseHeir : FamilyCommand
    {
        public ChooseHeir(int number) { Number = number; }
        public int Number { get; private set; }
        public override string Kind => "choose_heir";
        public override void Sync(StateSync s) => Number = s.Value("number", Number);
    }

    /// <summary>After a death: the child who carries on.</summary>
    public sealed class ContinueAs : FamilyCommand
    {
        public ContinueAs(int number) { Number = number; }
        public int Number { get; private set; }
        public override string Kind => "continue_as";
        public override void Sync(StateSync s) => Number = s.Value("number", Number);
    }

    /// <summary>Sets up a living trust, which saves the court costs of an estate.</summary>
    public sealed class MakeLivingTrust : FamilyCommand
    {
        public override bool MovesMoney => true;
        public override string Kind => "make_living_trust";
    }

    /// <summary>Sets up a family trust and gives it its first money.</summary>
    public sealed class OpenTrust : FamilyCommand
    {
        public OpenTrust(string name, string plan, Money amount)
        {
            Name = name;
            Plan = plan;
            Amount = amount;
        }

        public string Name { get; private set; }
        public string Plan { get; private set; }
        public Money Amount { get; private set; }
        public override bool MovesMoney => true;
        public override string Kind => "open_trust";

        public override void Sync(StateSync s)
        {
            Name = s.Value("name", Name);
            Plan = s.Value("plan", Plan);
            Amount = s.Value("amount", Amount);
        }
    }

    /// <summary>Gives money to a family trust, for good.</summary>
    public sealed class GiveToTrust : FamilyCommand
    {
        public GiveToTrust(int trust, Money amount)
        {
            Trust = trust;
            Amount = amount;
        }

        public int Trust { get; private set; }
        public Money Amount { get; private set; }
        public override bool MovesMoney => true;
        public override string Kind => "give_to_trust";

        public override void Sync(StateSync s)
        {
            Trust = s.Value("trust", Trust);
            Amount = s.Value("amount", Amount);
        }
    }

    /// <summary>Changes how a trust invests, and whether it pays what the children cost.</summary>
    public sealed class SetTrust : FamilyCommand
    {
        public SetTrust(int trust, string plan, bool paysForChildren)
        {
            Trust = trust;
            Plan = plan;
            PaysForChildren = paysForChildren;
        }

        public int Trust { get; private set; }
        public string Plan { get; private set; }
        public bool PaysForChildren { get; private set; }
        public override string Kind => "set_trust";

        public override void Sync(StateSync s)
        {
            Trust = s.Value("trust", Trust);
            Plan = s.Value("plan", Plan);
            PaysForChildren = s.Value("pays_for_children", PaysForChildren);
        }
    }

    /// <summary>Takes money out of a trust that an earlier generation set up.</summary>
    public sealed class TakeFromTrust : FamilyCommand
    {
        public TakeFromTrust(int trust, Money amount)
        {
            Trust = trust;
            Amount = amount;
        }

        public int Trust { get; private set; }
        public Money Amount { get; private set; }
        public override bool MovesMoney => true;
        public override string Kind => "take_from_trust";

        public override void Sync(StateSync s)
        {
            Trust = s.Value("trust", Trust);
            Amount = s.Value("amount", Amount);
        }
    }

    /// <summary>For trying things out: lets years pass for one person and everybody in their family, without the rest of the world.</summary>
    public sealed class AgeFamily : OwnerCommand
    {
        public AgeFamily(ActorId person, int years)
        {
            Person = person;
            Years = years;
        }

        public ActorId Person { get; private set; }
        public int Years { get; private set; }
        public override string Kind => "age_family";

        public override void Sync(StateSync s)
        {
            Person = new ActorId(s.Value("person", Person.Value));
            Years = s.Value("years", Years);
        }
    }
}
