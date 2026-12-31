using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using Tycoon.Content;
using Tycoon.Screens;
using Tycoon.Service;
using Tycoon.Sim.Core;

// Writes neighborhoods of a new game as files for the walking mode: every lot with its building, its address and what it costs.
// Usage, from the repository folder: dotnet run --project walk/town -- <output folder> [seed] [neighborhood names...]

string folder = args[0];
ulong seed = args.Length > 1 ? ulong.Parse(args[1]) : 1;
string[] wanted = args.Length > 2 ? args[2..] : new[] { "Exchange Row", "Cobble Village", "Park Crest" };
EraPack pack = EraPack.Load(new FolderPackFiles("content/eras/modern"));
var game = new LocalGameService(seed, pack);
var pictures = new HashSet<string>(Directory.GetFiles("app/Unity/Assets/Resources/Art/city", "*.png").Select(file => Path.GetFileNameWithoutExtension(file)!));
Directory.CreateDirectory(folder);
CityView city = (await game.GetCityAsync(0))!;
var options = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
foreach (TownQuote quote in city.Towns.Where(town => wanted.Contains(town.Name)))
{
    TownView town = (await game.GetTownAsync(quote.Index))!;
    var lots = new List<object>();
    foreach (LotQuote lot in town.Lots)
    {
        LotDetails details = await DetailsAsync(lot.Number);
        lots.Add(new
        {
            number = lot.Number, block = lot.Block, corner = lot.Corner, size = lot.Size, picture = PictureOf(lot), address = lot.Address, kind = lot.Kind, space = lot.Space, units = lot.Units, area = lot.Area,
            value = Dollars(lot.Value), asking = lot.ForSale ? Dollars(lot.Asking) : 0, rent = (long)(lot.Value.Cents / 100m * lot.Yield.ToDecimal()), condition = (int)(lot.Condition.ToDecimal() * 100), auction = lot.HasAuction,
            owner = details.Owner, built = details.Built,
        });
    }
    string name = quote.Name.ToLowerInvariant().Replace(' ', '-');
    File.WriteAllText(Path.Combine(folder, name + ".json"), JsonSerializer.Serialize(new { name = quote.Name, city = quote.CityName, about = quote.About, poor = quote.IsPoor, index = quote.Index, lots }, options));
    Console.WriteLine(name + ": " + lots.Count + " lots, " + town.Lots.Count(lot => lot.ForSale) + " for sale");
}

long Dollars(Money amount) => amount.Cents / 100;

async System.Threading.Tasks.Task<LotDetails> DetailsAsync(int number)
{
    LotView? view = await game.GetLotAsync(number);
    return view == null ? new LotDetails("", 0) : new LotDetails(view.Owner, view.YearBuilt);
}

// The same choice of picture as on the map in the game (CityMap.PictureOf and CitySprites.Pick).
string PictureOf(LotQuote lot)
{
    if (lot.Works >= Fix.Ratio(35, 100)) return "site1-" + lot.Size;
    if (lot.Works >= Fix.Zero) return "site0-" + lot.Size;
    if (lot.Building.Length == 0) return "land-" + lot.Size;
    string kind = lot.Building;
    if (lot.Tall && pictures.Contains(kind + "_tall-0")) kind += "_tall";
    if (lot.Wide && pictures.Contains(kind + "_wide-0")) kind += "_wide";
    if (lot.Pool && pictures.Contains(kind + "_pool-0")) kind += "_pool";
    if (lot.Worn && pictures.Contains(kind + "_worn-0")) kind += "_worn";
    int count = 0;
    while (pictures.Contains(kind + "-" + count)) count++;
    return kind + "-" + lot.Number / 3 % count;
}

internal sealed record LotDetails(string Owner, int Built);
