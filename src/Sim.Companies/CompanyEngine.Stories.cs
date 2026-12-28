using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Companies
{
    /// <summary>
    /// Stories that unfold over weeks. The price always holds what the crowd expects, so buying on every headline earns
    /// nothing. The crowd makes a little too much of loose talk and too little of solid reports, which rewards careful readers.
    /// </summary>
    public sealed partial class CompanyEngine
    {
        private static readonly Fix WidestStory = Fix.Ratio(90, 100), LeastLeft = Fix.Ratio(25, 100), SmallestBidding = Fix.Ratio(1, 8);

        private readonly Rng _stories;

        /// <summary>Whether somebody could buy the whole company today, and who would. True asks for a company that nobody talks to yet.</summary>
        public Func<Company, bool, bool>? CanBeBought;
        public Func<Company, Company?>? BuyerFor;

        /// <summary>Companies that said yes to a buyer this morning.</summary>
        public List<Company> Agreed { get; } = new List<Company>();

        public StorySettings? StoryKind(string id) => _settings.Stories?.Stories.Find(item => item.Id == id);

        private void StepStories(GameDate today, List<CompanyNews> news)
        {
            StoriesSettings? all = _settings.Stories;
            if (all == null || today.IsWeekend) return;

            // Weekends pass without news, so the same number of stories falls on fewer days.
            Fix each = all.PerYear * Fix.Ratio(1, TradingDaysInYear), bids = all.TakeoversPerYear * Fix.Ratio(1, TradingDaysInYear);
            foreach (Company c in _companies)
            {
                if (c.State != CompanyState.Listed) continue;
                Story? story = c.Story;
                if (story != null && !story.IsOver)
                {
                    StorySettings? kind = StoryKind(story.Kind);
                    if (kind == null || c.InCourt || (kind.NeedsBoard && c.Boss >= 0)) Settle(c, story, story.Factor, StoryEffect.Outlook, today);
                    else if (story.Follows) Follow(c, story, today);
                    else if (today >= story.Next)
                    {
                        Continue(c, story, kind, all, today, news);

                        // Both prices move the same morning, or the second one would be a sure thing.
                        Company? other = At(story.Rival);
                        if (kind.HasRival && kind.Effect != StoryEffect.Deal && other?.Story != null && other.Story.Follows && !other.Story.IsOver && other.Story.Rival == c.Listing) Follow(other, other.Story, today);
                    }
                    continue;
                }
                bool begins = _stories.Chance(each), bid = _stories.Chance(bids);
                if (c.InCourt) continue;
                if (bid && CanBeBought != null && CanBeBought(c, true)) BeginTakeover(c, all, today, news);
                else if (begins) BeginStory(c, all, today, news);
            }
        }

        // ---- How stories begin -----------------------------------------------------------------------------

        private void BeginStory(Company c, StoriesSettings all, GameDate today, List<CompanyNews> news)
        {
            Fix total = Fix.Zero;
            foreach (StorySettings kind in all.Stories) if (Fits(c, kind)) total += kind.Weight;
            if (total <= Fix.Zero) return;
            Fix pick = Fix.FromRaw(_stories.NextBelow(total.Raw));
            foreach (StorySettings kind in all.Stories)
            {
                if (!Fits(c, kind)) continue;
                if (pick >= kind.Weight)
                {
                    pick -= kind.Weight;
                    continue;
                }
                Company? rival = kind.HasRival ? RivalOf(c) : null;
                if (!kind.HasRival || rival != null) Begin(c, rival, kind, all, today, news);
                return;
            }
        }

        private static bool Fits(Company c, StorySettings kind) =>
            kind.Effect != StoryEffect.Deal && c.Settings.Research >= kind.LeastResearch && (!kind.NeedsBoard || c.Boss < 0) && (!kind.OnlyWeak || c.Rating >= CreditRating.BB)
            && (kind.Sectors.Count == 0 || kind.Sectors.Contains(c.Settings.Sector));

        /// <summary>A company in the same line of business and of a similar size that has no story of its own, picked at random.</summary>
        private Company? RivalOf(Company c)
        {
            var found = new List<Company>();
            Money sales = c.YearRevenue();
            foreach (Company other in _companies)
            {
                if (other == c || other.State != CompanyState.Listed || other.InCourt || (other.Story != null && !other.Story.IsOver) || other.Settings.Sector != c.Settings.Sector) continue;
                Money theirs = other.YearRevenue();
                if (theirs >= sales * SmallestBidding && sales >= theirs * SmallestBidding) found.Add(other);
            }
            return found.Count == 0 ? null : found[(int)_stories.NextBelow(found.Count)];
        }

        private void BeginTakeover(Company c, StoriesSettings all, GameDate today, List<CompanyNews> news)
        {
            StorySettings? kind = all.Stories.Find(item => item.Effect == StoryEffect.Deal);
            Company? buyer = kind == null || BuyerFor == null ? null : BuyerFor(c);
            if (buyer != null) Begin(c, buyer, kind!, all, today, news);
        }

        private void Begin(Company c, Company? other, StorySettings kind, StoriesSettings all, GameDate today, List<CompanyNews> news)
        {
            Fix size = Fix.Ratio(60 + _stories.NextBelow(91), 100);
            bool contest = other != null && kind.Effect != StoryEffect.Deal;
            Fix real = Trust(c, all.Strong, all.Weak), seen = Trust(c, all.CrowdSeesStrong, all.CrowdSeesWeak);
            if (contest)
            {
                real = (real - Trust(other!, all.Strong, all.Weak)) * Half;
                seen = (seen - Trust(other!, all.CrowdSeesStrong, all.CrowdSeesWeak)) * Half;
            }
            var story = new Story
            {
                Kind = kind.Id, Rival = other?.Listing ?? -1, Chance = kind.GoodChance + seen,
                EndsWell = _stories.Chance(kind.GoodChance + real), BeatsLeft = kind.FewestBeats + (int)_stories.NextBelow(kind.MostBeats - kind.FewestBeats + 1),
            };
            Prepare(c, story, kind, size);
            c.Story = story;
            if (contest)
            {
                var theirs = new Story { Kind = kind.Id, Rival = c.Listing, Follows = true, EndsWell = !story.EndsWell, Chance = Fix.One - story.Chance };
                Prepare(other!, theirs, kind, size);
                other!.Story = theirs;
            }
            Tell(c, story, kind.Start, Fix.One, today, news);
            story.Next = NextBeat(kind, today);
            if (contest) Follow(other!, other!.Story!, today);
        }

        /// <summary>How much more or less often than usual things end well for a company, going by what lenders think of it.</summary>
        private static Fix Trust(Company c, Fix strong, Fix weak) => c.Rating <= CreditRating.A ? strong : c.Rating >= CreditRating.BB ? -weak : Fix.Zero;

        /// <summary>Works out both ends so that today's price is a fair bet between them.</summary>
        private static void Prepare(Company c, Story story, StorySettings kind, Fix size)
        {
            if (kind.Effect != StoryEffect.Deal) size *= c.Settings.Risk;
            Fix now = Fix.Max(Fix.One + kind.First * size, Half);
            Fix swing = Fix.Min(Fix.Min(kind.Swing * size, WidestStory), (now - LeastLeft) / story.Chance);
            story.Good = now + (Fix.One - story.Chance) * swing;
            story.Bad = now - story.Chance * swing;
        }

        private GameDate NextBeat(StorySettings kind, GameDate today) => today.AddDays(kind.FewestDays + _stories.NextBelow(kind.MostDays - kind.FewestDays + 1)).NextWorkday();

        // ---- How they go on and end ------------------------------------------------------------------------

        private void Continue(Company c, Story story, StorySettings kind, StoriesSettings all, GameDate today, List<CompanyNews> news)
        {
            Fix before = story.Factor;
            if (story.BeatsLeft > 0)
            {
                story.BeatsLeft--;
                bool report = _stories.Chance(Half);
                bool right = _stories.Chance(report ? all.ReportIsRight : all.TalkIsRight), good = right == story.EndsWell;
                Fix trust = report ? all.CrowdTrustsReport : all.CrowdTrustsTalk;
                if (!good) trust = Fix.One - trust;
                story.Chance = story.Chance * trust / (story.Chance * trust + (Fix.One - story.Chance) * (Fix.One - trust));
                Tell(c, story, good ? report ? kind.GoodReport : kind.GoodTalk : report ? kind.BadReport : kind.BadTalk, before, today, news);
                story.Next = NextBeat(kind, today);
                return;
            }
            bool deal = kind.Effect == StoryEffect.Deal;
            if (deal && story.EndsWell && (CanBeBought == null || !CanBeBought(c, false) || At(story.Rival)?.State != CompanyState.Listed)) story.EndsWell = false;
            Fix end = story.EndsWell ? story.Good : story.Bad;
            story.Chance = story.EndsWell ? Fix.One : Fix.Zero;
            if (deal && story.EndsWell)
            {
                // The world draws up the deal at this price, and that is the news.
                c.Value = ValueNow(c, today);
                Write(c, story, kind.GoodEnd, today);
                Agreed.Add(c);
                return;
            }
            Tell(c, story, story.EndsWell ? kind.GoodEnd : kind.BadEnd, before, today, news);
            Settle(c, story, end, deal ? StoryEffect.Outlook : kind.Effect, today);
        }

        /// <summary>The second of two rivals gains when the first one loses.</summary>
        private void Follow(Company c, Story story, GameDate today)
        {
            Company? first = At(story.Rival);
            Story? lead = first?.Story;
            bool still = lead != null && lead.Rival == c.Listing && lead.Kind == story.Kind && first!.State == CompanyState.Listed;
            if (still && lead!.Lines.Count > story.Lines.Count) CopyLine(story, lead);
            if (still)
            {
                story.Chance = Fix.One - lead!.Chance;
                if (!lead.IsOver) return;
                if (lead.Chance == Fix.Zero || lead.Chance == Fix.One)
                {
                    Settle(c, story, story.Factor, StoryKind(story.Kind)!.Effect, today);
                    return;
                }
            }
            Settle(c, story, story.Factor, StoryEffect.Outlook, today);
        }

        private static void CopyLine(Story story, Story lead)
        {
            for (int i = story.Lines.Count; i < lead.Lines.Count; i++) story.Lines.Add(new StoryLine { Date = lead.Lines[i].Date, Text = lead.Lines[i].Text });
        }

        /// <summary>The story is over. What it did to the price turns into something lasting about the company.</summary>
        private void Settle(Company c, Story story, Fix end, StoryEffect effect, GameDate today)
        {
            long before = ValueNow(c, today);
            Fix lasting = FixMath.Ln(end);
            story.IsOver = true;
            if (effect == StoryEffect.Growth)
            {
                c.TrueGrowth += lasting * GrowthFade;
                c.SeenGrowth += lasting * GrowthFade;
            }
            else if (effect == StoryEffect.Sales)
            {
                c.TrueTrend *= end;
                c.SeenTrend *= end;
            }
            if (!c.InCourt) c.Outlook += FixMath.Ln(Fix.Ratio(before, ValueNow(c, today)));
        }

        /// <summary>A company that is bought or bankrupt has no story any more.</summary>
        private static void Drop(Company c)
        {
            if (c.Story != null) c.Story.IsOver = true;
        }

        // ---- Headlines -------------------------------------------------------------------------------------

        private void Tell(Company c, Story story, List<string> texts, Fix before, GameDate today, List<CompanyNews> news)
        {
            string text = Write(c, story, texts, today);
            news.Add(new CompanyNews(c.Listing, CompanyNewsKind.Story, story.Factor / before - Fix.One, text));
        }

        /// <summary>Picks one that this story has not used yet, if there is one.</summary>
        private string Write(Company c, Story story, List<string> texts, GameDate today)
        {
            int first = (int)_stories.NextBelow(texts.Count);
            string text = "";
            for (int i = 0; i < texts.Count; i++)
            {
                text = Named(texts[(first + i) % texts.Count], c.Settings.Name, story.Rival < 0 ? "" : At(story.Rival)!.Settings.Name);
                if (!story.Lines.Exists(line => line.Text == text)) break;
            }
            story.Lines.Add(new StoryLine { Date = today, Text = text });
            return text;
        }

        private static string Named(string text, string name, string other) => text.Replace("{0}", name).Replace("{1}", other).Replace("s's ", "s' ");

        /// <summary>What people say about a craze that begins or ends, or null to use the plain words.</summary>
        private string? CrazeText(Company c, bool begins)
        {
            List<string>? texts = begins ? _settings.Stories?.CrazeBegins : _settings.Stories?.CrazeEnds;
            return texts == null || texts.Count == 0 ? null : Named(texts[(int)_stories.NextBelow(texts.Count)], c.Settings.Name, "");
        }

        // ---- Why a price moved -----------------------------------------------------------------------------

        private Fix _closeMarket;
        private readonly Fix[] _closeSectors = new Fix[12];

        private static readonly string[] SectorShares =
        {
            "", "technology", "media", "shop and leisure", "food and household", "energy", "bank and insurance", "health care", "industrial", "raw material", "real estate", "utility",
        };

        /// <summary>What goes before "companies" or "shares" for a line of business.</summary>
        public static string WordsFor(Sector sector) => SectorShares[(int)sector];

        private static readonly string[] Hopeful =
        {
            "Traders grow more hopeful about {0}. It rises {1}", "{0} gains {1} as more investors like its plans", "{0} rises {1}. Several analysts have kind words for it", "Investors warm to {0}, which climbs {1}",
        };
        private static readonly string[] Gloomy =
        {
            "Traders lose faith in {0}. It falls {1}", "{0} drops {1} as investors doubt its plans", "{0} falls {1}. Several analysts sound worried about it", "Investors turn away from {0}, which slips {1}",
        };
        private static readonly string[] Buyers = { "{0} rises {1} without any news. There are more buyers than sellers", "Large orders to buy lift {0} by {1}. Nobody says why" };
        private static readonly string[] Sellers = { "{0} falls {1} without any news. There are more sellers than buyers", "Large orders to sell push {0} down {1}. Nobody says why" };

        /// <summary>One line that says why a share moved so far since yesterday's close, for a day without news about it.</summary>
        /// <param name="fresh">True while the share is new on the exchange.</param>
        public string WhyMoved(Company c, Fix move, bool fresh)
        {
            string size = " " + (move < Fix.Zero ? -move : move).ToDecimal().ToString("0%", System.Globalization.CultureInfo.InvariantCulture).Replace(" ", ""), name = c.Settings.Name;
            Fix heat = c.Heat - c.CloseHeat, sector = _sectorMoods[(int)c.Settings.Sector] + _eventSectors[(int)c.Settings.Sector] - _closeSectors[(int)c.Settings.Sector], market = c.Settings.Beta * (_marketMood + _eventMarket - _closeMarket);
            bool up = move > Fix.Zero;
            if (Explains(heat, move)) return name + (up ? " climbs another" + size + " as the craze goes on" : " loses" + size + " as people lose interest");
            if (Explains(sector, move)) return name + (up ? " rises" : " falls") + size + " together with other " + SectorShares[(int)c.Settings.Sector] + " shares";
            if (Explains(market, move)) return name + (up ? " rises" : " falls") + size + ". It swings further than the whole market, which " + (up ? "rises" : "falls") + " too";
            if (fresh) return name + (up ? " rises" : " falls") + size + " while its new shares find their price";
            string[] texts = Explains(c.Outlook + c.Mood - c.CloseFeeling, move) ? up ? Hopeful : Gloomy : up ? Buyers : Sellers;
            return texts[(int)_stories.NextBelow(texts.Length)].Replace("{0}", name).Replace("{1}", size.Trim());
        }

        private static bool Explains(Fix part, Fix move) => move > Fix.Zero ? part * Fix.FromInt(2) >= move : part * Fix.FromInt(2) <= move;

        /// <summary>After the close: tomorrow's moves are measured from here.</summary>
        public void RememberClose()
        {
            _closeMarket = _marketMood + _eventMarket;
            for (int i = 0; i < _closeSectors.Length; i++) _closeSectors[i] = _sectorMoods[i] + _eventSectors[i];
            foreach (Company c in _companies)
            {
                c.CloseHeat = c.Heat;
                c.CloseFeeling = c.Outlook + c.Mood;
            }
        }

        private void SyncStories(StateSync s)
        {
            // A game saved before there were stories starts with none under way.
            if (s.Value("tells_stories", true)) s.Group("story_random", _stories.Sync);
            _closeMarket = s.Value("close_market", _closeMarket);
            for (int i = 0; i < _closeSectors.Length; i++) _closeSectors[i] = s.Value("close_sector_" + i, _closeSectors[i]);
        }
    }
}
