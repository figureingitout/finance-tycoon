using System.Collections.Generic;

namespace Tycoon.Screens
{
    /// <summary>Where everything printed or written in a casino is in the one picture that walk/models/prints.py makes of it. In dots from the left and from the top.</summary>
    internal readonly struct WalkPrint
    {
        private const float Size = 2048;

        /// <summary>Each letter with its place and how wide it is. The script prints this line.</summary>
        private const string Letters = "A 4 1300 81|B 93 1300 76|C 177 1300 81|D 266 1300 81|E 355 1300 76|F 439 1300 71|G 518 1300 87|H 613 1300 87|I 708 1300 49|J 765 1300 60|K 833 1300 87|L 928 1300 76|M 1012 1300 102|N 1122 1300 81|O 1211 1300 87|P 1306 1300 71|Q 1385 1300 87|R 1480 1300 81|S 1569 1300 66|T 1643 1300 76|U 1727 1300 81|V 1816 1300 81|W 1905 1300 108|X 4 1420 81|Y 93 1420 81|Z 182 1420 76|0 266 1420 60|1 334 1420 60|2 402 1420 60|3 470 1420 60|4 538 1420 60|5 606 1420 60|6 674 1420 60|7 742 1420 60|8 810 1420 60|9 878 1420 60|& 946 1420 92|' 1046 1420 39|- 1093 1420 44|. 1145 1420 36|, 1189 1420 36|! 1233 1420 44";
        private const int LetterHigh = 112;

        private static readonly Dictionary<char, WalkPrint> Alphabet = Learn();

        private readonly int _x, _y, _wide, _high;

        public WalkPrint(int x, int y, int wide, int high)
        {
            (_x, _y, _wide, _high) = (x, y, wide, high);
        }

        public static readonly WalkPrint Roulette = new WalkPrint(0, 0, 1024, 432), Wheel = new WalkPrint(1040, 0, 432, 432), Blackjack = new WalkPrint(1040, 1670, 1000, 368), Poker = new WalkPrint(0, 1670, 1024, 368), Flower = new WalkPrint(1880, 924, 160, 160);
        public const int Machines = 5, Chips = 6, Cards = 14;

        /// <summary>A spade, a heart, a diamond or a club.</summary>
        public static WalkPrint Suit(int which) => new WalkPrint(1488 + which % 2 * 210, which / 2 * 210, 200, 200);
        public static WalkPrint Machine(int which) => new WalkPrint(which * 408, 448, 400, 460);
        public static WalkPrint Top(int which) => new WalkPrint(which * 168, 924, 160, 160);
        public static WalkPrint Chip(int which) => new WalkPrint(856 + which * 104, 924, 96, 96);

        /// <summary>The one after the last of them shows its back.</summary>
        public static WalkPrint Card(int which) => new WalkPrint(which * 136, 1100, 128, 184);

        /// <summary>A capital letter or a digit, or false if there is none like it.</summary>
        public static bool Letter(char letter, out WalkPrint print) => Alphabet.TryGetValue(letter, out print);

        /// <summary>How wide it is for its height.</summary>
        public float Aspect => (float)_wide / _high;

        /// <summary>A place on it, from 0 to 1 from the left and from the bottom, as the graphics chip counts it in the whole picture.</summary>
        public System.Numerics.Vector2 At(float x, float y) => new System.Numerics.Vector2((_x + .5f + (_wide - 1) * x) / Size, 1 - (_y + .5f + (_high - 1) * (1 - y)) / Size);

        private static Dictionary<char, WalkPrint> Learn()
        {
            var all = new Dictionary<char, WalkPrint>();
            foreach (string one in Letters.Split('|'))
            {
                string[] parts = one.Split(' ');
                int Number(int which) => int.Parse(parts[which], System.Globalization.CultureInfo.InvariantCulture);
                all[one[0]] = new WalkPrint(Number(1), Number(2), Number(3), LetterHigh);
            }
            return all;
        }
    }
}
