# Charts you can touch, lists you can sort, land in acres, version 0.22.1

Asked by Justin on 2026-12-28:

- "Can we make it where when you touch the graph [...] it'll tell you how much is worth at the time your touching. You should be [able] to drag your finger from side to side and see the value at each point"
- "I need to be able to sort the properties"
- "Oh yea land should be measured in acres not sqft"

## Charts

- Every chart says the date and the value under the finger, and how far that is from where the chart starts. That goes for shares, funds, bonds, futures, the index, net worth, the credit score, goods, freight, home prices and the economy.
- `ChartBuilder` puts `Moments` on a drawing: where the points are and what each one says. `ChartReader.Read` turns a finger's place into a second drawing that lies over the chart. The phone, the pictures and the tests all use the same one.
- A chart with its own words at the top says it there. Other charts show a plate above the line, so that the finger does not hide it. If the top of the page is in the way, the plate comes down.
- A finger that moves sideways or rests reads the chart. A finger that moves up or down scrolls the page. After the finger is gone, the value stays for two seconds.
- A chart is never a button, because one touch cannot do two things. The large chart opens with "Larger" under the chart. On the big figure of a page, only the part above the line opens the next page.
- The dates are exact. A weekly point says the last day of trading in that week, goods and freight say the Sunday on which the price was kept, homes the first day of the quarter. `ReadingTests` compares them with prices noted day by day.

## Sorting

- For sale, in a neighborhood, luxury, ranches, auctions, companies that stay: cheapest, most expensive, rent yield, largest, best condition, and city where there is more than one.
- Your own: most valuable, earns most, rent yield, largest, needs repair, city.
- Equal lots stay in order of their number, so a list never jumps.

## Acres

- Land is in acres everywhere, with a price for an acre on empty land. Floors inside buildings stay in square feet, as in real listings.
- A quarter of a block is 12,500 square feet, so lots are 0.29, 0.57 or 1.15 acres. A ranch has 1.15 acres, because it stands on one block of a city.

Nothing in the simulation, the saves or the content of the game changed.
