using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Partner, children, what they would get, trusts, and the goodbye.</summary>
    internal sealed class FamilyScreens
    {
        private readonly ScreenKit _kit;

        // What is typed on the page that is open now.
        private string _about = "", _name = "", _girl = "", _amount = "", _plan = "";

        public FamilyScreens(ScreenKit kit) { _kit = kit; }

        public void Reset() => _about = "";

        private void Begin(string about, string name = "", string amount = "", string plan = "")
        {
            if (_about == about) return;
            _about = about;
            _name = name;
            _girl = "";
            _amount = amount;
            _plan = plan;
        }

        /// <summary>One line for the profile.</summary>
        public static string Summary(FamilyView family)
        {
            var parts = new List<string>();
            if (family.Partner != null) parts.Add((family.Partner.Tie == FamilyTie.Married ? "Married to " : "Dating ") + family.Partner.Name);
            if (family.Children.Count > 0) parts.Add(Children(family.Children.Count));
            if (family.IsExpecting) parts.Add("a child on the way");
            return parts.Count == 0 ? family.IsMinor ? "You can date when you are 18" : "Meet someone, or adopt a child" : string.Join(", ", parts);
        }

        private static string Children(int count) => count == 1 ? "1 child" : count + " children";
        private static double Part(Fix closeness) => Math.Max(0, Math.Min(1, (double)closeness.ToDecimal() / 100));
        private static string Number(RelativeView item) => item.Number.ToString(CultureInfo.InvariantCulture);

        // ---- The family -------------------------------------------------------------------------------------

        public async Task AddFamilyAsync(Page page)
        {
            FamilyView family = await _kit.Game.GetFamilyAsync();
            page.Title = "Family";
            if (!family.HasFamilies)
            {
                page.Text("none", "There are no families in this world.");
                return;
            }
            page.Subtitle = family.Player + ", " + family.Age + " years old" + (family.Generation > 1 ? ", generation " + family.Generation : "");
            if (family.IsExpecting)
                page.Add("expecting", new CardItem { Kind = CardKind.Step, Title = family.ExpectsAdopted ? "A child is coming home" : "You are expecting a baby", Detail = "Around " + family.ArrivesOn.Words + "." });

            if (family.Gender == Gender.Unknown) AddGender(page, 0, "Are you a man or a woman?", family.Partner == null ? "Then you meet people to date." : "Nothing changes between you and " + family.Partner.Name + ".", "Man", "Woman");
            if (family.Partner is RelativeView partner)
            {
                page.Heading(partner.Tie == FamilyTie.Married ? Tie(partner) : "You are dating");
                page.Add("partner", new RowItem
                {
                    Icon = "family", Title = partner.Name + ", " + partner.Age, Detail = partner.Doing + "\nCloseness", Value = Words.Whole(partner.Closeness), Meter = Part(partner.Closeness), Tap = _kit.Go("Open", "Open " + partner.Name, "partner"),
                });
            }
            else if (family.IsMinor) page.Text("minor", "You can date when you are 18. Until then a guardian looks after everyday life and pays for it.");
            else if (family.Gender != Gender.Unknown)
            {
                page.Heading("People you met this month");
                foreach (RelativeView item in family.Candidates)
                {
                    page.Add("meet " + Number(item), new RowItem
                    {
                        Title = item.Name + ", " + item.Age, Detail = item.Doing + ". " + item.Likes, Value = Words.Chance(item.Chance), Note = "says yes", NoteTone = Tone.Quiet,
                        Tap = _kit.Act("Ask out", "Ask " + item.Name + " out", new AskOut(item.Number)),
                    });
                }
                page.Text("meet-note", family.Candidates.Count == 0 ? "You meet new people on the first of every month." : "Tap someone to ask them out. You meet new people on the first of every month.");
            }

            page.Heading("Children");
            foreach (RelativeView child in family.Children) AddChild(page, child);
            if (!family.IsMinor && !family.IsExpecting)
                page.Actions("have", _kit.Sheet(family.Children.Count == 0 ? "Have a child" : "Have another child", "Have a baby or adopt a child", "newchild"));
            else if (family.Children.Count == 0) page.Text("no-children", "No children yet.");

            if (family.HoursNeeded > 0 || family.HoursKept > 0) AddTime(page, family);
            AddLater(page, family);

            if (family.Others.Count > 0) page.Heading("More family");
            foreach (RelativeView item in family.Others) page.Add("other " + Number(item), new RowItem { Title = item.Name + ", " + item.Age, Detail = Tie(item) + ", " + LowerFirst(item.Doing) + Married(item) });
            if (family.Gone.Count + family.Ancestors.Count > 0) page.Heading("In memory");
            foreach (RelativeView item in family.Gone) page.Add("gone " + Number(item), new RowItem { Title = item.Name, Detail = Tie(item) + ". Died on " + item.Died.Words + ", " + item.Age + " years old" });
            for (int i = family.Ancestors.Count - 1; i >= 0; i--)
            {
                AncestorView item = family.Ancestors[i];
                page.Add("ancestor " + i, new RowItem { Title = item.Name, Detail = item.Born.Year + " to " + item.Died.Year + ", " + item.Age + " years old. You played this life", Value = Words.Money(item.Worth) });
            }
        }

        /// <summary>Asked once, in games saved before the game kept it.</summary>
        private void AddGender(Page page, int number, string question, string detail, string man, string woman)
        {
            var card = page.Add("gender", new CardItem { Kind = CardKind.Step, Title = question, Detail = detail });
            card.Actions.Add(_kit.Act(man, man, new SayGender(number, Gender.Man)));
            card.Actions.Add(_kit.Act(woman, woman, new SayGender(number, Gender.Woman)));
        }

        private void AddChild(Page page, RelativeView child) => page.Add("child " + Number(child), new RowItem
        {
            Icon = "family", Title = child.Name + ", " + child.Age, Detail = child.Doing + Married(child) + (child.Children > 0 ? ", " + Children(child.Children) : "") + "\nCloseness", Value = Words.Whole(child.Closeness), Meter = Part(child.Closeness),
            Tap = _kit.Go("Open", "Open " + child.Name, "relative:" + Number(child)),
        });

        private void AddTime(Page page, FamilyView family)
        {
            page.Heading("Time together");
            page.Add("hours", new StepperItem
            {
                Holds = false, Title = "Hours a week", Value = family.HoursKept + " h",
                Detail = "They need " + family.HoursNeeded + " to be as close as can be. " + family.FreeHours + " more are free",
                Less = _kit.Act("1 hour less", "Keep 1 hour a week less for your family", new SetFamilyHours(family.HoursKept - 1)), More = _kit.Act("1 hour more", "Keep 1 hour a week more for your family", new SetFamilyHours(family.HoursKept + 1)),
            });
            page.Add("ahead", new FiguresItem().Add("Closeness is heading to", Words.Whole(family.ClosenessAhead), _kit.Term("closeness")).Add("Living at home", family.AtHome + " of " + family.HomeFits, _kit.Term("home_size"), family.AtHome > family.HomeFits ? Tone.Warning : Tone.Normal));
            if (family.AtHome > family.HomeFits) page.Actions("home", _kit.Go("Find a bigger home", "Open where you live", "home"));
            if (family.Partner == null && family.Children.Count == 0) return;
            page.Text("out", family.CanGoOut ? "Do something together, once a week:" : "You were out this week. Next time from " + family.NextOuting.Words + ".");
            if (!family.CanGoOut) return;
            foreach (FamilyOfferView item in family.Outings)
                page.Add("out " + item.Id, new RowItem { Title = item.Name, Detail = "Closeness +" + item.Closeness, Value = item.Cost <= Money.Zero ? "Free" : Words.Money(item.Cost), Tap = _kit.Act("Go", item.Name, new GoOut(item.Id)) });
        }

        private void AddLater(Page page, FamilyView family)
        {
            page.Heading("For later");
            page.Add("passing", new RowItem
            {
                Icon = "book", Title = "Your estate", Tap = _kit.Go("Open", "Open your estate", "passing"),
                Detail = family.Children.Count == 0 ? "What your children would get, if you had any" : (family.Children.Find(item => item.IsHeir)?.Name ?? "Your child") + " would get " + Words.Money(family.Estate.Left),
            });
            Money kept = Money.Zero;
            foreach (TrustView trust in family.Trusts) kept += trust.Worth;
            page.Add("trusts", new RowItem { Icon = "savings", Title = "Trusts", Detail = family.Trusts.Count == 0 ? "Put money aside for your children, for good" : Words.Count(family.Trusts.Count, "trust"), Value = family.Trusts.Count == 0 ? "" : Words.Money(kept), Tap = _kit.Go("Open", "Open trusts", "trusts") });
        }

        private static string LowerFirst(string text) => text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text.Substring(1);
        private static string Married(RelativeView item) => item.PartnerName.Length == 0 || item.IsGone ? "" : ", married to " + item.PartnerName;

        private static string Tie(RelativeView item)
        {
            switch (item.Tie)
            {
                case FamilyTie.Dating: return "Your " + By(item.Gender, "boyfriend", "girlfriend", "partner");
                case FamilyTie.Married: return "Your " + By(item.Gender, "husband", "wife", "partner");
                case FamilyTie.Child: return "Your " + By(item.Gender, "son", "daughter", "child");
                case FamilyTie.Grandchild: return "Your " + By(item.Gender, "grandson", "granddaughter", "grandchild");
                case FamilyTie.Parent: return "Your " + By(item.Gender, "father", "mother", "parent");
                default: return "Your " + By(item.Gender, "brother", "sister", "sibling");
            }
        }

        private static string By(Gender gender, string man, string woman, string unknown) => gender == Gender.Man ? man : gender == Gender.Woman ? woman : unknown;

        // ---- One person -------------------------------------------------------------------------------------

        public async Task AddPartnerAsync(Page page)
        {
            FamilyView family = await _kit.Game.GetFamilyAsync();
            RelativeView? partner = family.Partner;
            page.Title = partner?.Name ?? "Your partner";
            if (partner == null)
            {
                page.Text("none", "You are not with anyone now.");
                page.Actions("family", _kit.Go("Family", "Open your family", "family"));
                return;
            }
            bool married = partner.Tie == FamilyTie.Married;
            page.Subtitle = Tie(partner) + ", " + partner.Age + " years old, " + (married ? "married since " : "dating since ") + partner.Since.Words;
            page.Text("likes", partner.Likes, Tone.Normal);
            var figures = new FiguresItem().Add("Closeness", Words.Whole(partner.Closeness), _kit.Term("closeness")).Add("Work", partner.Doing).Add("Hopes for", partner.Hours + " hours a week");
            if (partner.YearlyPay > Money.Zero) figures.Add("Earns a year", Words.Money(partner.YearlyPay));
            if (married) figures.Add("Pays into the household", Words.Money(partner.Pays) + " a month");
            page.Add("figures", figures);
            if (married) return;

            page.Heading("Get married");
            page.Text("marry-about", family.WhyNotMarry.Length > 0 ? family.WhyNotMarry : "You are ready. A marriage is for life. Your partner pays part of what they earn into the household, and you can pass on twice as much without tax.");
            foreach (FamilyOfferView item in family.Weddings)
            {
                page.Add("wedding " + item.Id, new RowItem
                {
                    Title = item.Name, Detail = "Closeness +" + item.Closeness, Value = Words.Money(item.Cost), Tap = family.WhyNotMarry.Length > 0 ? null : _kit.Risky("marry", "Marry", "Marry " + partner.Name + ": " + LowerFirst(item.Name), new Marry(item.Id)),
                });
            }
            page.Actions("stop", _kit.Risky("stop_dating", "Stop dating", "Stop dating " + partner.Name, new StopDating(), ButtonStyle.Quiet));
        }

        public async Task AddRelativeAsync(Page page, string about)
        {
            FamilyView family = await _kit.Game.GetFamilyAsync();
            RelativeView? child = int.TryParse(about, out int number) ? family.Children.Find(item => item.Number == number) : null;
            page.Title = child?.Name ?? "Family";
            if (child == null)
            {
                page.Text("none", "This page is about a child of yours who is not here any more.");
                page.Actions("family", _kit.Go("Family", "Open your family", "family"));
                return;
            }
            page.Subtitle = Tie(child) + ", " + (child.Age == 0 ? "not yet a year old" : Words.Count(child.Age, "year") + " old") + (child.Adopted ? ", adopted" : "") + ", " + LowerFirst(child.Doing) + Married(child);
            var figures = new FiguresItem().Add("Closeness", Words.Whole(child.Closeness), _kit.Term("closeness")).Add("Finance", Words.Whole(child.Finance), _kit.Term("skills")).Add("Negotiation", Words.Whole(child.Negotiation), _kit.Term("skills"))
                .Add("Management", Words.Whole(child.Management), _kit.Term("skills"));
            if (child.YearlyPay > Money.Zero) figures.Add("Earns a year", Words.Money(child.YearlyPay));
            if (child.LivingCost + child.SchoolCost > Money.Zero) figures.Add("Costs you a month", Words.Money(child.LivingCost + child.SchoolCost));
            page.Add("figures", figures);
            if (child.Gender == Gender.Unknown) AddGender(page, child.Number, "A son or a daughter?", "", "Son", "Daughter");

            if (child.IsMinor)
            {
                page.Heading("School");
                foreach (FamilyOfferView item in family.Schools)
                    page.Add("school " + item.Id, new RowItem { Title = item.Name, Detail = item.About, Value = Monthly(item.Cost), Chosen = item.Id == child.School, Tap = item.Id == child.School ? null : _kit.Act("Choose", item.Name + " for " + child.Name, new ChooseSchool(child.Number, item.Id)) });
                if (child.Age < 5) page.Text("school-note", "School starts at 5.");
            }
            if (child.IsMinor || child.StudyMonths > 0)
            {
                page.Heading(child.IsMinor ? "After school" : "College, " + Words.Count(child.StudyMonths, "month") + " left");
                foreach (FamilyOfferView item in family.Colleges)
                {
                    if (!child.IsMinor && item.Months == 0) continue;
                    page.Add("college " + item.Id, new RowItem { Title = item.Name, Detail = item.About, Value = Monthly(item.Cost), Chosen = item.Id == child.College, Tap = item.Id == child.College ? null : _kit.Act("Choose", item.Name + " for " + child.Name, new ChooseCollege(child.Number, item.Id)) });
                }
            }
            page.Heading("Your will");
            if (child.IsHeir) page.Text("heir", child.Name + " carries on when you are gone. You can still change your mind then.");
            else page.Actions("heir", _kit.Act("Name " + child.Name + " in your will", child.Name + " carries on when you are gone", new ChooseHeir(child.Number)));
            if (!child.IsMinor) return;
            Begin("relative:" + about, child.Name);
            page.Heading("Name");
            page.Add("name", new FieldItem { Label = "First name", Value = _name, Hint = child.Name, MostLetters = Family.LongestName, Typed = text => _name = text });
            page.Actions("rename", new PageButton("Change the name", "Change the name", async () => (await _kit.SubmitAsync(new RenameChild(child.Number, _name))).Message));
        }

        private static string Monthly(Money cost) => cost <= Money.Zero ? "Free" : Words.Money(cost) + " a month";

        public async Task AddNewChildAsync(Page page)
        {
            FamilyView family = await _kit.Game.GetFamilyAsync();
            page.Title = "Have a child";
            Begin("newchild");
            page.Text("about", "A child costs money and time until they are grown, and more if you pay for a good school. They learn, find work and start a family of their own. " + (family.Aging ? "When you are gone, you can play on as one of them." : ""), Tone.Normal);
            page.Add("name", new FieldItem { Label = "Name if it is a boy", Value = _name, Hint = "Chosen for you", MostLetters = Family.LongestName, Typed = text => _name = text });
            page.Add("girl", new FieldItem { Label = "Name if it is a girl", Value = _girl, Hint = "Chosen for you", MostLetters = Family.LongestName, Typed = text => _girl = text });
            Way(page, "baby", "Have a baby", family.WhyNoBaby.Length > 0 ? family.WhyNoBaby : "Born in about nine months.", family.BirthCost, family.WhyNoBaby.Length == 0, false);
            Way(page, "adopt", "Adopt a child", family.WhyNoAdoption.Length > 0 ? family.WhyNoAdoption : "Takes about ten months. The child is 8 or younger. You do not need a partner, and any age is fine.", family.AdoptionCost, family.WhyNoAdoption.Length == 0, true);
        }

        private void Way(Page page, string key, string title, string detail, Money cost, bool can, bool adopt)
        {
            var card = page.Add(key, new CardItem { Kind = CardKind.Step, Title = title + ", " + Words.Money(cost), Detail = detail });
            if (can) card.Actions.Add(new PageButton(title, title + " for " + Words.Money(cost), async () => await DoneAsync(new PlanChild(adopt, _name, _girl)), ButtonStyle.Main));
        }

        /// <summary>Closes the sheet if it worked, and forgets what was typed.</summary>
        private async Task<string> DoneAsync(Command command)
        {
            CommandResult result = await _kit.SubmitAsync(command);
            if (!result.Accepted) return result.Message;
            _about = "";
            _kit.Nav.CloseAllSheets();
            return result.Message;
        }

        // ---- What stays -------------------------------------------------------------------------------------

        public async Task AddEstateAsync(Page page)
        {
            FamilyView family = await _kit.Game.GetFamilyAsync();
            EstateBillView bill = family.Estate;
            page.Title = "Your estate";
            page.Text("about", (family.Aging ? family.Age < 65 ? "Nobody dies before 65 in this game. " : "At " + family.Age + ", the chance to die within a year is " + Words.Percent(family.ChanceToDie) + ". " : "Nobody grows old in this run, so none of this will happen. ") + "This is what your family would get if it were today.", Tone.Normal);
            page.Add("left", new HeroItem { Label = "Passes on", Value = Words.Money(Money.Max(Money.Zero, bill.Left)), Note = family.Children.Count == 0 ? "You have no children yet" : "To " + (family.Children.Find(item => item.IsHeir)?.Name ?? "your child") });
            page.Row("worth", "Everything you own, less what you owe", "", Words.Money(bill.Worth));
            page.Add("court", new RowItem { Title = "Court costs", Detail = family.HasLivingTrust ? "None, thanks to your living trust" : "", Value = Words.Money(bill.CourtCosts), Tap = _kit.Term("court_costs") });
            page.Add("tax", new RowItem { Title = "Estate tax", Detail = Words.Percent(family.EstateRate, "0.#") + " of what is above " + Words.Money(bill.Exempt), Value = Words.Money(bill.Tax), Tap = _kit.Term("estate_tax") });
            if (bill.Worth <= Money.Zero && family.Children.Count > 0) page.Text("debts", "Loans with nothing behind them end with you. Your child never owes them.");

            if (family.Children.Count > 0) page.Heading("Your will");
            foreach (RelativeView child in family.Children)
                page.Add("heir " + Number(child), new RowItem { Title = child.Name + ", " + child.Age, Detail = child.Doing, Chosen = child.IsHeir, Tap = child.IsHeir ? null : _kit.Act("Choose", child.Name + " carries on when you are gone", new ChooseHeir(child.Number)) });
            if (family.Children.Count > 0) page.Text("heir-note", "The child you play on as gets everything. You can choose again when the time comes.");
            page.Heading("Keep more in the family");
            if (!family.HasLivingTrust)
                page.Add("living-trust", new CardItem { Kind = CardKind.Step, Title = "Living trust, " + Words.Money(family.LivingTrustCost), Detail = "Your estate goes straight to your child, without court costs. The money stays yours. It does not lower the tax." })
                    .Actions.Add(_kit.Act("Set it up", "Set up a living trust for " + Words.Money(family.LivingTrustCost), new MakeLivingTrust()));
            if (family.Partner?.Tie != FamilyTie.Married && !family.WasMarried) page.Text("married", "Whoever is or was married can pass on twice as much without tax.");
            page.Add("trusts", new RowItem { Icon = "savings", Title = "Family trusts", Detail = "What you give away in time is not taxed later", Tap = _kit.Go("Open", "Open trusts", "trusts") });
            page.Text("note", "Simplified for the game. Not legal or tax advice.");
        }

        public async Task AddTrustsAsync(Page page)
        {
            FamilyView family = await _kit.Game.GetFamilyAsync();
            page.Title = "Trusts";
            page.Text("about", "A family trust holds money and businesses for your children and theirs. What you give is no longer yours: it does not count as your net worth, lenders cannot take it, and it passes on without estate tax. You cannot take it back.", Tone.Normal);
            page.Heading("Family trusts");
            foreach (TrustView trust in family.Trusts)
                page.Add("trust " + trust.Number, new RowItem { Icon = "savings", Title = trust.Name, Detail = trust.PlanName + (trust.IsMine ? "" : ", set up before you") + (trust.PaysForChildren ? ", pays for the children" : "") + (trust.Businesses.Count > 0 ? ", " + Words.Count(trust.Businesses.Count, "business").Replace("businesss", "businesses") : ""), Value = Words.Money(trust.Worth), Tap = _kit.Go("Open", "Open " + trust.Name, "trust:" + trust.Number.ToString(CultureInfo.InvariantCulture)) });
            if (family.Trusts.Count == 0) page.Text("none", "None yet.");
            page.Actions("new", _kit.Sheet("Set up a trust", "Set up a family trust", "newtrust", ButtonStyle.Main));
            page.Heading("What you can give without tax");
            AddRoom(page, family);
            page.Heading("Living trust");
            page.Add("living", new RowItem { Icon = family.HasLivingTrust ? "check" : "book", Title = family.HasLivingTrust ? "You have one" : "Saves court costs", Detail = family.HasLivingTrust ? "Your estate goes straight to your child, without court costs" : "The money stays yours", Tap = _kit.Go("Open", "Open your estate", "passing") });
            page.Text("note", "Simplified for the game. Not legal or tax advice.");
        }

        private void AddRoom(Page page, FamilyView family) => page.Add("room", new FiguresItem().Add("Still free this year", Words.Money(family.AllowanceLeft), _kit.Term("gift_allowance")).Add("Left of your lifetime limit", Words.Money(family.ExemptionLeft), _kit.Term("estate_tax")));

        /// <summary>What giving the typed amount means for tax.</summary>
        private static string GiftWords(FamilyView family, Money amount)
        {
            Money tax = family.GiftTaxOn(amount);
            if (tax > Money.Zero) return "This is more than you can give without tax. Gift tax comes to " + Words.Money(tax) + ", paid by you.";
            return amount <= family.AllowanceLeft ? "No tax. It fits into what you can give this year." : "No tax now. " + Words.Money(amount - family.AllowanceLeft) + " of it comes off what you can pass on without tax later.";
        }

        public async Task AddNewTrustAsync(Page page)
        {
            FamilyView family = await _kit.Game.GetFamilyAsync();
            page.Title = "Set up a trust";
            if (family.Children.Count == 0)
            {
                page.Text("none", "A family trust needs a child to be for.");
                return;
            }
            Begin("newtrust", "Family trust" + (family.Trusts.Count == 0 ? "" : " " + (family.Trusts.Count + 1)), "", family.Plans[family.Plans.Count - 1].Id);
            page.Add("name", new FieldItem { Label = "Name", Value = _name, MostLetters = RunRules.LongestName, Typed = text => _name = text });
            page.Add("amount", new FieldItem { Label = "Amount to give, in dollars", Value = _amount, Hint = "0", Numeric = true, MostLetters = 16, Typed = text => _amount = text, Refreshes = true });
            page.Heading("How the trustee invests it");
            foreach (FamilyOfferView plan in family.Plans)
            {
                string id = plan.Id;
                page.Add("plan " + id, new RowItem { Title = plan.Name, Detail = plan.About, Chosen = _plan == id, Tap = PageButton.Do("Choose", plan.Name, () => { _plan = id; return ""; }) });
            }
            bool good = Words.TryMoney(_amount, out Money amount);
            page.Text("tax", good ? GiftWords(family, amount) : "Without tax you can give " + Words.Money(family.AllowanceLeft) + " this year, and " + Words.Money(family.ExemptionLeft) + " more in your life or after it.");
            page.Text("cost", "Setting it up costs " + Words.Money(family.FamilyTrustCost) + ".");
            page.Footer.Add(new PageButton("Set it up", "Set up the trust" + (good ? " with " + Words.Money(amount) : ""), async () =>
            {
                if (!good) return Words.BadMoney;
                var command = new OpenTrust(_name, _plan, amount);
                return await _kit.AskAsync("give_trust", () => DoneAsync(command));
            }, ButtonStyle.Main));
        }

        public async Task AddTrustAsync(Page page, string about)
        {
            FamilyView family = await _kit.Game.GetFamilyAsync();
            TrustView? trust = int.TryParse(about, out int number) ? family.Trusts.Find(item => item.Number == number) : null;
            page.Title = trust?.Name ?? "Trust";
            if (trust == null)
            {
                page.Text("none", "There is no such trust.");
                page.Actions("trusts", _kit.Go("Trusts", "Open trusts", "trusts"));
                return;
            }
            Begin("trust:" + about);
            page.Subtitle = trust.IsMine ? "Set up by you" : "Set up before you";
            var figures = new FiguresItem().Add("Worth now", Words.Money(trust.Worth)).Add("Given", Words.Money(trust.Given));
            if (trust.TakenOut > Money.Zero) figures.Add("Taken out", Words.Money(trust.TakenOut));
            if (trust.Promised > Money.Zero) figures.Add("On its way to you", Words.Money(trust.Promised));
            if (trust.InBusinesses > Money.Zero) figures.Add("Of it in businesses", Words.Money(trust.InBusinesses));
            page.Add("figures", figures);
            page.Heading("Its businesses");
            foreach (FirmQuote firm in trust.Businesses) GroupScreens.AddFirm(page, _kit, "firm " + firm.Number, firm);
            page.Text("businesses", trust.Businesses.Count > 0 ? "What they pay out goes to the trust. You go on running them." : trust.IsMine ? "None. You can give it one of yours: open the business, then \"Who owns it\"." : "None.");

            page.Heading(trust.IsMine ? "Give more money" : "Take money out");
            page.Add("amount", new FieldItem { Label = "Amount in dollars", Value = _amount, Hint = "0", Numeric = true, MostLetters = 16, Typed = text => _amount = text, Refreshes = true });
            if (trust.IsMine)
            {
                page.Text("tax", Words.TryMoney(_amount, out Money amount) ? GiftWords(family, amount) : "Without tax you can give " + Words.Money(family.AllowanceLeft) + " this year. What you give you cannot take back.");
                page.Actions("give", new PageButton("Give it", "Give this amount to " + trust.Name, async () =>
                {
                    if (!Words.TryMoney(_amount, out Money typed)) return Words.BadMoney;
                    return await _kit.AskAsync("give_trust", async () => await MoveAsync(new GiveToTrust(trust.Number, typed)));
                }, ButtonStyle.Main));
            }
            else
            {
                page.Text("take", trust.MayTake ? "You can take out any amount. What stays keeps growing for your children, and passes on without estate tax." : "You can take money out when you are 18.");
                page.Actions("take-it", new PageButton("Take it out", "Take this amount out of " + trust.Name, async () => Words.TryMoney(_amount, out Money typed) ? await MoveAsync(new TakeFromTrust(trust.Number, typed)) : Words.BadMoney, ButtonStyle.Main));
            }

            page.Heading("How the trustee invests it");
            foreach (FamilyOfferView plan in family.Plans)
                page.Add("plan " + plan.Id, new RowItem { Title = plan.Name, Detail = plan.About, Chosen = trust.Plan == plan.Id, Tap = trust.Plan == plan.Id ? null : _kit.Act("Choose", plan.Name, new SetTrust(trust.Number, plan.Id, trust.PaysForChildren)) });
            page.Heading("What it pays for");
            page.Add("children", new ToggleItem
            {
                Title = "Pays what the children cost", On = trust.PaysForChildren, Detail = family.MonthlyCosts > Money.Zero ? "Now " + Words.Money(family.MonthlyCosts) + " a month. If it runs short of cash, you pay." : "Food, school and college. If it runs short of cash, you pay.",
                Tap = _kit.Act("Pays what the children cost", trust.PaysForChildren ? "Stop paying for the children from this trust" : "Pay for the children from this trust", new SetTrust(trust.Number, trust.Plan, !trust.PaysForChildren)),
            });
        }

        private async Task<string> MoveAsync(Command command)
        {
            CommandResult result = await _kit.SubmitAsync(command);
            if (result.Accepted) _amount = "";
            return result.Message;
        }

        // ---- The goodbye ------------------------------------------------------------------------------------

        /// <summary>Shown after somebody died. While there are children, one of them has to be picked before time goes on.</summary>
        public async Task AddFarewellAsync(Page page)
        {
            FamilyView family = await _kit.Game.GetFamilyAsync();
            page.Title = "In memory";
            if (family.Ancestors.Count == 0 || !(family.IsWaiting || family.IsOver))
            {
                page.Text("none", "Everybody is well.");
                return;
            }
            AncestorView gone = family.Ancestors[family.Ancestors.Count - 1];
            page.Title = gone.Name;
            page.Subtitle = gone.Born.Year + " to " + gone.Died.Year;
            var left = new List<string>();
            if (family.Partner != null) left.Add(family.Partner.Name);
            foreach (RelativeView child in family.Children) left.Add(child.Name);
            page.Text("goodbye", gone.Name + " died peacefully at home on " + gone.Died.Words + ", " + gone.Age + " years old." + (left.Count == 0 ? "" : left.Count == 1 ? " " + left[0] + " was there." : " " + string.Join(", ", left.GetRange(0, left.Count - 1)) + " and " + left[left.Count - 1] + " were there."), Tone.Normal);
            EstateBillView bill = family.LastEstate;
            if (family.IsOver)
            {
                page.Add("left", new HeroItem { Label = "A life's work", Value = Words.Money(gone.Worth), Note = family.Generation == 1 ? "" : "After " + family.Generation + " generations" });
                page.Text("over", "There are no children to carry on, so the story ends here. You can look around, but time stands still.");
                return;
            }
            page.Heading("What stays");
            page.Row("worth", "Everything, less what was owed", "", Words.Money(bill.Worth));
            if (bill.Cleared > Money.Zero) page.Row("cleared", "Debts that end here", "Your child does not owe them", Words.Money(bill.Cleared));
            if (bill.CourtCosts > Money.Zero) page.Row("court", "Court costs", "", Words.Money(bill.CourtCosts));
            if (bill.Tax > Money.Zero) page.Row("tax", "Estate tax", "", Words.Money(bill.Tax));
            page.Row("left", "Passes on", bill.Later > Money.Zero ? Words.Money(bill.Later) + " of tax and costs is paid off over ten years" : "", Words.Money(Money.Max(Money.Zero, bill.Left)));
            page.Heading("Who carries on?");
            foreach (RelativeView child in family.Children)
            {
                page.Add("child " + Number(child), new RowItem
                {
                    Title = child.Name + ", " + child.Age, Note = child.IsHeir ? "Named in the will" : "", NoteTone = Tone.Accent,
                    Detail = child.Doing + (child.YearlyPay > Money.Zero ? ", " + Words.Money(child.YearlyPay) + " a year" : "") + Married(child) + "\nFinance " + Words.Whole(child.Finance) + ", negotiation " + Words.Whole(child.Negotiation) + ", management " + Words.Whole(child.Management)
                        + (child.IsMinor ? "\nA guardian pays for everyday life until " + child.Name + " is 18" : ""),
                    Tap = new PageButton("Carry on", "Carry on as " + child.Name, () => DoneAsync(new ContinueAs(child.Number))),
                });
            }
            page.Text("note", "You play on as the child you pick, with everything the family owns. Your goal and your record go on.");
        }
    }
}
