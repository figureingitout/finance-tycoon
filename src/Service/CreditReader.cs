using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Builds the credit report. Looking at it leaves no trace on the file and never changes the world.</summary>
    internal static class CreditReader
    {
        public static CreditView Read(GameWorld world)
        {
            Person person = world.PlayerPerson;
            CreditFile file = person.Credit;
            LifeEngine life = world.Life;
            GameDate today = world.Today;
            CreditScore score = life.ScoreOf(person, today);
            BandTerms terms = life.Settings.Credit.Of(score.Band);
            var view = new CreditView
            {
                Score = score.Value, Band = score.Band, LastMonth = file.Scores.Count == 0 ? 0 : file.Scores[file.Scores.Count - 1].Score,
                LoanSpread = terms.LoanSpread, BrokerSpread = terms.BrokerSpread, CashFee = life.Settings.Credit.CashFee, Owed = life.AllOwed(person, today), CouldPay = world.CanPayWith(person),
                Protected = life.ProtectedCash, CanFile = world.CanFile(person), MayFileFrom = world.MayFileFrom(person), Filing = file.Filing, Correction = file.Correction,
            };
            view.History.AddRange(file.Scores);
            foreach (bool closed in new[] { false, true })
            {
                foreach (CreditAccount account in file.Accounts)
                {
                    if (account.IsClosed == closed) view.Accounts.Add(Account(life, account));
                }
            }
            for (int i = file.Marks.Count - 1; i >= 0; i--) view.Marks.Add(file.Marks[i]);
            for (int i = file.Inquiries.Count - 1; i >= 0; i--) view.Inquiries.Add(file.Inquiries[i]);
            for (int i = file.Bankruptcies.Count - 1; i >= 0; i--) view.Bankruptcies.Add(file.Bankruptcies[i]);
            AddFactors(view, person, score, today);
            AddOffers(view, life, person, today);
            return view;
        }

        private static CreditAccountView Account(LifeEngine life, CreditAccount a) => new CreditAccountView
        {
            Number = a.Number, Kind = a.Kind, Product = a.Product, Name = a.Name, Opened = a.Opened, IsClosed = a.IsClosed, Closed = a.Closed, Balance = a.Balance, Rate = life.RateOf(a), MonthlyPayment = life.MonthlyPayment(a),
            Borrowed = a.Borrowed, Limit = a.Limit, Room = a.Room, Deposit = a.Deposit, Use = a.Use, PaysInFull = a.PaysInFull, StatementLeft = a.StatementLeft, Frozen = a.Frozen, OnTime = a.OnTime,
        };

        private static void AddOffers(CreditView view, LifeEngine life, Person person, GameDate today)
        {
            foreach (LoanProduct product in life.Settings.Credit.Loans)
            {
                var loan = new LoanOfferView { Id = product.Id, Name = product.Name, About = product.About, Lowest = life.LowestLoan(product) };
                bool open = false;
                foreach (int months in product.Months)
                {
                    CreditOffer offer = life.OfferFor(person, product, months, today);
                    loan.Terms.Add(new LoanTerm(months, offer.Most, offer.Rate, offer.Refusal));
                    open |= offer.Approved;
                }
                if (!open) loan.Refusal = loan.Terms[loan.Terms.Count - 1].Refusal;
                view.Loans.Add(loan);
            }
            foreach (CardProduct product in life.Settings.Credit.Cards)
            {
                CreditOffer offer = life.OfferFor(person, product, today);
                view.Cards.Add(new CardOfferView
                {
                    Id = product.Id, Name = product.Name, About = product.About, Secured = product.Secured, Most = offer.Most, Rate = offer.Rate, Refusal = offer.Refusal,
                    LowestDeposit = product.Secured ? life.LowestDeposit(product) : Money.Zero,
                });
            }
        }

        // ---- The five factors ------------------------------------------------------------------------------

        private static void AddFactors(CreditView view, Person person, CreditScore score, GameDate today)
        {
            CreditFile file = person.Credit;
            Add(view, score, CreditFactor.Payments, Payments(file, out string improve), improve);
            Add(view, score, CreditFactor.AmountsOwed, Owed(file, person.Overdue.Count > 0, out improve), improve);
            Add(view, score, CreditFactor.Length, Length(file, today), file.Accounts.Count == 0 ? "Open a card or a small loan. Its age starts counting at once." : "This only takes time. Keep your oldest card open.");
            Add(view, score, CreditFactor.NewCredit, NewCredit(file, today, out improve), improve);
            Add(view, score, CreditFactor.Mix, Mix(file, out improve), improve);
        }

        private static void Add(CreditView view, CreditScore score, CreditFactor factor, string text, string improve)
        {
            Fix value = score.Of(factor);
            FactorState state = value >= Fix.Ratio(80, 100) ? FactorState.Helping : value >= Fix.Ratio(50, 100) ? FactorState.Middling : FactorState.Hurting;
            view.Factors.Add(new FactorView { Factor = factor, Weight = CreditScore.WeightOf(factor), State = state, Text = text, Improve = value >= Fix.Ratio(95, 100) ? "" : improve });
        }

        private static string Payments(CreditFile file, out string improve)
        {
            string onTime = file.MonthsOnTime == 0 ? "No months of payments on file yet" : Count(file.MonthsOnTime, "month") + " of payments on time";
            improve = file.Marks.Count > 0 ? "Marks fade a little every day. Pay everything on time from now on." : "Keep paying on time. After three years this counts in full.";
            return onTime + (file.Marks.Count == 0 ? "." : ", and " + Count(file.Marks.Count, "mark") + " for payments that were missed.");
        }

        private static string Owed(CreditFile file, bool overdue, out string improve)
        {
            Fix use = CreditScore.CardUseOf(file);
            Money left = Money.Zero, borrowed = Money.Zero;
            foreach (CreditAccount account in file.Accounts)
            {
                if (account.IsClosed || account.IsCard) continue;
                left += account.Balance;
                borrowed += account.Borrowed;
            }
            var parts = new List<string>();
            if (use >= Fix.Zero) parts.Add("Your last card bills used " + Percent(use) + " of your limits.");
            if (borrowed > Money.Zero) parts.Add("You have paid back " + Percent(Fix.One - Fix.Clamp(Fix.Ratio(left.Cents, borrowed.Cents), Fix.Zero, Fix.One)) + " of your loans.");
            if (parts.Count == 0) parts.Add("You have no loans or cards open.");
            if (overdue) parts.Add("Something is unpaid right now.");
            improve = overdue ? "Pay what is overdue." : use > CreditScore.FreeUse ? "Use less than " + Percent(CreditScore.FreeUse) + " of your card limits."
                : use < Fix.Zero ? "A card that you pay in full shows lenders that you can handle credit." : "Pay your loans down.";
            return string.Join(" ", parts);
        }

        private static string Length(CreditFile file, GameDate today)
        {
            if (file.Accounts.Count == 0) return "You have never had a loan or card.";
            long oldest = 0, total = 0;
            foreach (CreditAccount account in file.Accounts)
            {
                long days = (account.IsClosed ? account.Closed : today).DayNumber - account.Opened.DayNumber;
                oldest = System.Math.Max(oldest, days);
                total += days;
            }
            return "Your oldest account is " + Age(oldest) + " old, and the average is " + Age(total / file.Accounts.Count) + ".";
        }

        private static string NewCredit(CreditFile file, GameDate today, out string improve)
        {
            int recent = 0;
            foreach (CreditInquiry inquiry in file.Inquiries)
            {
                if (today.DayNumber - inquiry.Date.DayNumber < 365) recent++;
            }
            improve = "Wait before you apply again. Applications within 30 days of each other count as one.";
            return recent == 0 ? "You have not applied for credit in the past year." : "You applied for credit " + (recent == 1 ? "once" : recent + " times") + " in the past year.";
        }

        private static string Mix(CreditFile file, out string improve)
        {
            bool card = false, loan = false;
            foreach (CreditAccount account in file.Accounts)
            {
                if (account.OnTime < 6) continue;
                card |= account.IsCard;
                loan |= !account.IsCard;
            }
            improve = card ? "A small loan, paid on time for six months, would help." : loan ? "A card, paid on time for six months, would help." : "A card and a loan, each paid on time for six months, would help.";
            return card && loan ? "You have handled both a card and a loan." : card ? "You have handled a card, but no loan." : loan ? "You have handled a loan, but no card." : "Nothing has been paid on time for six months yet.";
        }

        private static string Age(long days) => days < 60 ? Count((int)days, "day") : days < 730 ? Count((int)(days * 12 / 365), "month") : Count((int)(days / 365), "year");
        private static string Count(int number, string what) => number + " " + what + (number == 1 ? "" : "s");
        private static string Percent(Fix share) => (share.ToDecimal() * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%";
    }
}
