using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Turns the command log into JSON and back, for replays and saves.</summary>
    internal static class CommandLog
    {
        public static JArray Write(IEnumerable<LoggedCommand> log)
        {
            var list = new JArray();
            foreach (LoggedCommand entry in log)
            {
                var data = new JObject();
                entry.Command.Sync(new JsonStateWriter(data));
                list.Add(new JObject
                {
                    ["tick"] = entry.Tick,
                    ["actor"] = entry.Actor.Value,
                    ["number"] = entry.Number,
                    ["kind"] = entry.Command.Kind,
                    ["data"] = data,
                    ["code"] = (int)entry.Code,
                    ["chain"] = Hex(entry.Chain),
                });
            }
            return list;
        }

        public static List<LoggedCommand> Read(JArray list)
        {
            var log = new List<LoggedCommand>();
            foreach (JToken item in list)
            {
                var entry = (JObject)item;
                string kind = (string)Need(entry, "kind")!;
                Command command = Command.Create(kind) ?? throw new InvalidDataException("It holds an unknown action: " + kind + ".");
                command.Sync(new JsonStateReader((JObject)Need(entry, "data")));
                log.Add(new LoggedCommand((long)Need(entry, "tick"), new ActorId((long)Need(entry, "actor")), (long)Need(entry, "number"),
                    command, (CommandCode)(int)Need(entry, "code"), FromHex(Need(entry, "chain"))));
            }
            return log;
        }

        public static JToken Need(JObject source, string field) =>
            source[field] ?? throw new InvalidDataException("\"" + field + "\" is missing.");

        public static string Hex(ulong value) => value.ToString("x16", CultureInfo.InvariantCulture);

        public static ulong FromHex(JToken token) =>
            ulong.Parse((string)token!, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
    }
}
