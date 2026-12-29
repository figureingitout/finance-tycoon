using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>A run written down as its seed and commands. Replaying it must give the same final state.</summary>
    public sealed class Replay
    {
        public const int Format = 2;

        private readonly List<LoggedCommand> _commands;

        private Replay(ulong seed, RunRules rules, string eraId, string contentVersion, int engineVersion, long endTick, int endMinute, ulong finalHash, List<LoggedCommand> commands)
        {
            Seed = seed;
            Rules = rules;
            EraId = eraId;
            ContentVersion = contentVersion;
            EngineVersion = engineVersion;
            EndTick = endTick;
            EndMinute = endMinute;
            FinalHash = finalHash;
            _commands = commands;
        }

        public ulong Seed { get; }
        public RunRules Rules { get; }
        public string EraId { get; }
        public string ContentVersion { get; }
        public int EngineVersion { get; }
        public long EndTick { get; }
        public int EndMinute { get; }
        public ulong FinalHash { get; }
        public IReadOnlyList<LoggedCommand> Commands => _commands;

        public static Replay Record(GameWorld world) => new Replay(world.Seed, world.Rules, world.Settings.EraId, world.Settings.ContentVersion,
            GameWorld.EngineVersion, world.CurrentTick, world.Minute, world.StateHash(), new List<LoggedCommand>(world.Log));

        /// <summary>Plays the run again and compares every outcome.</summary>
        public ReplayOutcome Run(WorldSettings settings)
        {
            if (EngineVersion != GameWorld.EngineVersion)
                return ReplayOutcome.Failed("This replay needs engine version " + EngineVersion + ", but this is version " + GameWorld.EngineVersion + ".");
            if (EraId != settings.EraId || ContentVersion != settings.ContentVersion)
                return ReplayOutcome.Failed("This replay needs era pack " + EraId + " " + ContentVersion + ", but " + settings.EraId + " " + settings.ContentVersion + " was loaded.");

            var world = new GameWorld(Seed, settings, Rules);
            for (int i = 0; i < _commands.Count; i++)
            {
                LoggedCommand expected = _commands[i];
                if (expected.Tick < world.CurrentTick || expected.Tick > EndTick)
                    return ReplayOutcome.Failed("Command " + i + " is out of time order.");
                while (world.CurrentTick < expected.Tick) world.Tick();
                if (expected.Minute < world.Minute) return ReplayOutcome.Failed("Command " + i + " is out of time order.");
                world.PassMinutes(expected.Minute - world.Minute);
                CommandResult result = world.Submit(expected.Actor, expected.Number, expected.Command);
                if (result.LogIndex != i || result.Code != expected.Code || world.Log[i].Chain != expected.Chain)
                    return ReplayOutcome.Failed("Command " + i + " (" + expected.Command.Kind + ") gave a different result.");
                world.TakeEvents();
            }
            while (world.CurrentTick < EndTick) world.Tick();
            if (EndMinute > world.Minute) world.PassMinutes(EndMinute - world.Minute);
            ulong hash = world.StateHash();
            return hash == FinalHash
                ? new ReplayOutcome(true, "The replay matched.", hash)
                : new ReplayOutcome(false, "The final state differs: expected " + CommandLog.Hex(FinalHash) + " but got " + CommandLog.Hex(hash) + ".", hash);
        }

        public string ToJson()
        {
            var rules = new JObject();
            Rules.Copy().Sync(new JsonStateWriter(rules));
            return new JObject
            {
                ["format"] = Format,
                ["seed"] = CommandLog.Hex(Seed),
                ["rules"] = rules,
                ["era"] = EraId,
                ["content_version"] = ContentVersion,
                ["engine_version"] = EngineVersion,
                ["end_tick"] = EndTick,
                ["end_minute"] = EndMinute,
                ["final_hash"] = CommandLog.Hex(FinalHash),
                ["commands"] = CommandLog.Write(_commands),
            }.ToString(Formatting.Indented);
        }

        /// <summary>Reads a replay, or throws <see cref="InvalidDataException"/> if it is damaged.</summary>
        public static Replay FromJson(string json)
        {
            try
            {
                JObject root = JObject.Parse(json);
                int format = (int)CommandLog.Need(root, "format");
                if (format != Format) throw new InvalidDataException("Replay format " + format + " is not supported.");
                var rules = new RunRules();
                rules.Sync(new JsonStateReader((JObject)CommandLog.Need(root, "rules")));
                string? problem = rules.Problem();
                if (problem != null) throw new InvalidDataException("The replay file is damaged: " + problem);
                List<LoggedCommand> commands = CommandLog.Read((JArray)CommandLog.Need(root, "commands"));
                return new Replay(CommandLog.FromHex(CommandLog.Need(root, "seed")), rules, (string)CommandLog.Need(root, "era")!, (string)CommandLog.Need(root, "content_version")!,
                    (int)CommandLog.Need(root, "engine_version"), (long)CommandLog.Need(root, "end_tick"), (int?)root["end_minute"] ?? 0, CommandLog.FromHex(CommandLog.Need(root, "final_hash")), commands);
            }
            catch (Exception error) when (error is JsonException || error is FormatException || error is InvalidCastException
                || error is ArgumentException || error is OverflowException)
            {
                throw new InvalidDataException("The replay file is damaged: " + error.Message, error);
            }
        }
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
