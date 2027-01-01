using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Markets;

namespace Tycoon.Screens
{
    /// <summary>The sheet where the player turns the tools of the large chart on and off and sets them, with what each one says now.</summary>
    internal sealed class ToolScreens
    {
        private static readonly int[] UsualLengths = { 10, 20, 50, 100, 200 };
        private readonly ScreenKit _kit;

        public ToolScreens(ScreenKit kit) => _kit = kit;

        /// <param name="id">What the chart is about, or empty for the whole market.</param>
        public async Task AddAsync(Page page, string id, ChartRange range)
        {
            page.Title = "Chart tools";
            CandleSeries? candles = id.Length == 0 ? (await _kit.Game.GetMarketAsync()).IndexCandles : (await _kit.Game.GetCompanyAsync(id))?.Candles;
            if (candles == null) return;
            ChartTools tools = _kit.Settings.Tools;
            ChartStudy study = ChartScreens.Study(candles, range, tools);
            page.Text("about", "They draw what prices did on this chart, where a candle is " + ToolWords.Candle(range) + ". The lengths count candles. Many traders act on the same lines, so they say a little about what may come next, and never for sure.");
            for (int i = 0; i < ChartTools.Count; i++)
            {
                var tool = (ChartTool)i;
                ToolSetting setting = tools[tool];
                string shortName = tools.ShortName(tool), name = ToolWords.Name(tool), key = "tool " + i;
                page.Add(key, new ToggleItem
                {
                    Title = setting.On && ChartTools.IsAverage(tool) ? shortName : name, Detail = ToolWords.Says(study, tool, range, candles.AroundTheClock), On = setting.On,
                    Tap = PageButton.Do(name, name, () => Keep(tool, setting.Turned(!setting.On))),
                });
                if (!setting.On) continue;
                if (ChartTools.HasLength(tool))
                    page.Add(key + " length", new StepperItem
                    {
                        Title = "Length", Value = Words.Number(setting.Length), Less = Change("Shorter", name + ", one candle shorter", tool, setting.Of(setting.Length - 1)), More = Change("Longer", name + ", one candle longer", tool, setting.Of(setting.Length + 1)),
                    });
                if (ChartTools.HasWidth(tool))
                    page.Add(key + " width", new StepperItem
                    {
                        Title = "Width", Detail = "In standard deviations", Value = (setting.Extra / 10m).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
                        Less = Change("Narrower", name + ", narrower", tool, setting.With(setting.Extra - 1)), More = Change("Wider", name + ", wider", tool, setting.With(setting.Extra + 1)),
                    });
                if (!ChartTools.IsAverage(tool)) continue;
                var chips = page.Add(key + " usual", new ChipsItem());
                foreach (int length in UsualLengths) chips.Choices.Add(Chosen(Change(Words.Number(length), name + " over " + length + " candles", tool, setting.Of(length)), setting.Length == length));
                chips.Choices.Add(Chosen(Change("EMA", name + ", new prices count for more", tool, setting.With(1 - setting.Extra)), setting.Extra == 1));
            }
            page.Heading("What they are");
            var words = page.Add("words", new ButtonsItem());
            foreach (string term in new[] { "average_line", "bands", "vwap", "channel", "support" }) words.All.Add(_kit.Term(term));
            page.Actions("usual", PageButton.Do("Back to the usual tools", "Set every chart tool as it was at first", () =>
            {
                _kit.Settings.Tools = ChartTools.Default;
                return "";
            }));
        }

        private static PageButton Chosen(PageButton chip, bool on)
        {
            chip.Selected = on;
            return chip;
        }

        private PageButton Change(string label, string spoken, ChartTool tool, ToolSetting setting) => PageButton.Do(label, spoken, () => Keep(tool, setting));

        private string Keep(ChartTool tool, ToolSetting setting)
        {
            _kit.Settings.Tools = _kit.Settings.Tools.With(tool, setting);
            return "";
        }
    }
}
