# The second batch of fancy things

Asked for by Justin on December 31, 2026: more boats, cars, aircraft and helicopters, far more expensive ones for trillionaires, and things to collect such as rare bourbons. Nothing goes into the game or a version yet. Pictures, names and prices are shown for approval first, as with the first 24.

## Pictures

`art/fancy_more.py` draws them with the building blocks of `art/fancy.py`. Locally: `WIDE=480 HIGH=360 SAMPLES=14 python fancy_more.py <folder> <thing> ...` (needs bpy 4.5, numpy, pillow). Full size (1200 by 900) on GitHub: push a branch that starts with `claude/more-fancy-pictures`; the pictures land on `claude/drawn-more-fancy`.

First small drawings were made of the boats and cars. Seen so far: the water bike sits much too high and looks like a boat, so its hull must be about half as tall and set lower in the water; the runabout needs a higher camera so that the two cockpits show; the catamaran and the three-master look right. The aircraft, the four for trillionaires, the watch, the crown and the dinosaur were written but not drawn once.

## The 24 so far

Prices are first ideas. NO name has been checked on the web and none was shown to Justin. Names must not be those of real makers, ships, models or gems.

| Picture | What | Price | Value |
|---|---|---|---|
| waterbike | Water bike | $28,000 | loses |
| runabout | Mahogany runabout from the 1930s | $1.1 million | gains |
| catamaran | Sailing catamaran, 24 m | $7 million | loses |
| threemaster | Sailing yacht with three masts, 88 m | $190 million | loses |
| explorer | Explorer yacht for ice and storms, 108 m | $320 million | loses |
| submarine | Small submarine with a clear dome | $6 million | loses |
| palaceship | A ship with gardens, 236 m | $2.4 billion | loses |
| offroader | Luxury off-roader | $185,000 | loses |
| convertible | Convertible | $340,000 | loses |
| hypercar | Hypercar | $4.8 million | loses |
| racer | Racing car with one seat, from the 1950s | $16 million | gains |
| coachbuilt | Handmade coupe from the 1930s, the only one | $140 million | gains |
| propplane | Propeller plane | $900,000 | loses |
| seaplane | Seaplane | $4.5 million | loses |
| bighelicopter | Large helicopter for twelve | $38 million | loses |
| supersonic | Supersonic jet | $650 million | loses |
| skypalace | Jet with two decks and four engines | $1.3 billion | loses |
| rocket | Rocket of your own | $9 billion | loses |
| island | Island made by people | $4 billion | gains |
| station | Space station | $120 billion | loses |
| moonhouse | House on the Moon | $2 trillion | gains |
| moonwatch | Watch that shows the moon | $14 million | gains |
| crown | Crown, the only one | $260 million | gains |
| dinosaur | Dinosaur skeleton, the only one | $48 million | gains |

## What the era pack will need for each thing

id, group (boat, car, aircraft, watch, jewelry, art; new groups are possible), name, kind (a few words), about (one or two sentences), picture, price, only_one, and either how much value it loses at once and each year, or how its price moves: usual growth beyond inflation, swing in a year, and how much it follows the economy. Then: what keeping it costs a year as a part of the price, the dealer's part when it is sold, comfort in everyday life, energy from a week on it, what a party on it costs and does for the owner's name, how close a present brings a husband or wife, and for aircraft the range in miles and the cost of each mile. See `ThingKind` on `claude/fancy-things` once version 0.33.0 is pushed.

Sets that can be completed do not exist in the game yet. That would be new code.

## Bourbon and Apple's age rating

Apple's question is about "references to or depictions of the consumption of alcohol, tobacco products, or other licit or illicit substances". The answer "infrequent" gives 13+, which the game already has because of a beer company. "Frequent" gives 18+. Bottles that are bought and shown on a shelf, without anybody drinking and without a shelf that fills half the game, should stay with "infrequent". Apple does not say where the line is, so this is a judgment. Source: https://developer.apple.com/help/app-store-connect/reference/app-information/age-ratings-values-and-definitions/ (read through a summary, not word for word).
