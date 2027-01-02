using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Tycoon.Charts
{
    /// <summary>Everything that can be drawn over a price chart. The numbers are kept on the phone, so they never change.</summary>
    public enum ChartTool
    {
        FirstAverage = 0,
        SecondAverage = 1,
        ThirdAverage = 2,

        /// <summary>Bollinger Bands: an average, with a line above and below it that move apart when the price swings more.</summary>
        Bands = 3,

        /// <summary>What everyone paid on average, with large trades counting for more.</summary>
        Vwap = 4,

        /// <summary>A linear regression channel: the straight line that fits the prices best, and one on each side.</summary>
        Channel = 5,
        VolumeAverage = 6,

        /// <summary>Prices where it turned around before.</summary>
        Levels = 7,

        /// <summary>Small signs where two averages cross and where the price reaches a band.</summary>
        Signs = 8,
    }

    /// <summary>One tool: whether it is on, how many candles it looks at, and how wide or of which kind it is.</summary>
    public readonly struct ToolSetting
    {
        public readonly bool On;

        /// <summary>How many candles. Not every tool has it.</summary>
        public readonly int Length;

        /// <summary>For an average: 1 if new prices count for more. For bands and the channel: how wide, in tenths of a standard deviation.</summary>
        public readonly int Extra;

        public ToolSetting(bool on, int length, int extra)
        {
            On = on;
            Length = length;
            Extra = extra;
        }

        public ToolSetting Turned(bool on) => new ToolSetting(on, Length, Extra);
        public ToolSetting Of(int length) => new ToolSetting(On, length, Extra);
        public ToolSetting With(int extra) => new ToolSetting(On, Length, extra);
    }

    /// <summary>The player's choice of chart tools. Never changes; every change makes a new one.</summary>
    public sealed class ChartTools
    {
        public const int ShortestAverage = 2, LongestAverage = 250, ShortestStudy = 5, Narrowest = 5, Widest = 40;

        private static readonly ToolSetting[] Usual =
        {
            new ToolSetting(true, 10, 0), new ToolSetting(true, 50, 0), new ToolSetting(false, 200, 0), new ToolSetting(true, 20, 20), new ToolSetting(false, 0, 0),
            new ToolSetting(true, 90, 20), new ToolSetting(true, 20, 0), new ToolSetting(false, 0, 0), new ToolSetting(true, 0, 0),
        };

        /// <summary>What everyone starts with.</summary>
        public static readonly ChartTools Default = new ChartTools(Usual);

        private readonly ToolSetting[] _settings;

        private ChartTools(ToolSetting[] settings) => _settings = settings;

        public static int Count => Usual.Length;
        public ToolSetting this[ChartTool tool] => _settings[(int)tool];
        public bool Shows(ChartTool tool) => _settings[(int)tool].On;

        public ChartTools With(ChartTool tool, ToolSetting setting)
        {
            var changed = (ToolSetting[])_settings.Clone();
            changed[(int)tool] = Fit(tool, setting);
            return new ChartTools(changed);
        }

        public static bool IsAverage(ChartTool tool) => tool <= ChartTool.ThirdAverage;
        public static bool HasLength(ChartTool tool) => IsAverage(tool) || tool == ChartTool.Bands || tool == ChartTool.Channel || tool == ChartTool.VolumeAverage;
        public static bool HasWidth(ChartTool tool) => tool == ChartTool.Bands || tool == ChartTool.Channel;

        private static ToolSetting Fit(ChartTool tool, ToolSetting setting)
        {
            int length = !HasLength(tool) ? 0 : Between(setting.Length, HasWidth(tool) ? ShortestStudy : ShortestAverage, LongestAverage);
            int extra = IsAverage(tool) ? Between(setting.Extra, 0, 1) : HasWidth(tool) ? Between(setting.Extra, Narrowest, Widest) : 0;
            return new ToolSetting(setting.On, length, extra);
        }

        private static int Between(int value, int least, int most) => Math.Max(least, Math.Min(most, value));

        /// <summary>The name that traders use, such as SMA 10.</summary>
        public string ShortName(ChartTool tool)
        {
            ToolSetting setting = this[tool];
            string length = setting.Length.ToString(CultureInfo.InvariantCulture);
            switch (tool)
            {
                case ChartTool.FirstAverage:
                case ChartTool.SecondAverage:
                case ChartTool.ThirdAverage: return (setting.Extra == 1 ? "EMA " : "SMA ") + length;
                case ChartTool.Bands: return "Bands " + length;
                case ChartTool.Vwap: return "VWAP";
                case ChartTool.Channel: return "Channel " + length;
                case ChartTool.VolumeAverage: return "Volume " + length;
                default: return "";
            }
        }

        public static Ink InkOf(ChartTool tool)
        {
            switch (tool)
            {
                case ChartTool.FirstAverage: return Ink.FastAverage;
                case ChartTool.SecondAverage: return Ink.SlowAverage;
                case ChartTool.ThirdAverage: return Ink.Green;
                case ChartTool.Bands: return Ink.Level;
                case ChartTool.Vwap: return Ink.Teal;
                case ChartTool.Channel: return Ink.Gold;
                default: return Ink.QuietText;
            }
        }

        // ---- Keeping it -------------------------------------------------------------------------------------

        /// <summary>One line of numbers.</summary>
        public string Write()
        {
            var text = new StringBuilder();
            foreach (ToolSetting setting in _settings)
            {
                if (text.Length > 0) text.Append(';');
                text.Append(setting.On ? '1' : '0').Append(',').Append(setting.Length.ToString(CultureInfo.InvariantCulture)).Append(',').Append(setting.Extra.ToString(CultureInfo.InvariantCulture));
            }
            return text.ToString();
        }

        /// <summary>Reads what <see cref="Write"/> wrote. A tool that is missing or makes no sense is as usual.</summary>
        public static ChartTools Read(string text)
        {
            ChartTools tools = Default;
            string[] parts = text.Split(';');
            for (int i = 0; i < parts.Length && i < Count; i++)
            {
                string[] numbers = parts[i].Split(',');
                if (numbers.Length != 3 || !Number(numbers[1], out int length) || !Number(numbers[2], out int extra)) continue;
                tools = tools.With((ChartTool)i, new ToolSetting(numbers[0] == "1", length, extra));
            }
            return tools;
        }

        private static bool Number(string text, out int number) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }

    public enum SignKind
    {
        /// <summary>The shorter average rose above the longer one, or fell below it.</summary>
        CrossUp = 0,
        CrossDown = 1,

        /// <summary>The price reached the lower band, or the upper one.</summary>
        LowerBand = 2,
        UpperBand = 3,
    }

    public readonly struct ChartSign
    {
        public readonly int Index;
        public readonly SignKind Kind;

        public ChartSign(int index, SignKind kind)
        {
            Index = index;
            Kind = kind;
        }
    }

    /// <summary>Everything the chosen tools work out from a list of candles.</summary>
    public sealed class ChartStudy
    {
        private static readonly double?[] Nothing = Array.Empty<double?>();
        private readonly double?[][] _averages = { Nothing, Nothing, Nothing };

        /// <summary>True for something that trades day and night, every day.</summary>
        public bool AroundTheClock { get; set; }

        /// <param name="first">The first candle that is shown. Earlier ones only feed the tools.</param>
        public ChartStudy(IReadOnlyList<ChartCandle> candles, int first, ChartTools tools)
        {
            Candles = candles;
            First = first;
            Tools = tools;
            Closes = new double[candles.Count];
            var highs = new double[candles.Count];
            var lows = new double[candles.Count];
            var volumes = new double[candles.Count];
            for (int i = 0; i < candles.Count; i++)
            {
                Closes[i] = candles[i].Close;
                highs[i] = candles[i].High;
                lows[i] = candles[i].Low;
                volumes[i] = candles[i].Volume;
            }
            for (int i = 0; i < _averages.Length; i++)
            {
                ToolSetting setting = tools[(ChartTool)i];
                if (setting.On) _averages[i] = setting.Extra == 1 ? Indicators.Ema(Closes, setting.Length) : Indicators.Sma(Closes, setting.Length);
            }
            if (tools.Shows(ChartTool.Bands)) (LowerBand, UpperBand) = Indicators.Bands(Closes, tools[ChartTool.Bands].Length, tools[ChartTool.Bands].Extra / 10.0);
            if (tools.Shows(ChartTool.Vwap)) Vwap = Indicators.Vwap(candles, first);
            if (tools.Shows(ChartTool.Channel))
                Channel = Indicators.Channel(Closes, tools[ChartTool.Channel].Length, tools[ChartTool.Channel].Extra / 10.0);
            if (tools.Shows(ChartTool.VolumeAverage)) VolumeAverage = Indicators.Sma(volumes, tools[ChartTool.VolumeAverage].Length);
            if (tools.Shows(ChartTool.Levels) && candles.Count > first)
                (Support, Resistance) = Indicators.Levels(new ArraySegment<double>(highs, first, candles.Count - first), new ArraySegment<double>(lows, first, candles.Count - first), Closes[Closes.Length - 1], 3);
            if (tools.Shows(ChartTool.Signs)) FindSigns();
        }

        public IReadOnlyList<ChartCandle> Candles { get; }
        public int First { get; }
        public ChartTools Tools { get; }
        public double[] Closes { get; }

        /// <summary>One value for each candle, or none at all for a tool that is off.</summary>
        public double?[] LowerBand { get; } = Nothing;
        public double?[] UpperBand { get; } = Nothing;
        public double?[] Vwap { get; } = Nothing;
        public double?[] VolumeAverage { get; } = Nothing;
        public PriceChannel? Channel { get; }
        public double? Support { get; }
        public double? Resistance { get; }
        /// <summary>From the oldest to the newest, also on candles that are seen only after sliding back.</summary>
        public List<ChartSign> Signs { get; } = new List<ChartSign>();

        public double?[] Average(ChartTool tool) => _averages[(int)tool];

        /// <summary>The first two averages that are on, the shorter one first. Null with fewer than two different ones.</summary>
        public (ChartTool Short, ChartTool Long)? Pair()
        {
            var on = new List<ChartTool>();
            for (var tool = ChartTool.FirstAverage; tool <= ChartTool.ThirdAverage; tool++)
                if (Tools.Shows(tool)) on.Add(tool);
            if (on.Count < 2 || Tools[on[0]].Length == Tools[on[1]].Length) return null;
            return Tools[on[0]].Length < Tools[on[1]].Length ? (on[0], on[1]) : (on[1], on[0]);
        }

        private void FindSigns()
        {
            (ChartTool Short, ChartTool Long)? pair = Pair();
            for (int i = 1; i < Closes.Length; i++)
            {
                if (pair != null && Average(pair.Value.Short)[i] is double fast && Average(pair.Value.Long)[i] is double slow
                    && Average(pair.Value.Short)[i - 1] is double fastBefore && Average(pair.Value.Long)[i - 1] is double slowBefore)
                {
                    if (fast > slow && fastBefore <= slowBefore) Signs.Add(new ChartSign(i, SignKind.CrossUp));
                    if (fast < slow && fastBefore >= slowBefore) Signs.Add(new ChartSign(i, SignKind.CrossDown));
                }

                // Only the start of each visit to a band, or a long rise would be all signs.
                if (LowerBand.Length == 0) continue;
                if (Candles[i].Low <= LowerBand[i] && !(Candles[i - 1].Low <= LowerBand[i - 1])) Signs.Add(new ChartSign(i, SignKind.LowerBand));
                if (Candles[i].High >= UpperBand[i] && !(Candles[i - 1].High >= UpperBand[i - 1])) Signs.Add(new ChartSign(i, SignKind.UpperBand));
            }
        }
    }

    /// <summary>A straight line through the newest prices, and how far prices usually are from it.</summary>
    public sealed class PriceChannel
    {
        public PriceChannel(int first, double start, double slope, double half)
        {
            First = first;
            Start = start;
            Slope = slope;
            Half = half;
        }

        /// <summary>The first candle it looks at.</summary>
        public int First { get; }

        /// <summary>The line at that candle, and how much it rises with each candle.</summary>
        public double Start { get; }
        public double Slope { get; }

        /// <summary>How far each edge is from the line.</summary>
        public double Half { get; }

        public double At(int index) => Start + Slope * (index - First);
    }
}
