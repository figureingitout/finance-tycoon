using System;
using System.Collections.Generic;
using System.Text;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>One part of the game that somebody may use or leave alone.</summary>
    public sealed class GamePart
    {
        public readonly string Id;

        public readonly string Name;

        /// <summary>What must be owned before it makes sense, in dollars.</summary>
        public readonly long From;
        public readonly string[] Pages;

        internal GamePart(string id, string name, long from, string pages)
        {
            Id = id;
            Name = name;
            From = from;
            Pages = pages.Split(' ');
        }
    }

    /// <summary>
    /// Notices what the player opens, how long they stay, and what got in the way, and tells the reports.
    /// </summary>
    public sealed class UsageLog
    {
        /// <summary>Somebody who leaves a page within this many milliseconds without doing anything did not find what they came for.</summary>
        public const long Glance = 4_000;

        private const int LongestReason = 90;

        /// <summary>Every part of the game. A page that is in none of them is only found in the list of screens.</summary>
        public static readonly IReadOnlyList<GamePart> Parts = new[]
        {
            new GamePart("stocks", "the stock market", 0, "market company order book"),
            new GamePart("charts", "the big chart and its tools", 0, "chart tools"),
            new GamePart("desk", "the trading desk", 0, "desk yourlist"),
            new GamePart("options", "options on shares", 1_000, "options option optionown optionpast"),
            new GamePart("wallet", "your own crypto wallet", 100, "wallet"),
            new GamePart("alerts", "price alerts", 0, "alert alerts"),
            new GamePart("books", "company accounts and stories", 0, "sheet statement stories"),
            new GamePart("news", "the news", 0, "news event world"),
            new GamePart("economy", "the economy and the Central Bank", 0, "economy reserve countries cases case askreserve"),
            new GamePart("goods", "goods, shipping and storage", 0, "good freight route keep kept companies"),
            new GamePart("trade", "buying from and selling to other countries", 5_000, "shipping goodabroad import"),
            new GamePart("journal", "your trade journal", 0, "journal trade"),
            new GamePart("map", "the city map", 0, "town townmap layers"),
            new GamePart("walk", "walking through the city", 0, "walk"),
            new GamePart("homes", "looking for a home or building", 0, "property home lots lot city cities citylots citysales savedlots buylot selllot sortlots"),
            new GamePart("grand", "luxury homes and ranches", 2_000_000, "grand ranches"),
            new GamePart("beach", "oceanfront property", 200_000, "shore"),
            new GamePart("animals", "animals on a ranch", 250_000, "animals herd"),
            new GamePart("auctions", "property auctions", 20_000, "auctions bidlot leasebacks"),
            new GamePart("landlord", "renting out property", 20_000, "rentout uselot mortgage"),
            new GamePart("building", "building and upgrades", 30_000, "upgrade build style paint rushjob firmjobs bidjob sign"),
            new GamePart("travel", "travel, moving and offices", 0, "travel trip move states state offices office homecity"),
            new GamePart("abroad", "property in other countries", 100_000, "nations"),
            new GamePart("firms", "running your own business", 2_000, "firms firm founding firmplan firmboss firmmoney firmgoods firmsites firmshares firmowner firmbooks firmsheet firmorder firmsell"),
            new GamePart("firmsabroad", "businesses in other countries", 50_000, "firmnations firmnation"),
            new GamePart("launches", "new companies on the stock market", 1_000, "launches launch soon launchpack"),
            new GamePart("control", "buying whole companies and going public", 5_000_000, "offer gopublic boss"),
            new GamePart("banks", "owning a bank", 10_000_000, "openbank bankguide bankadvanced bankplan bankboss bankmoney bankloan bankbranches bankbooks banks bank bankrules banksell bankfailure"),
            new GamePart("work", "work and study", 0, "work study living"),
            new GamePart("credit", "loans and cards", 0, "credit borrow loan newcard card debts bankruptcy"),
            new GamePart("family", "family and trusts", 0, "family partner relative newchild trusts trust newtrust passing farewell"),
            new GamePart("taxes", "taxes", 0, "taxes"),
            new GamePart("goals", "goals, achievements and the rich list", 0, "goal richlist rich achievements records"),
            new GamePart("challenges", "challenge runs", 0, "challenges"),
            new GamePart("years", "the year in review", 0, "year years"),
            new GamePart("rivals", "your rivals", 0, "rival rivals"),
            new GamePart("choices", "story choices and weekly goals", 0, "choice choices weekly"),
            new GamePart("investors", "other investors and hedge funds", 0, "investors investor hedgefund traders"),
            new GamePart("myfund", "a hedge fund of your own", 1_000_000, "myfund fundmoney"),
            new GamePart("etfs", "ETFs of your own", 300_000, "assetmanager managermoney etfbuild etfpick etf etffee"),
            new GamePart("things", "boats, cars and art", 50_000, "things thing dealer"),
            new GamePart("giants", "giant projects", 1_000_000_000, "giants giant giantstart giantcity giantteam stadium"),
            new GamePart("casino", "casinos", 0, "casinos casino casinolot blackjack roulette slots holdem firmtables"),
            new GamePart("giving", "giving and your name on walls", 1_000, "giving cause gift give givecity named"),
            new GamePart("trust", "how people see you", 0, "reputation"),
            new GamePart("portfolio", "your portfolio and orders", 0, "portfolio worth coming orders change free money"),
            new GamePart("phone", "notifications, widgets and suggestions", 0, "notifications widgets feedback"),
            new GamePart("help", "lessons and help", 0, "lessons help glossary howtoplay"),
        };

        private readonly ReportBook? _reports;
        private string _page = "";
        private bool _isSheet, _acted;
        private long _here;

        internal UsageLog(ReportBook? reports) { _reports = reports; }

        /// <summary>The page or sheet that is open now, without what it is about.</summary>
        public string Page => _page.Length == 0 ? "start" : _page;

        /// <summary>Another page or sheet is open now.</summary>
        internal void Open(string page, bool isSheet)
        {
            Leave();
            (_page, _isSheet, _acted, _here) = (page, isSheet, false, 0);
        }

        internal void Pass(long milliseconds) => _here += milliseconds;

        /// <summary>The app is closed or another page opens.</summary>
        internal void Leave()
        {
            if (_page.Length > 0 && _here > 0)
            {
                if (_here >= 1000) _reports?.Use("stay " + _page, _here / 1000);
                if (!_acted && _here < Glance) _reports?.Use("quick " + _page);
                else if (!_acted && _isSheet) _reports?.Use("undone " + _page);
            }
            _here = 0;
        }

        internal void Did(CommandResult result, string what)
        {
            _acted |= result.Accepted;
            if (result.Accepted)
            {
                _reports?.Use("did " + Page);
                return;
            }
            string reason = Numberless(result.Message);
            _reports?.Use("refused " + what + " on " + Page + ": " + (reason.Length > LongestReason ? reason.Substring(0, LongestReason) : reason));
        }

        /// <summary>Something that happened on a walk through the streets, see <see cref="WalkNotes"/>.</summary>
        internal void Walked(string what, long amount) => _reports?.Use("walk " + what, amount);

        /// <summary>One line without its numbers, so that the same reason counts as the same.</summary>
        private static string Numberless(string text)
        {
            var plain = new StringBuilder();
            foreach (char letter in text.Trim())
            {
                if (char.IsDigit(letter) || ((letter == ',' || letter == '.') && plain.Length > 0 && plain[plain.Length - 1] == '#'))
                {
                    if (plain.Length == 0 || plain[plain.Length - 1] != '#') plain.Append('#');
                }
                else plain.Append(char.IsControl(letter) ? ' ' : letter);
            }
            return plain.ToString();
        }

        // ---- What it says -----------------------------------------------------------------------------------

        private static long Sum(HealthLog log, string group, string[] names)
        {
            long sum = 0;
            foreach (string name in names) sum += log.UseOf(group + " " + name);
            return sum;
        }

        /// <summary>Every part of the game, the most used first, then what stood in the way.</summary>
        /// <param name="worth">The most the player ever owned in this run.</param>
        internal static void AddTo(StringBuilder text, HealthLog log, Money worth, int mostRefused)
        {
            var parts = new List<GamePart>(Parts);
            parts.Sort((a, b) => Sum(log, "stay", b.Pages) != Sum(log, "stay", a.Pages) ? Sum(log, "stay", b.Pages).CompareTo(Sum(log, "stay", a.Pages)) : string.CompareOrdinal(a.Id, b.Id));
            text.Append("\nUSED (times opened, seconds there, things done, times left within seconds, sheets closed without doing it)\n");
            foreach (GamePart part in parts)
            {
                if (Sum(log, "screen", part.Pages) == 0) continue;
                text.Append("  ").Append(part.Name).Append(": ");
                foreach (string group in new[] { "screen", "stay", "did", "quick", "undone" }) text.Append(group == "screen" ? "" : ", ").Append(Words.Number(Sum(log, group, part.Pages)));
                text.Append('\n');
            }
            text.Append("\nNOT OPENED\n");
            foreach (GamePart part in parts)
            {
                if (Sum(log, "screen", part.Pages) == 0) text.Append("  ").Append(part.Name).Append(worth >= Money.FromUnits(part.From) ? "" : " (out of reach, it takes about " + Words.Money(Money.FromUnits(part.From)) + ")").Append('\n');
            }
            List<KeyValuePair<string, long>> walked = log.Uses("walk");
            if (walked.Count > 0) text.Append("\nON WALKS\n");
            for (int i = 0; i < walked.Count; i++) text.Append(i % 6 == 0 ? "  " : ", ").Append(walked[i].Key).Append(' ').Append(Words.Number(walked[i].Value)).Append(i % 6 == 5 || i == walked.Count - 1 ? "\n" : "");
            List<KeyValuePair<string, long>> refused = log.Uses("refused");
            text.Append("\nREFUSED BY THE GAME\n").Append(refused.Count == 0 ? "  nothing\n" : "");
            if (refused.Count > mostRefused) refused.RemoveRange(mostRefused, refused.Count - mostRefused);
            foreach (KeyValuePair<string, long> item in refused) text.Append("  ").Append(Words.Number(item.Value)).Append("x ").Append(item.Key).Append('\n');
        }
    }
}
