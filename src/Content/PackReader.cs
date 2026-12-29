using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Tycoon.Sim.Core;

namespace Tycoon.Content
{
    /// <summary>One thing wrong with a pack: where it is and how to fix it.</summary>
    public readonly struct PackProblem
    {
        public readonly string File;
        public readonly int Line;
        public readonly string Message;

        public PackProblem(string file, int line, string message)
        {
            File = file;
            Line = line;
            Message = message;
        }

        public override string ToString() => Line > 0 ? File + " line " + Line + ": " + Message : File + ": " + Message;
    }

    /// <summary>Thrown when a pack is not safe to load. Lists every problem, not only the first.</summary>
    public sealed class PackException : Exception
    {
        public PackException(IReadOnlyList<PackProblem> problems)
            : base("The content pack was not loaded.\n" + string.Join("\n", problems))
        {
            Problems = problems;
        }

        public IReadOnlyList<PackProblem> Problems { get; }
    }

    /// <summary>Where pack files come from: a folder on a PC, or files bundled in the app.</summary>
    public interface IPackFiles
    {
        /// <summary>Returns null if the file does not exist.</summary>
        string? Read(string name);
    }

    public sealed class FolderPackFiles : IPackFiles
    {
        private readonly string _folder;

        public FolderPackFiles(string folder) { _folder = folder; }

        public string? Read(string name)
        {
            string path = Path.Combine(_folder, name);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
    }

    /// <summary>Reads one JSON object, checks each field as it is used, and reports fields nobody asked for.</summary>
    internal sealed class FieldReader
    {
        private readonly string _file;
        private readonly string _path;
        private readonly JObject _object;
        private readonly List<PackProblem> _problems;
        private readonly bool _plain;
        private readonly HashSet<string> _used = new HashSet<string>(StringComparer.Ordinal);

        private FieldReader(string file, string path, JObject source, List<PackProblem> problems, bool plain = false)
        {
            _plain = plain;
            _file = file;
            _path = path;
            _object = source;
            _problems = problems;
        }

        /// <param name="plain">For files that players write. Problems then name only the column, the value and the limit.</param>
        public static FieldReader? Open(IPackFiles files, string name, List<PackProblem> problems, bool plain = false)
        {
            string? text;
            try
            {
                text = files.Read(name);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                problems.Add(new PackProblem(name, 0, "the file could not be read: " + error.Message));
                return null;
            }
            if (text == null)
            {
                problems.Add(new PackProblem(name, 0, "the file is missing"));
                return null;
            }
            try
            {
                using var reader = new JsonTextReader(new StringReader(text))
                {
                    FloatParseHandling = FloatParseHandling.Decimal,
                    DateParseHandling = DateParseHandling.None,
                    MaxDepth = 32,
                };
                var settings = new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error };
                JToken root = JToken.ReadFrom(reader, settings);
                if (reader.Read()) throw new JsonReaderException("there is extra text after the end", "", reader.LineNumber, reader.LinePosition, null);
                if (root is JObject found) return new FieldReader(name, "", found, problems, plain);
                problems.Add(new PackProblem(name, 1, "the file must hold one { ... } object"));
            }
            catch (JsonReaderException error)
            {
                problems.Add(new PackProblem(name, error.LineNumber, "not valid JSON: " + error.Message));
            }
            catch (OverflowException)
            {
                problems.Add(new PackProblem(name, 0, "a number is too large"));
            }
            return null;
        }

        public FieldReader? Section(string field)
        {
            JToken? token = Take(field);
            if (token == null) return null;
            if (token is JObject found) return new FieldReader(_file, Full(field) + ".", found, _problems, _plain);
            Report(token, field, "must be a group in { }");
            return null;
        }

        public bool Has(string field)
        {
            _used.Add(field);
            return _object[field] != null;
        }

        /// <summary>A list of { } groups.</summary>
        public List<FieldReader> Items(string field, int fewest, int most)
        {
            var items = new List<FieldReader>();
            JToken? token = Take(field);
            if (token == null) return items;
            if (!(token is JArray array))
            {
                Report(token, field, "must be a list in [ ]");
                return items;
            }
            if (array.Count < fewest || array.Count > most) Report(token, field, "must have from " + fewest + " to " + most + " entries, but has " + array.Count);
            for (int i = 0; i < array.Count; i++)
            {
                if (array[i] is JObject found) items.Add(new FieldReader(_file, Full(field) + "[" + i + "].", found, _problems, _plain));
                else Report(array[i], field, "must hold only { } groups");
            }
            return items;
        }

        /// <summary>The names used inside this group, in order.</summary>
        public List<string> Names()
        {
            var names = new List<string>();
            foreach (JProperty property in _object.Properties()) names.Add(property.Name);
            return names;
        }

        public bool Flag(string field)
        {
            JToken? token = Take(field);
            if (token == null) return false;
            if (token.Type == JTokenType.Boolean) return token.Value<bool>();
            Report(token, field, "must be true or false");
            return false;
        }

        /// <summary>An ID, which must be new in <paramref name="seen"/>.</summary>
        public string NewId(string field, ICollection<string> seen)
        {
            string id = Text(field);
            if (id.Length == 0) return id;
            if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-z][a-z0-9_]{0,39}$"))
                Problem(field, "must be 1 to 40 lowercase letters, numbers or underscores, starting with a letter");
            else if (seen.Contains(id)) Problem(field, "is \"" + id + "\", which is already used above");
            else seen.Add(id);
            return id;
        }

        public string Text(string field)
        {
            JToken? token = Take(field);
            if (token == null) return "";
            if (token.Type == JTokenType.String && token.Value<string>()!.Trim().Length > 0) return token.Value<string>()!;
            Report(token, field, "must be text in quotes and not empty");
            return "";
        }

        public int WholeNumber(string field, int low, int high)
        {
            JToken? token = Take(field);
            if (token == null) return low;
            decimal? value = Number(token, field);
            if (value == null) return low;
            if (decimal.Truncate(value.Value) != value.Value)
            {
                Report(token, field, "must be a whole number");
                return low;
            }
            return InRange(token, field, value.Value, low, high) ? (int)value.Value : low;
        }

        /// <summary>A list of at least one text.</summary>
        public List<string> Texts(string field)
        {
            var texts = new List<string>();
            JToken? token = Take(field);
            if (token == null) return texts;
            if (!(token is JArray array) || array.Count == 0)
            {
                Report(token, field, "must be a list in [ ] with at least one text");
                return texts;
            }
            foreach (JToken item in array)
            {
                if (item.Type == JTokenType.String) texts.Add(item.Value<string>()!);
                else Report(item, field, "must hold only text in quotes");
            }
            return texts;
        }

        /// <summary>A list of whole numbers, each larger than the one before unless <paramref name="rising"/> is off.</summary>
        public List<int> WholeNumbers(string field, int fewest, int most, int low, int high, bool rising = true)
        {
            var numbers = new List<int>();
            JToken? token = Take(field);
            if (token == null) return numbers;
            if (!(token is JArray array) || array.Count < fewest || array.Count > most)
            {
                Report(token, field, "must be a list in [ ] with from " + fewest + " to " + most + " numbers");
                return numbers;
            }
            foreach (JToken item in array)
            {
                decimal? value = Number(item, field);
                if (value == null || !InRange(item, field, value.Value, low, high)) continue;
                if (decimal.Truncate(value.Value) != value.Value || (rising && numbers.Count > 0 && value.Value <= numbers[numbers.Count - 1])) Report(item, field, "must hold whole numbers" + (rising ? " in rising order" : ""));
                else numbers.Add((int)value.Value);
            }
            return numbers;
        }

        public Fix Rate(string field, decimal low, decimal high)
        {
            JToken? token = Take(field);
            if (token == null) return Fix.Zero;
            decimal? value = Number(token, field);
            if (value == null || !InRange(token, field, value.Value, low, high)) return Fix.Zero;
            if (Fix.TryFromDecimal(value.Value, out Fix result)) return result;
            Report(token, field, "has more than nine decimals");
            return Fix.Zero;
        }

        /// <summary>A list of exactly this many numbers.</summary>
        public List<Fix> Rates(string field, int count, decimal low, decimal high)
        {
            var rates = new List<Fix>();
            JToken? token = Take(field);
            if (token == null) return rates;
            if (!(token is JArray array) || array.Count != count)
            {
                Report(token, field, "must be a list in [ ] with " + count + " numbers");
                return rates;
            }
            foreach (JToken item in array)
            {
                decimal? value = Number(item, field);
                Fix result = Fix.Zero;
                if (value != null && InRange(item, field, value.Value, low, high) && !Fix.TryFromDecimal(value.Value, out result)) Report(item, field, "has more than nine decimals");
                rates.Add(result);
            }
            return rates;
        }

        public Money Amount(string field, decimal low, decimal high)
        {
            JToken? token = Take(field);
            if (token == null) return Money.Zero;
            decimal? value = Number(token, field);
            if (value == null || !InRange(token, field, value.Value, low, high)) return Money.Zero;
            decimal cents = value.Value * 100;
            if (decimal.Truncate(cents) == cents) return Money.FromCents((long)cents);
            Report(token, field, "has more than two decimals");
            return Money.Zero;
        }

        public GameDate Date(string field)
        {
            JToken? token = Take(field);
            GameDate fallback = GameDate.Of(2000, 1, 1);
            if (token == null) return fallback;
            string text = token.Type == JTokenType.String ? token.Value<string>()! : "";
            string[] parts = text.Split('-');
            if (text.Length == 10 && parts.Length == 3
                && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int year)
                && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int month)
                && int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int day)
                && year >= 1800 && year <= 2200 && GameDate.IsValid(year, month, day))
                return GameDate.Of(year, month, day);
            Report(token, field, "must be a real date between 1800 and 2200, written like \"2027-01-01\"");
            return fallback;
        }

        public void Problem(string field, string message)
        {
            JToken token = _object[field] ?? _object;
            Report(token, field, message);
        }

        /// <summary>Call after reading every field. Catches typos such as "base_rte".</summary>
        public void RejectUnknownFields()
        {
            foreach (JProperty property in _object.Properties())
            {
                if (!_used.Contains(property.Name)) Report(property, property.Name, "is not a field this file can have; check the spelling or remove it");
            }
        }

        private JToken? Take(string field)
        {
            _used.Add(field);
            JToken? token = _object[field];
            if (token == null) Report(_object, field, "is missing");
            return token;
        }

        private decimal? Number(JToken token, string field)
        {
            if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float)
            {
                try { return token.Value<decimal>(); }
                catch (OverflowException) { }
            }
            Report(token, field, "must be a number without quotes");
            return null;
        }

        private bool InRange(JToken token, string field, decimal value, decimal low, decimal high)
        {
            if (value >= low && value <= high) return true;
            if (_plain)
            {
                Report(token, field, string.Format(CultureInfo.InvariantCulture, value > high ? "{0:0.#########} is above the {1:0.#########} limit" : "{0:0.#########} is below the lowest allowed, {1:0.#########}", value, value > high ? high : low));
                return false;
            }
            Report(token, field, string.Format(CultureInfo.InvariantCulture, "is {0:0.#########}, but must be from {1:0.#########} to {2:0.#########}", value, low, high));
            return false;
        }

        private void Report(JToken token, string field, string message)
        {
            int line = ((IJsonLineInfo)token).HasLineInfo() ? ((IJsonLineInfo)token).LineNumber : 0;
            _problems.Add(new PackProblem(_file, line, (_plain ? field : "\"" + Full(field) + "\"") + " " + message));
        }

        private string Full(string field) => _path + field;
    }
}
