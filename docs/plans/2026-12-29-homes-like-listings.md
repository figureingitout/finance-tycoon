# Version 0.23.1: looking for property like on a home-listing site

## What Justin asked for (December 28, 2026)

- Looking at property should be like looking at a home-listing site.
- On the first drawings: "I like a but it's a little too bright. I don't want to fully lose sight of being able to have the overlook feel we have now though." The softer drawing with the view from above was approved.

The look and the words are our own. Nothing is copied from a real site.

## Pages

| Place | What it shows |
|---|---|
| `town:N` | What is for sale in a neighborhood: a strip of it from above, then cards with street photos. |
| `townmap:N` | The neighborhood from above on the whole page, as before. Pull the list down, or tap Map. |
| `citylots:N` | Everything for sale in one city, by kind. |
| `savedlots` | What the player gave a heart, at most 100. |
| `sortlots:list` | The sheet with the ways to sort. |
| `lot:N` | One home or building: photos, a light card with the price and six facts, what a month would cost, what it is worth. |

`Listings.cs` holds the words and photo names. A long list comes in parts of 30.

## Rules

**Signs.** A lot can be for sale for 92 days out of every 183, with the same chance as before. Owners who began above the value often cut the price once or twice. The lowest price they would take did not change, so buyers gain nothing.

**Last sale.** The year and price of the last sale before the game follow from the seed and never change. For a sale in the game only the year is shown.

**A month.** The usual mortgage is 20% down, or more if the bank lends less, over the longest time on offer. What is left over is after the mortgage, empty months, upkeep, tax and insurance, and before income tax.

**Neighborhood.** The word compares prices of homes with an ordinary neighborhood in the same city.

## Photos

`art/photos.py` renders every model by day, new and worn, from two sides. `art/photos_to_jpg.py` makes the files in `Resources/Art/photo`. Floors, wings and pools that a player adds have no photo, so their page shows the picture from above.

## Saves

Format 20 adds `record.saved_lots`.
