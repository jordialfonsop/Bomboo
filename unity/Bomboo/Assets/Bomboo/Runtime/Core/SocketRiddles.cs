using System;

namespace Bomboo.Core
{
    /// <summary>
    /// The finale's socket icons and the console's riddles about them (GAMEPLAY_PLAN §4.5). Each run puts 4 of the 12
    /// icons on the bomb's sockets at random; when the Explorer grabs a cable, the LCD shows a riddle (16 + 10
    /// characters, the timer takes the rest of row 2) about the icon of the socket that cable goes in.
    /// </summary>
    public static class SocketRiddles
    {
        public sealed class Icon
        {
            public string Name;
            public string[] Pixels;          // 12 rows of 12, '#' lit
            public (string top, string bottom)[] Riddles;
        }

        public static readonly Icon[] All =
        {
            new Icon { Name = "Moon", Riddles = new[] { ("I WAX AND WANE", "EACH MONTH"), ("SILVER LANTERN", "OF NIGHT") }, Pixels = new[] {
                "....#####...", "..####......", ".####.......", ".###........", "####........", "####........",
                "####........", "####........", ".###........", ".####.......", "..####......", "....#####..." } },
            new Icon { Name = "Sun", Riddles = new[] { ("RA SAILS ME", "ACROSS SKY"), ("UP IN THE EAST", "DOWN WEST") }, Pixels = new[] {
                ".....##.....", ".#...##...#.", "..#......#..", "....####....", "...######...", "##.######.##",
                "##.######.##", "...######...", "....####....", "..#......#..", ".#...##...#.", ".....##....." } },
            new Icon { Name = "Star", Riddles = new[] { ("SAILORS STEER", "BY ME"), ("FIVE POINTS", "BURN AFAR") }, Pixels = new[] {
                ".....##.....", ".....##.....", "....####....", "....####....", "############", ".##########.",
                "...######...", "...######...", "..###..###..", "..##....##..", ".##......##.", ".#........#." } },
            new Icon { Name = "Eye", Riddles = new[] { ("I SEE BUT HAVE", "NO HEAD"), ("HORUS LOST ME", "IN BATTLE") }, Pixels = new[] {
                "............", "............", "....####....", "..##....##..", ".#..####..#.", "#..######..#",
                "#..######..#", ".#..####..#.", "..##....##..", "....####....", "............", "............" } },
            new Icon { Name = "Key", Riddles = new[] { ("TEETH BUT I", "NEVER BITE"), ("I OPEN WHAT", "IS LOCKED") }, Pixels = new[] {
                "............", "............", "............", ".####.......", "##..##......", "#....#######",
                "#....#######", "##..##..#.##", ".####...#.##", "............", "............", "............" } },
            new Icon { Name = "Skull", Riddles = new[] { ("I GRIN WITHOUT", "ANY LIPS"), ("WHAT A HEAD IS", "AT THE END") }, Pixels = new[] {
                "...######...", "..########..", ".##########.", ".##########.", ".#..####..#.", ".#..####..#.",
                ".##########.", "..###..###..", "...######...", "...#.#.#.#..", "...######...", "............" } },
            new Icon { Name = "Fish", Riddles = new[] { ("I BREATHE", "WATER"), ("SCALES BUT I", "WEIGH NONE") }, Pixels = new[] {
                "............", "............", "....####...#", "..#######.##", ".##.#######.", "###########.",
                ".##########.", "..#######.##", "....####...#", "............", "............", "............" } },
            new Icon { Name = "Bird", Riddles = new[] { ("FEATHERS AND A", "SONG"), ("I SING TO", "THE DAWN") }, Pixels = new[] {
                "............", "............", "............", "##........##", ".##......##.", "..###..###..",
                "...######...", "....####....", ".....##.....", "............", "............", "............" } },
            new Icon { Name = "Tree", Riddles = new[] { ("RINGS COUNT", "MY YEARS"), ("ROOTS DOWN", "LEAVES UP") }, Pixels = new[] {
                "....####....", "..########..", ".##########.", "############", "############", ".##########.",
                "..########..", ".....##.....", ".....##.....", ".....##.....", "....####....", "...######..." } },
            new Icon { Name = "Crown", Riddles = new[] { ("A KING WEARS", "ME HIGH"), ("GOLD CIRCLE OF", "THE THRONE") }, Pixels = new[] {
                "............", "#....##....#", "##...##...##", "##..####..##", "###.####.###", "############",
                "############", "############", "#.##.##.##.#", "############", "............", "............" } },
            new Icon { Name = "Anchor", Riddles = new[] { ("I SINK SO SHIPS", "STAY PUT"), ("A SHIP DROPS ME", "TO REST") }, Pixels = new[] {
                ".....##.....", "....#..#....", ".....##.....", ".....##.....", "..########..", ".....##.....",
                ".....##.....", "#....##....#", "##...##...##", ".##..##..##.", "..########..", "....####...." } },
            new Icon { Name = "Hourglass", Riddles = new[] { ("SAND FALLS AND", "TIME GOES"), ("TURN ME OVER TO", "BEGIN") }, Pixels = new[] {
                "############", ".##########.", "..########..", "...######...", "....####....", ".....##.....",
                ".....##.....", "....#..#....", "...#....#...", "..##....##..", ".##########.", "############" } },
        };

        /// <summary>The run's icon on each socket (4 different ones) and the riddle used for each.</summary>
        public static (int[] icon, string[] hint) Pick(int seed)
        {
            var rng = new Random(seed ^ 0x1C0B);
            var order = new int[All.Length];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            for (int i = order.Length - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            var icon = new int[4];
            var hint = new string[4];
            for (int s = 0; s < 4; s++)
            {
                icon[s] = order[s];
                var r = All[icon[s]].Riddles[rng.Next(All[icon[s]].Riddles.Length)];
                hint[s] = $"{r.top}|{r.bottom}";
            }
            return (icon, hint);
        }
    }
}
