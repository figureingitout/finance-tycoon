using System;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>A simple computer player who wants a family, used to check whole lifetimes. It decides once a week, next to a <see cref="LifePlayer"/>.</summary>
    public sealed class FamilyPlayer
    {
        private readonly GameWorld _world;
        private readonly int _children;
        private readonly bool _trusts;

        /// <param name="children">How many children it would like.</param>
        /// <param name="trusts">True to use a living trust and family trusts.</param>
        public FamilyPlayer(GameWorld world, int children, bool trusts = false)
        {
            _world = world;
            _children = children;
            _trusts = trusts;
        }

        /// <summary>Call after each tick.</summary>
        public void Act()
        {
            Person me = _world.PlayerPerson;
            if (_world.Hour != 13 || _world.Today.Weekday != 3 || me.IsGone || me.IsMinor) return;
            Family family = _world.FamilyOf(_world.Player);
            FamilySettings rules = _world.Settings.Family!;
            Money cash = _world.GetAccount(me.Cash).Balance, month = _world.Life.MonthlySpending(me);
            Relative? partner = family.Partner;
            int needed = Math.Min(_world.HoursNeeded(family), me.FamilyHours + _world.Life.FreeHours(me));
            if (needed != me.FamilyHours) Submit(new SetFamilyHours(needed));
            if (partner == null)
            {
                if (_world.Life.FreeHours(me) >= 5 && family.Candidates.Count > 0) Submit(new AskOut(family.Candidates[0].Number));
            }
            else
            {
                if (cash > month && _world.Today >= _world.NextOuting(family)) Submit(new GoOut(rules.Outings[cash > month * Fix.FromInt(5) ? 1 : 0].Id));
                if (cash > month && _world.WhyNotMarry(family).Length == 0) Submit(new Marry(rules.Weddings[cash > month * Fix.FromInt(8) ? 1 : 0].Id));
            }
            int children = family.Children().Count;
            if (children < _children && cash > month * Fix.FromInt(2) && !family.IsExpecting)
            {
                bool adopt = _world.WhyNoChild(family, me, false).Length > 0;
                if (!adopt || me.AgeOn(_world.Today) > 45) Submit(new PlanChild(adopt, ""));
            }
            foreach (Relative child in family.Children())
            {
                int age = child.AgeOn(_world.Today);
                if (age == 17 && child.College != "state" && cash > month * Fix.FromInt(10)) Submit(new ChooseCollege(child.Number, "state"));
            }
            if (!_trusts || _world.Today.Day > 7) return;
            if (!family.HasLivingTrust && me.AgeOn(_world.Today) >= 50 && cash > month * Fix.FromInt(6)) Submit(new MakeLivingTrust());
            Money spare = cash - month * Fix.FromInt(12);
            foreach (Trust old in family.Trusts)
            {
                if (GameWorld.MayTake(family, old) && spare < Money.Zero && old.Promised == Money.Zero && _world.TrustWorth(old) > month * Fix.FromInt(12)) Submit(new TakeFromTrust(old.Number, month * Fix.FromInt(6)));
            }
            Money gift = Money.Min(spare, _world.AllowanceLeft(family));
            if (gift < Money.FromUnits(5_000)) return;
            Trust? mine = family.Trusts.Find(item => item.Generation == family.Generation);
            if (mine == null) Submit(new OpenTrust("Trust " + family.Generation, "shares", gift));
            else Submit(new GiveToTrust(mine.Number, gift));
        }

        private void Submit(Command command) => _world.Submit(_world.Player, _world.Actors.LastNumber(_world.Player) + 1, command);
    }
}
