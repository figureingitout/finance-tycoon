using System;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Life;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Property;
using Tycoon.Sim.Tax;

namespace Tycoon.Sim.World
{
    /// <summary>Everything needed to start a world, apart from the seed and the player's choices. Built from an era pack.</summary>
    public sealed class WorldSettings
    {
        public WorldSettings(string eraId, string contentVersion, GameDate start, MacroSettings macro, LifeSettings life, TaxRules tax, GoodsPlan? goods = null, FirmsSettings? firms = null,
            CompaniesSettings? companies = null, AssetsSettings? assets = null, LaunchesSettings? launches = null, MapSettings? map = null, BanksSettings? banks = null, ContractsSettings? contracts = null, RichSettings? rich = null, FamilySettings? family = null, EventsSettings? events = null, RivalsSettings? rivals = null, ChoicesSettings? choices = null, ThingsSettings? things = null, InvestorsSettings? investors = null, CasinoSettings? casinos = null, CoinsSettings? coins = null, GiantsSettings? giants = null, GivingSettings? giving = null, ChallengesSettings? challenges = null)
        {
            EraId = eraId ?? throw new ArgumentNullException(nameof(eraId));
            ContentVersion = contentVersion ?? throw new ArgumentNullException(nameof(contentVersion));
            Start = start;
            Macro = macro ?? throw new ArgumentNullException(nameof(macro));
            Life = life ?? throw new ArgumentNullException(nameof(life));
            Tax = tax ?? throw new ArgumentNullException(nameof(tax));
            Goods = goods;
            Firms = firms;
            Companies = companies;
            Assets = assets;
            Launches = launches;
            Map = map;
            Banks = banks;
            Contracts = contracts;
            Coins = coins;
            Rich = rich;
            Family = family;
            Events = events;
            Rivals = rivals;
            Choices = choices;
            Things = things;
            Investors = investors;
            Casinos = casinos;
            Giants = giants;
            Giving = giving;
            Challenges = challenges;
        }

        public string EraId { get; }
        public string ContentVersion { get; }
        public GameDate Start { get; }
        public MacroSettings Macro { get; }
        public LifeSettings Life { get; }
        public TaxRules Tax { get; }

        /// <summary>The goods and their markets, or null for a world without them.</summary>
        public GoodsPlan? Goods { get; }

        /// <summary>The kinds of private business, or null for a world without them. They need goods.</summary>
        public FirmsSettings? Firms { get; }

        /// <summary>The listed companies, or null for a world without a stock market.</summary>
        public CompaniesSettings? Companies { get; }

        /// <summary>The funds and bonds, or null for a market of shares only.</summary>
        public AssetsSettings? Assets { get; }

        /// <summary>Companies that join the stock market later, or null for a market where none do.</summary>
        public LaunchesSettings? Launches { get; }

        /// <summary>Cities and what stands in them, or null for a world without property.</summary>
        public MapSettings? Map { get; }

        /// <summary>Banks and the rules for them, or null for a world where only "everyone else" lends.</summary>
        public BanksSettings? Banks { get; }

        /// <summary>Futures and currencies, or null for a market without them. They need goods, companies and funds.</summary>
        public ContractsSettings? Contracts { get; }

        /// <summary>Null in an era without crypto.</summary>
        public CoinsSettings? Coins { get; }

        /// <summary>The richest people in the world, or null for a world without a rich list. They need companies.</summary>
        public RichSettings? Rich { get; }

        /// <summary>Partners, children and growing old, or null for a world where everybody stays alone.</summary>
        public FamilySettings? Family { get; }

        /// <summary>Recessions, booms and everything else that happens to the whole world, or null for a world where only the economy makes its own slumps.</summary>
        public EventsSettings? Events { get; }

        /// <summary>People who race the player, or null for a world without them. They need a rich list for their names.</summary>
        public RivalsSettings? Rivals { get; }

        /// <summary>Things that happen to the player and ask for an answer, or null for a world without them. They need a rich list for their names.</summary>
        public ChoicesSettings? Choices { get; }

        /// <summary>Boats, cars and other fancy things to buy, or null for a world without them.</summary>
        public ThingsSettings? Things { get; }

        /// <summary>Private investors and hedge funds, or null for a market where only the large traders deal. They need companies.</summary>
        public InvestorsSettings? Investors { get; }
        /// <summary>Casinos to bet in, or null for a world without them.</summary>
        public CasinoSettings? Casinos { get; }

        /// <summary>Projects that take years, or null for a world without them. They need a map.</summary>
        public GiantsSettings? Giants { get; }

        /// <summary>Hospitals, schools and other places to give to, or null for a world where nobody gives and nobody remembers. They need a map.</summary>
        public GivingSettings? Giving { get; }

        /// <summary>Runs with a hard beginning or narrow rules, or null for a world without them.</summary>
        public ChallengesSettings? Challenges { get; }

        /// <summary>Only the economy and people, for tests of a hundred years of life.</summary>
        public WorldSettings OnlyPeople() => new WorldSettings(EraId, ContentVersion, Start, Macro, Life, Tax, family: Family, things: Things, casinos: Casinos, challenges: Challenges);

        /// <summary>The economy, people and banks, for long tests of banks.</summary>
        public WorldSettings OnlyBanks() => new WorldSettings(EraId, ContentVersion, Start, Macro, Life, Tax, banks: Banks, family: Family);

        /// <summary>The same world without a stock market, but with everybody in it and everything that happens to the player, for long tests of choices.</summary>
        public WorldSettings OnlyStories() => new WorldSettings(EraId, ContentVersion, Start, Macro, Life, Tax, Goods, Firms, map: Map, banks: Banks, rich: Rich, family: Family, events: Events, rivals: Rivals, choices: Choices, things: Things, casinos: Casinos, giants: Giants, giving: Giving, challenges: Challenges);

        /// <summary>The economy, people, goods, cities and giant projects, for long tests of those projects.</summary>
        public WorldSettings OnlyGiants() => new WorldSettings(EraId, ContentVersion, Start, Macro, Life, Tax, Goods, map: Map, family: Family, things: Things, giants: Giants);

        /// <summary>The same world without a stock market. Long tests of everything else run much faster on it.</summary>
        public WorldSettings WithoutMarket() => new WorldSettings(EraId, ContentVersion, Start, Macro, Life, Tax, Goods, Firms, map: Map, banks: Banks, family: Family, events: Events, casinos: Casinos, giants: Giants, giving: Giving, challenges: Challenges);
    }
}
