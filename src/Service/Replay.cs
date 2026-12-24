using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Macro;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>A run written down as its seed and commands. Replaying it must give the same final state.</summary>
    public sealed class Replay
    {
        public const int Format = 1;

        private readonly List<LoggedCommand> _commands;

        private Replay(ulong seed, string eraId, string contentVersion, int engineVersion, long endTick, ulong finalHash, List<LoggedCommand> commands)
        {
            Seed = seed;
            EraId = eraId;
            ContentVersion = contentVersion;
            EngineVersion = engineVersion;
            EndTick = endTick;
            FinalHash = finalHash;
            _commands = commands;
        }

        public ulong Seed { get; }
        public string EraId { get; }
        public string ContentVersion { get; }
        public int EngineVersion { get; }
        public long EndTick { get; }
        public ulong FinalHash { get; }
        public IReadOnlyList<LoggedCommand> Commands => _commands;

        public static Replay Record(GameWorld world) => new Replay(world.Seed, world.Settings.EraId, world.Settings.ContentVersion,
            GameWorld.EngineVersion, world.CurrentTick, world.StateHash(), new List<LoggedCommand>(world.Log));

        /// <summary>Plays the run again and compares every outcome.</summary>
        public ReplayOutcome Run(WorldSettings settings)
        {
            if (EngineVersion != GameWorld.EngineVersion)
                return ReplayOutcome.Failed("This replay needs engine version " + EngineVersion + ", but this is version " + GameWorld.EngineVersion + ".");
            if (EraId != settings.EraId || ContentVersion != settings.ContentVersion)
                return ReplayOutcome.Failed("This replay needs era pack " + EraId + " " + ContentVersion + ", but " + settings.EraId + " " + settings.ContentVersion + " was loaded.");

            var world = new GameWorld(Seed, settings);
            for (int i = 0; i < _commands.Count; i++)
            {
                LoggedCommand expected = _commands[i];
                if (expected.Tick < world.CurrentTick || expected.Tick > EndTick)
                    return ReplayOutcome.Failed("Command " + i + " is out of time order.");
                while (world.CurrentTick < expected.Tick) world.Tick();
                CommandResult result = world.Submit(expected.Actor, expected.Number, expected.Command);
                if (result.LogIndex != i || result.Code != expected.Code || world.Log[i].Chain != expected.Chain)
                    return ReplayOutcome.Failed("Command " + i + " (" + expected.Command.Kind + ") gave a different result.");
                world.TakeEvents();
            }
            while (world.CurrentTick < EndTick) world.Tick();
            ulong hash = world.StateHash();
            return hash == FinalHash
                ? new ReplayOutcome(true, "The replay matched.", hash)
                : new ReplayOutcome(false, "The final state differs: expected " + Hex(FinalHash) + " but got " + Hex(hash) + ".", hash);
        }

        public string ToJson()
        {
            var commands = new JArray();
            foreach (LoggedCommand entry in _commands)
            {
                commands.Add(new JObject
                {
                    ["tick"] = entry.Tick,
                    ["actor"] = entry.Actor.Value,
                    ["number"] = entry.Number,
                    ["kind"] = entry.Command.Kind,
                    ["data"] = Write(entry.Command),
                    ["code"] = (int)entry.Code,
                    ["chain"] = Hex(entry.Chain),
                });
            }
            return new JObject
            {
                ["format"] = Format,
                ["seed"] = Hex(Seed),
                ["era"] = EraId,
                ["content_version"] = ContentVersion,
                ["engine_version"] = EngineVersion,
                ["end_tick"] = EndTick,
                ["final_hash"] = Hex(FinalHash),
                ["commands"] = commands,
            }.ToString(Formatting.Indented);
        }

        /// <summary>Reads a replay, or throws <see cref="InvalidDataException"/> if it is damaged.</summary>
        public static Replay FromJson(string json)
        {
            try
            {
                JObject root = JObject.Parse(json);
                int format = (int)Need(root, "format");
                if (format != Format) throw new InvalidDataException("Replay format " + format + " is not supported.");
                var commands = new List<LoggedCommand>();
                foreach (JToken item in (JArray)Need(root, "commands"))
                {
                    var entry = (JObject)item;
                    commands.Add(new LoggedCommand((long)Need(entry, "tick"), new ActorId((long)Need(entry, "actor")), (long)Need(entry, "number"),
                        Read((string)Need(entry, "kind")!, (JObject)Need(entry, "data")), (CommandCode)(int)Need(entry, "code"), FromHex(Need(entry, "chain"))));
                }
                return new Replay(FromHex(Need(root, "seed")), (string)Need(root, "era")!, (string)Need(root, "content_version")!,
                    (int)Need(root, "engine_version"), (long)Need(root, "end_tick"), FromHex(Need(root, "final_hash")), commands);
            }
            catch (Exception error) when (error is JsonException || error is FormatException || error is InvalidCastException
                || error is ArgumentException || error is OverflowException)
            {
                throw new InvalidDataException("The replay file is damaged: " + error.Message, error);
            }
        }

        private static JObject Write(Command command)
        {
            switch (command)
            {
                case TransferMoney c: return new JObject { ["from"] = c.From.Value, ["to"] = c.To.Value, ["cents"] = c.Amount.Cents };
                case SetBaseRate c: return new JObject { ["rate"] = c.Rate.Raw };
                case SetRatePolicy c: return new JObject { ["automatic"] = c.Automatic };
                case TriggerMacroShock c: return new JObject { ["shock"] = (int)c.Shock, ["size"] = c.Size.Raw };
                default: throw new NotSupportedException("Command " + command.Kind + " has no replay format.");
            }
        }

        private static Command Read(string kind, JObject data)
        {
            switch (kind)
            {
                case "transfer_money":
                    return new TransferMoney(new AccountId((int)Need(data, "from")), new AccountId((int)Need(data, "to")), Money.FromCents((long)Need(data, "cents")));
                case "set_base_rate": return new SetBaseRate(Fix.FromRaw((long)Need(data, "rate")));
                case "set_rate_policy": return new SetRatePolicy((bool)Need(data, "automatic"));
                case "trigger_macro_shock": return new TriggerMacroShock((MacroShockKind)(int)Need(data, "shock"), Fix.FromRaw((long)Need(data, "size")));
                default: throw new InvalidDataException("The replay holds an unknown command: " + kind + ".");
            }
        }

        private static JToken Need(JObject source, string field) =>
            source[field] ?? throw new InvalidDataException("The replay file is damaged: \"" + field + "\" is missing.");

        private static string Hex(ulong value) => value.ToString("x16", CultureInfo.InvariantCulture);

        private static ulong FromHex(JToken token) =>
            ulong.Parse((string)token!, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
    }

    public readonly struct ReplayOutcome
    {
        public readonly bool Matched;
        public readonly string Message;
        public readonly ulong FinalHash;

        public ReplayOutcome(bool matched, string message, ulong finalHash)
        {
            Matched = matched;
            Message = message;
            FinalHash = finalHash;
        }

        internal static ReplayOutcome Failed(string message) => new ReplayOutcome(false, message, 0);
    }
}
