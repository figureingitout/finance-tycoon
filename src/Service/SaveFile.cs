using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Tycoon.Content;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Tax;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>How two saves of the same run relate.</summary>
    public enum SaveOrder
    {
        Same = 0,

        /// <summary>The first continues from the second.</summary>
        FirstIsNewer = 1,
        SecondIsNewer = 2,

        /// <summary>Both moved on separately, so only the player can choose.</summary>
        Diverged = 3,
        DifferentRuns = 4,
    }

    /// <summary>The part of a save shown in lists. It can be read without loading the game.</summary>
    public sealed class SaveHeader
    {
        public string RunId = "";
        public string PlayerName = "";
        public GameMode Mode;
        public string EraId = "";
        public string EraName = "";
        public ulong Seed;
        public GameDate GameDate;
        public Money NetWorth;
        public long PlayMilliseconds;

        /// <summary>What the run is for in a few words, such as "10 years". Empty for runs without a goal.</summary>
        public string Goal = "";

        /// <summary>From the device's clock, in milliseconds since 1970. Shown to the player, never used to decide which save is newer.</summary>
        public long SavedAt;

        /// <summary>How many times each device has saved this run. This is what tells a newer copy from a separate one.</summary>
        public SortedDictionary<string, long> Devices { get; } = new SortedDictionary<string, long>(StringComparer.Ordinal);

        public static SaveOrder Compare(SaveHeader a, SaveHeader b)
        {
            if (a.RunId != b.RunId) return SaveOrder.DifferentRuns;
            bool aAhead = HasMore(a, b), bAhead = HasMore(b, a);
            return aAhead && bAhead ? SaveOrder.Diverged : aAhead ? SaveOrder.FirstIsNewer : bAhead ? SaveOrder.SecondIsNewer : SaveOrder.Same;
        }

        /// <summary>
        /// Makes this copy newer than another copy of the same run, once the player has chosen to keep this one.
        /// </summary>
        internal void Outrank(SaveHeader other, string device)
        {
            foreach (KeyValuePair<string, long> item in other.Devices)
            {
                if (!Devices.TryGetValue(item.Key, out long mine) || mine < item.Value) Devices[item.Key] = item.Value;
            }
            Devices.TryGetValue(device, out long count);
            Devices[device] = count + 1;
        }

        /// <summary>Turns this copy into a run of its own, so that it can sit beside the original.</summary>
        internal void BecomeSeparateRun() => RunId = Guid.NewGuid().ToString("N");

        private static bool HasMore(SaveHeader a, SaveHeader b)
        {
            foreach (KeyValuePair<string, long> item in a.Devices)
            {
                if (!b.Devices.TryGetValue(item.Key, out long other) || other < item.Value) return true;
            }
            return false;
        }

        internal JObject ToJson()
        {
            var devices = new JObject();
            foreach (KeyValuePair<string, long> item in Devices) devices[item.Key] = item.Value;
            return new JObject
            {
                ["run"] = RunId,
                ["player"] = PlayerName,
                ["mode"] = (int)Mode,
                ["era"] = EraId,
                ["era_name"] = EraName,
                ["seed"] = CommandLog.Hex(Seed),
                ["game_date"] = GameDate.DayNumber,
                ["net_worth"] = NetWorth.Cents,
                ["play_ms"] = PlayMilliseconds,
                ["goal"] = Goal,
                ["saved_at"] = SavedAt,
                ["devices"] = devices,
            };
        }

        internal static SaveHeader FromJson(JObject json)
        {
            var header = new SaveHeader
            {
                RunId = (string)CommandLog.Need(json, "run")!,
                PlayerName = (string)CommandLog.Need(json, "player")!,
                Mode = (GameMode)(int)CommandLog.Need(json, "mode"),
                EraId = (string)CommandLog.Need(json, "era")!,
                EraName = (string)CommandLog.Need(json, "era_name")!,
                Seed = CommandLog.FromHex(CommandLog.Need(json, "seed")),
                GameDate = GameDate.FromDayNumber((long)CommandLog.Need(json, "game_date")),
                NetWorth = Money.FromCents((long)CommandLog.Need(json, "net_worth")),
                PlayMilliseconds = (long)CommandLog.Need(json, "play_ms"),
                Goal = (string?)json["goal"] ?? "", // Saves from before goals do not say.
                SavedAt = (long)CommandLog.Need(json, "saved_at"),
            };
            foreach (JProperty item in ((JObject)CommandLog.Need(json, "devices")).Properties()) header.Devices[item.Name] = (long)item.Value;
            return header;
        }
    }

    /// <summary>
    /// One saved game: a line with a checksum, a readable line about the run, and the compressed game. The whole
    /// command log is kept, so any save can also be replayed to find a bug.
    /// </summary>
    public sealed class SaveFile
    {
        /// <summary>Raise this when the layout changes, and add a step to <see cref="SaveMigrations"/>.</summary>
        public const int Format = 43;

        private const string Mark = "TYCOON-SAVE";
        private readonly JObject _body;
        private readonly List<PackLater> _later;

        private SaveFile(SaveHeader header, JObject body, List<PackLater> later)
        {
            Header = header;
            _body = body;
            _later = later;
        }

        /// <summary>The state with every row of numbers in place.</summary>
        private JObject Body
        {
            get
            {
                lock (_later)
                {
                    foreach (PackLater row in _later) row.Pack();
                    _later.Clear();
                }
                return _body;
            }
        }

        public SaveHeader Header { get; }

        private static readonly Version FirstWithRightLender = new Version(0, 28, 0), FirstWithFairRatings = new Version(0, 33, 0);

        internal bool CatchUp => (bool)CommandLog.Need(Body, "catch_up");

        internal static SaveFile Create(SaveHeader header, GameWorld world, RunRecord record, bool catchUp)
        {
            var looksBack = new JObject();
            record.Sync(new JsonStateWriter(looksBack));
            var rules = new JObject();
            world.Rules.Copy().Sync(new JsonStateWriter(rules));
            var state = new JObject();
            var later = new List<PackLater>();
            world.Sync(new JsonStateWriter(state, later));
            return new SaveFile(header, new JObject
            {
                ["engine_version"] = GameWorld.EngineVersion,
                ["content_version"] = world.Settings.ContentVersion,
                ["seed"] = CommandLog.Hex(world.Seed),
                ["catch_up"] = catchUp,
                ["rules"] = rules,
                ["state"] = state,
                ["log"] = CommandLog.Write(world.Log),
                ["record"] = looksBack,
                ["state_hash"] = CommandLog.Hex(world.StateHash()),
            }, later);
        }

        /// <summary>Rebuilds the game. Throws <see cref="InvalidDataException"/> with a plain reason if it cannot.</summary>
        internal GameWorld Restore(EraPack pack)
        {
            if (pack.Id != Header.EraId) throw new InvalidDataException("This save needs the era " + Header.EraName + ".");
            return Restore(pack.Settings);
        }

        internal GameWorld Restore(WorldSettings settings)
        {
            return Guard(() =>
            {
                var rules = new RunRules();
                rules.Sync(new JsonStateReader((JObject)CommandLog.Need(Body, "rules")));
                GameWorld world = GameWorld.Load(CommandLog.FromHex(CommandLog.Need(Body, "seed")), settings, rules,
                    new JsonStateReader((JObject)CommandLog.Need(Body, "state")), CommandLog.Read((JArray)CommandLog.Need(Body, "log")));

                // The fingerprint only compares within one version, because it covers the version numbers too.
                bool sameVersion = (int)CommandLog.Need(Body, "engine_version") == GameWorld.EngineVersion
                    && (string)CommandLog.Need(Body, "content_version")! == settings.ContentVersion;
                if (sameVersion && world.StateHash() != CommandLog.FromHex(CommandLog.Need(Body, "state_hash")))
                    throw new InvalidDataException("the loaded game does not match its fingerprint.");
                if (Version.TryParse((string)CommandLog.Need(Body, "content_version")!, out Version made))
                {
                    if (made < FirstWithRightLender) world.MakeGoodForWrongLender();
                    if (made < FirstWithFairRatings && world.HasMarket) world.Companies.RateAnew(world.Today);
                }
                if (world.LedgerSum() != Money.Zero) throw new InvalidDataException("the money in it does not add up.");
                return world;
            });
        }

        /// <summary>Net worth by day, news and trade notes.</summary>
        internal RunRecord RestoreRecord() => Guard(() =>
        {
            var record = new RunRecord();
            record.Sync(new JsonStateReader((JObject)CommandLog.Need(Body, "record")));
            return record;
        });

        public byte[] ToBytes()
        {
            using var content = new MemoryStream();
            byte[] header = Encoding.UTF8.GetBytes(Header.ToJson().ToString(Formatting.None) + "\n");
            content.Write(header, 0, header.Length);
            using (var zip = new GZipStream(content, CompressionLevel.Fastest, true))
            using (var text = new StreamWriter(zip, new UTF8Encoding(false)))
            using (var json = new JsonTextWriter(text))
            {
                Body.WriteTo(json);
            }
            byte[] rest = content.ToArray();
            byte[] first = Encoding.ASCII.GetBytes(Mark + " " + Format + " " + Checksum(rest, 0) + "\n");
            var all = new byte[first.Length + rest.Length];
            first.CopyTo(all, 0);
            rest.CopyTo(all, first.Length);
            return all;
        }

        /// <summary>Reads and checks a save. Throws <see cref="InvalidDataException"/> with a plain reason if it is not usable.</summary>
        public static SaveFile FromBytes(byte[] bytes) => Guard(() =>
        {
            SaveHeader header = Open(bytes, out int format, out JObject headerJson, out int bodyStart);
            using var zip = new GZipStream(new MemoryStream(bytes, bodyStart, bytes.Length - bodyStart), CompressionMode.Decompress);
            using var json = new JsonTextReader(new StreamReader(zip, Encoding.UTF8)) { DateParseHandling = DateParseHandling.None };
            JObject body = JObject.Load(json);
            if (format != Format)
            {
                SaveMigrations.Run(format, headerJson, body);
                CommandLog.Renew((JArray)CommandLog.Need(body, "log"));
                header = SaveHeader.FromJson(headerJson);
            }
            return new SaveFile(header, body, new List<PackLater>());
        });

        /// <summary>Checks the whole file but reads only the line about the run.</summary>
        public static SaveHeader ReadHeader(byte[] bytes) => Guard(() => Open(bytes, out _, out _, out _));

        internal static bool IsFromNewerVersion(byte[] bytes)
        {
            int end = Array.IndexOf(bytes, (byte)'\n');
            string[] first = end < 0 || end > 200 ? Array.Empty<string>() : Encoding.ASCII.GetString(bytes, 0, end).Split(' ');
            return first.Length == 3 && first[0] == Mark && int.TryParse(first[1], out int format) && format > Format;
        }

        private static SaveHeader Open(byte[] bytes, out int format, out JObject headerJson, out int bodyStart)
        {
            int firstEnd = Array.IndexOf(bytes, (byte)'\n');
            string[] first = firstEnd < 0 || firstEnd > 200 ? Array.Empty<string>() : Encoding.ASCII.GetString(bytes, 0, firstEnd).Split(' ');
            if (first.Length != 3 || first[0] != Mark || !int.TryParse(first[1], out format) || format < 1)
                throw new InvalidDataException("it is not a save from this game.");
            if (format > Format) throw new InvalidDataException("it was made by a newer version of the game. Update the game to open it.");
            if (Checksum(bytes, firstEnd + 1) != first[2]) throw new InvalidDataException("some of it is missing or was changed.");
            int secondEnd = Array.IndexOf(bytes, (byte)'\n', firstEnd + 1);
            if (secondEnd < 0) throw new InvalidDataException("it is incomplete.");
            headerJson = JObject.Parse(Encoding.UTF8.GetString(bytes, firstEnd + 1, secondEnd - firstEnd - 1));
            bodyStart = secondEnd + 1;
            return SaveHeader.FromJson(headerJson);
        }

        private static string Checksum(byte[] bytes, int from)
        {
            using SHA256 sha = SHA256.Create();
            var text = new StringBuilder(64);
            foreach (byte part in sha.ComputeHash(bytes, from, bytes.Length - from)) text.Append(part.ToString("x2"));
            return text.ToString();
        }

        /// <summary>Anything wrong inside the file becomes one kind of error with a reason that can be shown.</summary>
        private static T Guard<T>(Func<T> read)
        {
            try
            {
                return read();
            }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException("This save cannot be opened: " + error.Message, error);
            }
            catch (Exception error) when (error is JsonException || error is FormatException || error is InvalidCastException
                || error is ArgumentException || error is OverflowException || error is IOException)
            {
                throw new InvalidDataException("This save cannot be opened: " + error.Message, error);
            }
        }
    }

    /// <summary>Brings old saves up to date, one version at a time.</summary>
    internal static class SaveMigrations
    {
        private static readonly (string Old, string New)[] PlacesSince19 =
        {
            ("New Yarrow", "New York"), ("Beanhaven", "Boston"), ("Libertyford", "Philadelphia"), ("Crabmoor", "Baltimore"), ("Hampstrand", "The Hamptons"),
            ("Ivyborough", "New Haven"), ("Windychester", "Chicago"), ("Motorwick", "Detroit"), ("Twinford", "Minneapolis"), ("Girderford", "Pittsburgh"),
            ("Lakeminster", "Cleveland"), ("Maplemouth", "Washington"), ("Flamingrove", "Miami"), ("Oilhurst", "Houston"), ("Spurridge", "Dallas"),
            ("Twangville", "Nashville"), ("Bayoumere", "New Orleans"), ("Kudzuford", "Atlanta"), ("Los Anglers", "Los Angeles"), ("Fogminster", "San Francisco"),
            ("Drizzlemouth", "Seattle"), ("Neonmere", "Las Vegas"), ("Highmile", "Denver"), ("Cactusford", "Phoenix"), ("Northland", "the Midwest"),
            ("Eastmark", "the Northeast"), ("Southmere", "the South"), ("Westvale", "the West"),
        };

        private static readonly (string Old, string New)[] NamesSince18 =
        {
            ("Peach", "Medlarine"), ("Orinoco", "Okavine"), ("Oakshire Holdings", "Yewminster Holdings"), ("Goldenfry", "Crispindle"),
            ("Moonbean Coffee", "Mugmarrow Coffee"), ("Palisade Defense", "Bulwarren Defense"), ("Hopalong Rides", "Hitchwren Rides"),
            ("Ledgerloom", "Tallowdesk"), ("Vaultcoin Exchange", "Coffermint Exchange"), ("Sunspan Energy", "Solwhistle Energy"),
            ("Cinderpeak Games", "Emberquoll Games"), ("Harborlight Property Trust", "Quaymantle Property Trust"),
        };

        /// <summary>Step 0 turns format 1 into format 2, step 1 turns format 2 into format 3, and so on.</summary>
        internal static readonly Action<JObject, JObject>[] Steps =
        {
            // Format 1 had no stock market. One opens when the save is loaded.
            (header, body) => ((JObject)CommandLog.Need(body, "state"))["market"] = new JObject { ["open"] = 0 },

            // Format 2 kept no record to look back on, and no share was ever in a craze. Both start now.
            (header, body) =>
            {
                body["record"] = new JObject
                {
                    ["days"] = "", ["day_worth"] = "", ["months"] = "", ["month_worth"] = "",
                    ["yours"] = new JArray(), ["economy"] = new JArray(), ["companies"] = new JArray(), ["notes"] = new JArray(), ["order_notes"] = new JArray(),
                };
                if (!(CommandLog.Need((JObject)CommandLog.Need(body, "state"), "market")["companies"] is JObject market)) return;
                foreach (JToken company in CommandLog.Need(market, "companies")) company["heat"] = company["heat_speed"] = 0;
            },

            // Format 3 had plain debts and no credit file. Each debt becomes an account that began the day the
            // run did, because nobody wrote down another day.
            (header, body) => AddCredit((JObject)CommandLog.Need(body, "state")),

            // Format 4 had no goods and no private businesses. Both open when the save is loaded.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                state["goods"] = new JObject { ["open"] = 0 };
                state["firms"] = new JObject { ["open"] = 0 };
                foreach (JToken person in CommandLog.Need((JObject)CommandLog.Need(state, "life"), "people")) person["business_hours"] = 0;
                foreach (JToken file in CommandLog.Need((JObject)CommandLog.Need(state, "tax"), "files")) file["year"]!["passed_profit"] = 0;
                if (!(CommandLog.Need(state, "market")["companies"] is JObject market)) return;
                foreach (JToken company in CommandLog.Need(market, "companies"))
                    company["buys_at"] = company["sells_at"] = company["buys_sum"] = company["sells_sum"] = company["price_days"] = 0;
            },

            // Format 5 moved goods between regions at once, and nobody could keep any. Routes start out empty.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                state["storage"] = new JObject { ["open"] = 0 };
                if (CommandLog.Need(state, "goods") is JObject goods && goods["goods"] is JArray list)
                {
                    goods["freight"] = new JObject { ["open"] = 0 };
                    foreach (JToken good in list) good["kept"] = 0;
                }
                if (!(CommandLog.Need(state, "firms")["firms"] is JArray firms)) return;
                foreach (JToken firm in firms)
                {
                    firm["on_the_way"] = firm["booked"] = 0;
                    foreach (JToken stock in CommandLog.Need((JObject)firm, "stocks")) stock["coming"] = 0;
                }
            },

            // Format 6 had one place on the exchange for each company, in the same order, and none ever left.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                CommandLog.Need(state, "macro")["hired"] = CommandLog.Need(state, "firms")["laid_off"] = 0;
                if (CommandLog.Need(state, "firms")["firms"] is JArray firms) foreach (JToken firm in firms) { firm["new_until"] = firm["launch_from"] = 0; firm["staff_counted"] = -1; }
                if (!(CommandLog.Need(state, "market")["companies"] is JObject market)) return;
                int count = 0;
                foreach (JToken company in CommandLog.Need(market, "companies"))
                {
                    company["listing"] = company["number"] = count++;
                    company["own_settings"] = company["state"] = company["ends"] = company["paid_per_share"] = 0;
                    company["buyer"] = company["founder"] = company["boss"] = -1;
                    foreach (string added in new[] { "has_plan", "automatic", "quiet_quarters", "loss_quarters", "new_cash", "last_issue", "stake", "offer_price", "offer_part" }) company[added] = 0;
                    company["best"] = new JArray();
                }
                foreach (JToken account in CommandLog.Need((JObject)state["market"]!["broker"]!, "accounts")) account["set_aside"] = 0;
                market["joined"] = count;
                market["hired"] = 0;
                market["gone"] = new JArray();
                state["market"]!["deals"] = new JObject { ["open"] = 0 };
            },

            // Format 7 had no map, so everybody rented, and nobody built anything. The map opens when the save is loaded.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                if (CommandLog.Need(state, "firms")["firms"] is JArray firms)
                {
                    state["firms"]!["last_job"] = 0;
                    state["firms"]!["jobs"] = new JArray();
                    foreach (JToken firm in firms) firm["job_margin"] = Fix.Ratio(8, 100).Raw;
                }
                state["estate"] = new JObject { ["open"] = 0 };
                if (CommandLog.Need(state, "market")["companies"] is JObject market)
                {
                    foreach (string list in new[] { "companies", "gone" })
                        foreach (JToken company in CommandLog.Need(market, list)) company["leases"] = company["sold_property"] = 0;
                }
                foreach (JToken person in CommandLog.Need((JObject)CommandLog.Need(state, "life"), "people"))
                {
                    person["home_lot"] = -1;
                    person["home_comfort"] = 0;
                }
            },

            // Format 8 had a Central Bank that only set rates, and no company could go to court. It opens its books when the save is loaded.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                state["reserve"] = new JObject { ["open"] = 0 };
                JToken macro = CommandLog.Need(state, "macro");
                macro["extra_bonds"] = macro["bond_goal"] = 0;
                foreach (JToken person in CommandLog.Need((JObject)CommandLog.Need(state, "life"), "people")) person["credit"]!["correction"] = 0;
                if (CommandLog.Need(state, "firms")["firms"] is JArray firms)
                {
                    foreach (JToken firm in firms) firm["emergency"] = firm["emergency_rate"] = firm["emergency_payment"] = 0;
                    foreach (JToken job in CommandLog.Need((JObject)state["firms"]!, "jobs")) job["is_resumed"] = job["from"] = 0;
                }
                if (!(CommandLog.Need(state, "market")["companies"] is JObject market)) return;
                foreach (string list in new[] { "companies", "gone" })
                    foreach (JToken company in CommandLog.Need(market, list))
                    {
                        foreach (JToken statement in CommandLog.Need((JObject)company, "statements")) statement["one_time"] = 0;
                        foreach (JToken statement in CommandLog.Need((JObject)company, "waiting")) statement["one_time"] = 0;
                        foreach (string added in new[] { "emergency", "emergency_rate", "emergency_part", "damage", "court_until", "court_value", "last_case", "last_rescue" }) company[added] = 0;
                    }
            },

            // Format 9 had no banks. They open when the save is loaded.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                state["banks"] = new JObject { ["open"] = 0 };
                if (CommandLog.Need(state, "reserve")["stakes"] is JArray stakes) foreach (JToken stake in stakes) stake["bank"] = 0;
            },

            // Format 10 had no futures or currencies. They are listed when the save is loaded.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                if (!(CommandLog.Need(state, "market")["companies"] is JObject)) return;
                state["market"]!["contracts"] = new JObject { ["open"] = 0 };
                foreach (JToken account in CommandLog.Need((JObject)state["market"]!["broker"]!, "accounts")) account["contracts"] = new JArray();
            },

            // Format 11 had no stories. The first ones begin in the days after loading.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                if (!(CommandLog.Need(state, "market")["companies"] is JObject market)) return;
                market["tells_stories"] = 0;
                market["close_market"] = market["market_mood"];
                for (int i = 0; i < 12; i++) market["close_sector_" + i] = market["sector_mood_" + i];
                foreach (string list in new[] { "companies", "gone" })
                    foreach (JToken company in CommandLog.Need(market, list))
                    {
                        company["close_heat"] = company["heat"];
                        company["close_feeling"] = (long)company["outlook"]! + (long)company["mood"]!;
                        company["last_news"] = 0;
                        company["story"] = new JArray();
                    }
            },

            // Format 12 had no rich list, and goals were never looked at. The list opens when the save is loaded.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                state["rich"] = new JObject { ["open"] = 0 };
                state["goal"] = new JObject { ["held_days"] = 0, ["is_done"] = 0, ["done_on"] = 0, ["worth"] = 0, ["place"] = 0 };

                // Managers either changed the plan by themselves or did nothing, and took over after a quiet year. Now they can ask.
                foreach ((string place, string list) in new[] { ("firms", "firms"), ("banks", "banks") })
                {
                    if (!(CommandLog.Need(state, place)[list] is JArray all)) continue;
                    foreach (JToken item in all)
                    {
                        // Managers used to take over by themselves, so every owner is asked from now on.
                        bool owned = (long)item["owner"]! != (place == "firms" ? -1 : 0);
                        item["control"] = (int)(!owned && (long)item["automatic"]! == 1 ? PlanControl.Manager : PlanControl.Asks);
                        item["has_idea"] = 0;
                        item["idea"] = item["plan"]!.DeepClone();
                        item[place == "firms" ? "idea_site" : "idea_branches"] = 0;
                        ((JObject)item).Remove("automatic");
                        ((JObject)item).Remove("quiet_quarters");
                    }
                }
                if (CommandLog.Need(state, "market")["companies"] is JObject market)
                    foreach (string list in new[] { "companies", "gone" }) foreach (JToken company in CommandLog.Need(market, list)) ((JObject)company).Remove("quiet_quarters");
                body["record"]!["marks"] = new JObject
                {
                    ["year"] = 0, ["days_in_year"] = 0, ["profit_before"] = 0, ["invested"] = 0, ["has_fallen"] = 0, ["in_recession"] = 0, ["worth_before"] = -1, ["worth"] = 0, ["best_worth"] = 0, ["best_worth_on"] = 0,
                    ["best_year"] = 0, ["best_profit"] = 0, ["best_property"] = 0, ["best_bank"] = 0, ["owed_once"] = 0, ["beat_recession"] = 0, ["recovered"] = 0, ["result_seen"] = 0, ["earned"] = new JArray(),
                };
            },

            // Format 13 had no families, and nobody grew old. Everybody starts out alone when the save is loaded, and aging stays off.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                state["family"] = new JObject { ["open"] = 0 };
                CommandLog.Need(state, "goal")["ended_early"] = 0;
                CommandLog.Need(body, "rules")["aging"] = 0;
                foreach (JToken person in CommandLog.Need((JObject)CommandLog.Need(state, "life"), "people"))
                    foreach (string added in new[] { "family_hours", "family_comfort", "family_costs", "is_minor", "is_gone" }) person[added] = 0;
                JToken rules = CommandLog.Need((JObject)CommandLog.Need(state, "tax"), "rules");
                rules["estate"] = Fix.Ratio(40, 100).Raw;
                rules["estate_exemption"] = Money.FromUnits(15_480_000).Cents;
                rules["gift_allowance"] = Money.FromUnits(20_000).Cents;
            },

            // Format 14 had no businesses that own something. Every business belonged to a person, and every order was their own.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                var firms = (JObject)CommandLog.Need(state, "firms");
                if (firms["firms"] is JArray list)
                    foreach (JToken firm in list)
                    {
                        firm["parent"] = 0;
                        firm["trust"] = -1;
                        firm["brokerage"] = -1;
                        firm["gain_losses"] = 0;
                        AddInvestments(firm["current"]!);
                        foreach (JToken report in CommandLog.Need((JObject)firm, "reports")) AddInvestments(report);
                    }

                // It did not know who is a man and who a woman either. Names the game had picked tell it, and the player is asked for the rest.
                CommandLog.Need(body, "rules")["gender"] = (int)Gender.Unknown;
                if (CommandLog.Need(state, "family")["families"] is JArray families)
                    foreach (JToken family in families)
                    {
                        family["gender"] = (int)Gender.Unknown;
                        family["expected_boy"] = family["expected_girl"] = family["expected_name"];
                        foreach (string people in new[] { "relatives", "candidates" })
                            foreach (JToken item in CommandLog.Need((JObject)family, people))
                                item["gender"] = (int)(Array.IndexOf(MenIn14, (string)item["name"]!) >= 0 ? Gender.Man : Array.IndexOf(WomenIn14, (string)item["name"]!) >= 0 ? Gender.Woman : Gender.Unknown);
                    }
                foreach (JToken entry in CommandLog.Need(body, "log"))
                {
                    switch ((string)entry["kind"]!)
                    {
                        case "place_order":
                        case "cancel_order":
                        case "make_offer":
                            entry["data"]!["firm"] = 0;
                            break;
                        case "buy_firm":
                        case "found_firm":
                            entry["data"]!["parent"] = 0;
                            break;
                        case "plan_child":
                            entry["data"]!["boy_name"] = entry["data"]!["girl_name"] = entry["data"]!["name"];
                            break;
                    }
                }
            },

            // Format 15 had no world events, and the economy made its own slumps. A game without surprises stays without events.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                state["events"] = new JObject { ["open"] = 0 };
                JToken rules = CommandLog.Need(body, "rules");
                rules["world_events"] = rules["surprises"];
                if (CommandLog.Need(state, "estate")["market"] is JObject market)
                    foreach (JToken city in CommandLog.Need(market, "cities")) city["liked"] = 0;
            },

            // Format 16 had no price alerts.
            (header, body) => CommandLog.Need(body, "record")["alerts"] = new JObject { ["last"] = 0, ["list"] = new JArray() },

            // Twelve companies got new names after format 17. The player's own notes and actions stay as they were written.
            (header, body) =>
            {
                Rename(CommandLog.Need(body, "state"), NamesSince18);
                var record = (JObject)CommandLog.Need(body, "record");
                foreach (string part in new[] { "companies", "yours", "economy" }) Rename(CommandLog.Need(record, part), NamesSince18);

                // Buildings could not be upgraded.
                var state = (JObject)CommandLog.Need(body, "state");
                if (CommandLog.Need(state, "estate")["holdings"] is JArray lots)
                    foreach (JToken lot in lots) lot["extra_floors"] = lot["extras"] = lot["renovating"] = 0;
                if (CommandLog.Need(state, "firms")["jobs"] is JArray jobs)
                    foreach (JToken job in jobs) job["work"] = job["goal"] = job["first"] = 0;
            },

            // Format 18 had an invented country, and nobody lived in a certain city. New cities open when the map is loaded, and
            // everyone gets a home city then.
            (header, body) =>
            {
                Rename(CommandLog.Need(body, "state"), PlacesSince19);
                var record = (JObject)CommandLog.Need(body, "record");
                foreach (string part in new[] { "companies", "yours", "economy" }) Rename(CommandLog.Need(record, part), PlacesSince19);
                CommandLog.Need(body, "rules")["city"] = "";
                var state = (JObject)CommandLog.Need(body, "state");
                state["offices"] = new JObject { ["offices"] = new JArray() };

                // Building goes three times as fast now, also where the work has begun.
                if (CommandLog.Need(state, "firms")["jobs"] is JArray jobs)
                    foreach (JToken job in jobs)
                    {
                        job["usual_days"] = Math.Max(3, ((int)job["usual_days"]! + 1) / 3);
                        job["pace"] = 0;
                    }

                // A lot could have only one job.
                foreach (JToken entry in CommandLog.Need(body, "log"))
                    if ((string)entry["kind"]! == "choose_builder") entry["data"]!["job"] = 0;
                foreach (JToken person in CommandLog.Need((JObject)CommandLog.Need(state, "life"), "people"))
                {
                    person["city"] = -1;
                    person["free_move"] = person["missed_days"] = person["days_away"] = 0;
                    person["trip"] = new JObject { ["city"] = -1, ["way"] = 0, ["left"] = 0, ["arrives"] = 0, ["turns_back"] = 0, ["home"] = 0 };
                }
                foreach (JToken file in CommandLog.Need((JObject)CommandLog.Need(state, "tax"), "files")) file["local_share"] = file["year"]!["local_share"] = Fix.One.Raw;
                if (CommandLog.Need(state, "estate")["holdings"] is JArray lots)
                    foreach (JToken lot in lots) lot["has_office"] = lot["by_office"] = 0;
            },

            // Format 19 kept no list of lots to look at again.
            (header, body) => CommandLog.Need(body, "record")["saved_lots"] = "",

            // Format 20 had a market that opened at 9 AM and closed at 5 PM, and charts without five-minute candles.
            (header, body) =>
            {
                TradeAroundTheClock((JObject)CommandLog.Need(body, "state"));
                CommandLog.Need(body, "record")["pinned"] = "";

                // Orders could not carry a stop-loss and a profit target.
                foreach (JToken entry in CommandLog.Need(body, "log"))
                    if ((string)entry["kind"]! == "place_order") entry["data"]!["exit_stop"] = entry["data"]!["exit_target"] = 0;

                // Time always goes on from here, slowly while the app is closed. Whoever does not want that turns it off again.
                body["catch_up"] = true;
            },

            // Format 21 had no chart of half hours, no share swung more than usual because of news, and makers did not remember it.
            (header, body) => AddHalfHours((JObject)CommandLog.Need((JObject)CommandLog.Need(body, "state"), "market")),

            // Format 22 had long rows of numbers in bytes and candles one by one. Both can still be read as they are.
            (header, body) => { },

            // Format 23 had no names on roofs and no reviews of the years.
            (header, body) =>
            {
                CommandLog.Need(body, "record")["signs"] = "";
                CommandLog.Need(body, "record")["book"] = new JObject { ["years"] = new JArray(), ["seen"] = 0, ["open"] = 0 };
            },

            // Format 24 had no rivals. The first one shows up when the save is loaded and a month begins.
            (header, body) => ((JObject)CommandLog.Need(body, "state"))["rivals"] = new JObject { ["open"] = 0 },

            // Format 25 had no stories to decide and no weekly goals. Both begin when the save is loaded.
            (header, body) =>
            {
                ((JObject)CommandLog.Need(body, "state"))["choices"] = new JObject { ["open"] = 0 };
                ((JObject)CommandLog.Need(body, "record"))["weekly"] = new JObject
                {
                    ["week"] = -1, ["counted_week"] = -1, ["picked"] = "", ["skipped"] = 0, ["drawn"] = 0, ["done_this_week"] = 0, ["done_ever"] = 0, ["streak"] = 0, ["best_streak"] = 0, ["offers"] = "", ["lately"] = "", ["titles"] = "",
                    ["state"] = new JObject { ["from"] = 0, ["to"] = 0, ["picked_at"] = 0, ["last_order"] = 0, ["subject"] = -1, ["name"] = "", ["seen"] = "" },
                };
            },

            // Format 26 had no boats, cars and other fancy things. The shops open when the save is loaded.
            (header, body) => ((JObject)CommandLog.Need(body, "state"))["things"] = new JObject { ["open"] = 0 },

            // Format 27 had only the nine large traders on the stock market. Private investors and hedge funds join when the save is loaded.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                state["own_funds"] = new JObject { ["last_ended"] = 0, ["funds"] = new JArray() };
                var market = (JObject)CommandLog.Need(state, "market");
                if (market["companies"] is JObject) market["investors"] = new JObject { ["open"] = 0 };
            },

            // In format 28 investors and hedge funds owned no homes and buildings, and nobody noted who made an offer for one.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                state["buyers"] = new JObject { ["open"] = 0 };
                if (CommandLog.Need(state, "estate")["holdings"] is JArray lots)
                    foreach (JToken lot in lots) lot["offer_by"] = 0;
            },

            // Format 29 had one look for each kind of building and no paint. What the player owns stays as it is.
            (header, body) =>
            {
                AddPaint((JObject)CommandLog.Need(body, "state"));
                foreach (JToken entry in (JArray)CommandLog.Need(body, "log")) if ((string?)entry["kind"] == "order_building") CommandLog.Need((JObject)entry, "data")["style"] = 0;
            },

            // Format 30 had no casinos, and no tax on what is won there. They open when the save is loaded.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                state["casino"] = new JObject { ["houses"] = new JObject { ["tables"] = new JArray() }, ["open"] = 0 };
                foreach (JToken file in CommandLog.Need((JObject)CommandLog.Need(state, "tax"), "files")) file["year"]!["winnings"] = 0;
            },

            // Format 31 had casinos without poker.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                if (CommandLog.Need(state, "casino")["guests"] is JArray guests) foreach (JToken guest in guests) guest["at_poker"] = 0;
            },

            // Format 32 had no animals on ranches. All ranches stay as they are, without any.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                state["animals"] = new JObject { ["open"] = 0 };
                if (CommandLog.Need(state, "estate")["holdings"] is JArray lots)
                    foreach (JToken lot in lots)
                    {
                        lot["herds"] = new JArray();
                        foreach (string added in new[] { "herd_earned", "herd_costs", "herd_loss" }) lot[added] = 0;
                    }
            },

            // In format 33 nobody could choose how careful their bank is. All banks keep the plan they have.
            (header, body) =>
            {
                JToken banks = CommandLog.Need((JObject)CommandLog.Need(body, "state"), "banks");
                if (banks["banks"] is JArray all) foreach (JToken bank in all) bank["style"] = 0;
            },

            // Nothing changed in format 35. Its number is kept for the other countries, which are still to come.
            (header, body) => { },

            // Format 35 had no asset managers, and no funds that people made.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                state["managers"] = new JObject { ["last_sold"] = 0, ["managers"] = new JArray() };
                if (!(CommandLog.Need(state, "market")["assets"]?["engine"] is JObject engine)) return;
                engine["made"] = new JArray();
                engine["market_track"] = new JObject { ["last"] = 0, ["paid"] = 0, ["grown"] = Fix.One.Raw };
            },

            // In format 36 casinos stood nowhere, and nobody chose a city for one. They get their places when the save is loaded.
            (header, body) =>
            {
                JToken casino = CommandLog.Need((JObject)CommandLog.Need(body, "state"), "casino");
                if (casino["guests"] != null) casino["map"] = new JObject { ["placed"] = 0, ["grounds"] = new JArray() };
                foreach (JToken entry in (JArray)CommandLog.Need(body, "log")) if ((string?)entry["kind"] == "found_firm") CommandLog.Need((JObject)entry, "data")["city"] = "";
            },

            // Format 37 had eight invented countries. Each became a real one, and what people held in its money stays theirs.
            // Buildings stood in one country only. The other countries and trade with them open when the save is loaded, and nobody has earned anything there yet.
            (header, body) =>
            {
                RenameMoney(body);
                var state = (JObject)CommandLog.Need(body, "state");
                state["trade"] = new JObject { ["open"] = 0 };
                var estate = (JObject)CommandLog.Need(state, "estate");
                if ((bool)CommandLog.Need(estate, "open"))
                {
                    ulong seed = CommandLog.FromHex(CommandLog.Need(body, "seed"));
                    var market = (JObject)CommandLog.Need(estate, "market");
                    estate["random_abroad"] = Stream(seed, "estate abroad");
                    market["random_abroad"] = Stream(seed, "cities abroad");
                    market["economies"] = new JArray();
                }
                var firms = (JObject)CommandLog.Need(state, "firms");
                if ((bool)CommandLog.Need(firms, "open"))
                {
                    firms["random_abroad"] = Stream(CommandLog.FromHex(CommandLog.Need(body, "seed")), "firms abroad");
                    foreach (JToken firm in CommandLog.Need(firms, "firms")) firm["country"] = "";
                }
                foreach (JToken file in CommandLog.Need((JObject)CommandLog.Need(state, "tax"), "files"))
                    foreach (string added in new[] { "abroad_profit", "abroad_profit_tax", "abroad_short_gains", "abroad_long_gains", "abroad_gains_tax" }) file["year"]![added] = 0;
            },

            // Format 38 had no crypto. It is listed when the save is loaded, and nothing before it traded day and night.
            (header, body) =>
            {
                var market = (JObject)CommandLog.Need((JObject)CommandLog.Need(body, "state"), "market");
                if (!(bool)CommandLog.Need(market, "open")) return;
                foreach (JToken listing in (JArray)CommandLog.Need((JObject)CommandLog.Need(market, "exchange"), "listings")) listing["never_closes"] = 0;
                market["coins"] = new JObject { ["open"] = 0 };
                foreach (JToken account in (JArray)CommandLog.Need((JObject)CommandLog.Need(market, "broker"), "accounts")) account["wallet"] = new JArray();
            },

            // Format 39 had no options.
            (header, body) =>
            {
                var market = (JObject)CommandLog.Need((JObject)CommandLog.Need(body, "state"), "market");
                if (!(bool)CommandLog.Need(market, "open")) return;
                var broker = (JObject)CommandLog.Need(market, "broker");
                broker["option_maker"] = -1;
                foreach (JToken account in (JArray)CommandLog.Need(broker, "accounts"))
                {
                    account["options"] = new JArray();
                    account["option_orders"] = new JArray();
                    account["option_history"] = new JArray();
                }
            },

            // Format 40 had no giant projects. They open when the save is loaded.
            (header, body) => ((JObject)CommandLog.Need(body, "state"))["giants"] = new JObject { ["open"] = 0 },

            // In format 41 nobody gave anything away, nobody remembered a deal, and no owner called anybody first.
            (header, body) =>
            {
                var state = (JObject)CommandLog.Need(body, "state");
                state["giving"] = new JObject { ["open"] = 0 };
                if (CommandLog.Need(state, "estate")["leasebacks"] != null) state["estate"]!["calls"] = new JArray();
                var tax = (JObject)CommandLog.Need(state, "tax");
                JToken rules = CommandLog.Need(tax, "rules");
                rules["gift_limit"] = Fix.Ratio(60, 100).Raw;
                rules["gift_floor"] = Fix.Ratio(5, 1_000).Raw;
                rules["gifts_at_most"] = Fix.Ratio(35, 100).Raw;
                rules["gifts_for_all"] = Money.FromUnits(1_000).Cents;
                foreach (JToken file in CommandLog.Need(tax, "files"))
                {
                    JToken year = file["year"]!;
                    year["gifts"] = 0;
                    for (int i = 0; i < TaxYear.YearsToCarry; i++) year["gifts_carried_" + i] = 0;
                }
            },

            // Format 42 had no challenges, so none of its runs is one.
            (header, body) =>
            {
                JToken rules = CommandLog.Need(body, "rules"), goal = CommandLog.Need((JObject)CommandLog.Need(body, "state"), "goal");
                rules["challenge"] = "";
                rules["gold_days"] = rules["silver_days"] = 0;
                goal["loss"] = goal["medal"] = goal["debt"] = goal["firm"] = 0;
            },
        };

        /// <summary>A stream of chance as it is before anything was drawn from it.</summary>
        private static JObject Stream(ulong seed, string name)
        {
            var written = new JObject();
            Rng.ForStream(seed, name).Sync(new JsonStateWriter(written));
            return written;
        }

        private static readonly (string Old, string New)[] MoneySince38 =
        {
            ("Merovane florin", "Euro"), ("Kosaru ryn", "Japanese yen"), ("Albrough sovereign", "British pound"), ("Bergmere thaler", "Swiss franc"),
            ("Corrawind talent", "Australian dollar"), ("Skeldmark crown", "Norwegian krone"), ("Tolvara escoro", "Brazilian real"), ("Ozmara mirra", "Turkish lira"),
            ("Merovane", "Euro area"), ("Kosaru", "Japan"), ("Albrough", "United Kingdom"), ("Bergmere", "Switzerland"),
            ("Corrawind", "Australia"), ("Skeldmark", "Norway"), ("Tolvara", "Brazil"), ("Ozmara", "Turkey"),
        };

        private static readonly Dictionary<string, string> MoneyIdsSince38 = new Dictionary<string, string>
        {
            ["florin"] = "euro", ["ryn"] = "yen", ["sovereign"] = "pound", ["thaler"] = "swiss_franc",
            ["talent"] = "australian_dollar", ["crown"] = "norwegian_krone", ["escoro"] = "brazilian_real", ["mirra"] = "turkish_lira",
        };

        private static void RenameMoney(JObject body)
        {
            Rename(body, MoneySince38);
            foreach (JToken token in new List<JToken>(body.Descendants()))
            {
                // One of the jewels is a crown as well.
                if (token.Parent is JProperty { Name: "kind" or "thing" }) continue;
                if (token.Type == JTokenType.String && MoneyIdsSince38.TryGetValue((string)token!, out string? now)) ((JValue)token).Value = now;
            }
        }

        private static void AddPaint(JObject state)
        {
            JToken estate = CommandLog.Need(state, "estate");
            if (estate["holdings"] is JArray holdings) foreach (JToken holding in holdings) foreach (string added in new[] { "style", "paint", "painting", "next_paint", "painted_on" }) holding[added] = 0;
            JToken firms = CommandLog.Need(state, "firms");
            if (firms["jobs"] is JArray jobs) foreach (JToken job in jobs) job["style"] = 0;
        }

        private static void AddHalfHours(JObject market)
        {
            if (!(bool)CommandLog.Need(market, "open")) return;

            // An empty chart asks the game to begin with the hours of the past week.
            foreach (JToken listing in (JArray)CommandLog.Need((JObject)CommandLog.Need(market, "exchange"), "listings")) CommandLog.Need((JObject)listing, "candles")["halves"] = "";
            CommandLog.Need((JObject)CommandLog.Need(market, "index"), "candles")["halves"] = "";
            var companies = (JObject)CommandLog.Need(market, "companies");
            companies["weather"] = 0;
            companies["market_stir"] = Fix.One.Raw;
            foreach (string list in new[] { "companies", "gone" })
                foreach (JToken company in CommandLog.Need(companies, list)) company["stir"] = Fix.One.Raw;
            CommandLog.Need(market, "traders")["seen"] = "";
        }

        private static void TradeAroundTheClock(JObject state)
        {
            CommandLog.Need(state, "clock")["minute"] = 0;
            var market = (JObject)CommandLog.Need(state, "market");
            if (!(bool)CommandLog.Need(market, "open")) return;
            JToken exchange = CommandLog.Need(market, "exchange");
            exchange["minute"] = 0;
            exchange["pace"] = Fix.One.Raw;
            bool open = (bool)CommandLog.Need((JObject)exchange, "open");
            exchange["open"] = 1;
            foreach (JToken listing in (JArray)CommandLog.Need((JObject)exchange, "listings"))
            {
                // While the market was open, the last closing price was the one from the day before.
                listing["close"] = CommandLog.Need((JObject)listing, open ? "previous_close" : "last").DeepClone();
                CommandLog.Need((JObject)listing, "candles")["fine"] = "";
                listing["hour_start"] = CommandLog.Need((JObject)listing, "last").DeepClone();
                foreach (string added in new[] { "halted", "halted_until", "push", "pushed_from" }) listing[added] = 0;
            }
            CommandLog.Need((JObject)CommandLog.Need(market, "index"), "candles")["fine"] = "";
            foreach (JToken account in CommandLog.Need((JObject)CommandLog.Need(market, "broker"), "accounts"))
                foreach (JToken order in CommandLog.Need((JObject)account, "orders")) order["exit_stop"] = order["exit_target"] = order["exit_of"] = 0;
            foreach (string list in new[] { "companies", "gone" })
                foreach (JToken company in CommandLog.Need((JObject)CommandLog.Need(market, "companies"), list)) company["pull"] = 0;
            CommandLog.Need(market, "traders")["away"] = "";
            market["hours"] = new JObject { ["watched"] = "", ["ahead"] = "", ["react_to"] = "", ["all_react"] = 0, ["all_reached"] = 0, ["mood_reached"] = 0, ["traded_mood"] = CommandLog.Need((JObject)CommandLog.Need(market, "companies"), "market_mood"), ["shares_ahead"] = 0 };
        }

        private static void Rename(JToken part, (string Old, string New)[] names)
        {
            foreach (JToken token in part is JContainer all ? new List<JToken>(all.DescendantsAndSelf()) : new List<JToken> { part })
            {
                if (token.Type != JTokenType.String) continue;
                string text = (string)token!;
                foreach ((string old, string now) in names) text = text.Replace(old, now);
                if (text != (string)token!) ((JValue)token).Value = text;
            }
        }

        private static readonly string[] MenIn14 = { "Ambrose", "Bastian", "Cormac", "Desmond", "Emeka", "Gideon", "Henrik", "Jonas", "Kenji", "Lucian", "Mateo", "Rafael", "Silas", "Victor" };
        private static readonly string[] WomenIn14 = { "Adela", "Anneke", "Beatrix", "Daria", "Elena", "Farida", "Harriet", "Ines", "Leona", "Marguerite", "Nadia", "Oksana", "Priya", "Rosalind", "Tomoko", "Winifred" };

        private static void AddInvestments(JToken report)
        {
            foreach (string added in new[] { "dividends", "gains", "from_owned", "untaxed", "added_investments", "investments" }) report[added] = 0;
        }

        private static void AddCredit(JObject state)
        {
            // Rent and loans were always due every month, so the time played counts as a record of paying.
            long months = Math.Min(36, (long)CommandLog.Need((JObject)CommandLog.Need(state, "clock"), "tick") / GameClock.TicksPerDay / 30);
            foreach (JToken person in CommandLog.Need((JObject)CommandLog.Need(state, "life"), "people"))
            {
                var accounts = new JArray();
                foreach (JToken debt in CommandLog.Need((JObject)person, "debts"))
                {
                    accounts.Add(new JObject
                    {
                        ["number"] = accounts.Count + 1, ["kind"] = (int)((string)debt["name"]! == "Broker debt" ? CreditKind.BrokerDebt : CreditKind.StudentLoan), ["product"] = "", ["name"] = debt["name"],
                        ["opened"] = person["arrived"], ["is_closed"] = 0, ["closed"] = 0, ["balance"] = debt["balance"], ["rate"] = debt["rate"], ["borrowed"] = debt["balance"], ["payment"] = debt["payment"],
                        ["limit"] = 0, ["deposit"] = 0, ["use"] = 0, ["pays_in_full"] = 0, ["statement"] = 0, ["statement_left"] = 0, ["carries"] = 0, ["frozen"] = 0, ["on_time"] = months,
                    });
                }
                int number = accounts.Count;
                foreach (JToken bill in CommandLog.Need((JObject)person, "overdue"))
                {
                    bill["number"] = ++number;
                    bill["account"] = 0;
                }
                person["rent_deposit"] = 0;
                person["credit"] = new JObject
                {
                    ["last_number"] = number, ["months_on_time"] = months, ["paid_this_month"] = 0, ["filing"] = 0, ["accounts"] = accounts,
                    ["marks"] = new JArray(), ["inquiries"] = new JArray(), ["bankruptcies"] = new JArray(), ["scores"] = "",
                };
            }
            foreach (JToken file in CommandLog.Need((JObject)CommandLog.Need(state, "tax"), "files")) file["year"]!["cleared"] = 0;

            if (!(CommandLog.Need(state, "market")["companies"] is JObject market)) return;

            // Zero asks the game to rate the company from its results.
            foreach (JToken company in CommandLog.Need(market, "companies")) company["rating"] = 0;
            foreach (JToken account in CommandLog.Need((JObject)state["market"]!["broker"]!, "accounts"))
            {
                account["spread"] = Fix.Ratio(2, 100).Raw;
                account["closes_all"] = 0;
            }

            // Funds and bonds are listed when the game opens.
            foreach (JToken listing in CommandLog.Need((JObject)state["market"]!["exchange"]!, "listings")) listing["weight"] = 1;
            state["market"]!["assets"] = new JObject { ["open"] = 0 };
        }

        public static void Run(int from, JObject header, JObject body) => Run(Steps, from, header, body);

        internal static void Run(Action<JObject, JObject>[] steps, int from, JObject header, JObject body)
        {
            for (int format = from; format <= steps.Length; format++) steps[format - 1](header, body);
        }
    }
}
