using SkiaSharp;

namespace Atlas.Core;

public static class Tileset
{
    private const int Size = 32;

    public static bool IsOverlay(string? id) => id is "flowers" or "stones" or "tree";

    private static readonly (string Id, string Name, string Color)[] Swatches =
    [
        ("deep", "Глубокая вода", "#305861"),
        ("sea", "Мелководье", "#477c76"),
        ("sand", "Песок", "#b39b6a"),
        ("grass", "Трава", "#788a4d"),
        ("meadow", "Сухая трава", "#8d8653"),
        ("forest", "Лесная подстилка", "#596347"),
        ("rock", "Камень", "#817f73"),
        ("snow", "Снег", "#bcc5ba"),
        ("tree", "Крона", "#435d3b"),
        ("stones", "Валун", "#817f73"),
        ("flowers", "Полевые цветы", "#b1a974"),
        ("hut", "Черепица", "#9d5944")
    ];

    public static List<Tile> Make() => Swatches.Select((s, i) =>
        new Tile(s.Id, s.Name, i < 8 ? "Ландшафт" : "Детали", Draw(s.Id, SKColor.Parse(s.Color), i))).Concat(Additional()).ToList();

    private static readonly (string Pack, string Id, string Name, string Color, string Pattern)[] Packs =
    [
        ("Дороги", "road-dirt", "Утоптанная земля", "#957855", "soil"),
        ("Дороги", "road-gravel", "Гравий", "#929086", "gravel"),
        ("Дороги", "road-slate", "Плитняк", "#696e72", "slate"),
        ("Дороги", "road-cobbles", "Брусчатка", "#878277", "brick"),
        ("Постройки", "build-oak", "Дубовые доски", "#99734c", "wood"),
        ("Постройки", "build-pine", "Сосновые доски", "#c5a06a", "wood"),
        ("Постройки", "build-brick", "Кирпич", "#a7604c", "brick"),
        ("Постройки", "build-roof", "Сланцевая кровля", "#535c68", "hut"),
        ("Подземелье", "cave-basalt", "Базальт", "#535358", "slate"),
        ("Подземелье", "cave-granite", "Гранит", "#917b79", "rock"),
        ("Подземелье", "cave-silt", "Пещерный ил", "#656552", "soil"),
        ("Подземелье", "cave-lava", "Лава", "#c5572c", "lava")
    ];

    internal static IEnumerable<Tile> Additional() => Packs.Select((tile, i) =>
        new Tile(tile.Id, tile.Name, tile.Pack, Draw(tile.Pattern, SKColor.Parse(tile.Color), i + Swatches.Length)));

    private static byte[] Draw(string id, SKColor color, int index)
    {
        using var bitmap = new SKBitmap(Size, Size);
        var random = new Random(212 + index);
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            double u = x * Math.Tau / Size, v = y * Math.Tau / Size;
            double mottling = Math.Sin(u + Math.Cos(v) * 1.8) * Math.Cos(2 * v - u);
            double distance = Math.Sqrt(Math.Pow((x - 15.5) / 15, 2) + Math.Pow((y - 16) / 14, 2));
            int grain = random.Next(-7, 8);
            int? shade = id switch
            {
                "deep" or "sea" => Water(u, v, grain, id == "sea"),
                "rock" => Stone(u, v, grain),
                "snow" => (int)(mottling * 8 + Math.Sin(2 * u + v) * 4) + grain / 2,
                "tree" => distance < .92 + .12 * Math.Sin(Math.Atan2(y - 16, x - 16) * 7)
                    ? (int)(mottling * 16 + (27 - y - x) * .75) + grain : null,
                "stones" => distance < .8 + .1 * mottling
                    ? Stone(u, v, grain) + (int)((26 - x - y) * 1.9) : null,
                "flowers" => null,
                "hut" => Shingle(x, y, grain),
                "wood" => (y % 8 == 7 ? -35 : y % 8 == 0 ? 13 : 0)
                    + (int)(5 * Math.Sin(4 * v + Math.Cos(u) * 2)) + grain / 2,
                "brick" => y % 8 == 7 || (x + (y / 8 % 2) * 8) % 16 == 15
                    ? -38 + grain : 6 + (int)(mottling * 9) + grain,
                "slate" => (x == 0 || y == 0 ? -31 : x == 1 || y == 1 ? 12 : 0) + Stone(u,v,grain),
                "gravel" => grain * 3 + (int)(mottling * 6),
                "soil" => (int)(mottling * 13 + Math.Cos(v * 2) * 4) + grain,
                "lava" => Math.Abs(Math.Sin(u + Math.Sin(v) * 1.8)) < .22
                    ? 47 + grain : (int)(mottling * 30) - 24 + grain,
                _ => (int)(mottling * 7) + grain
            };
            bitmap.SetPixel(x, y, shade is int value ? Shade(color, value) : SKColors.Transparent);
        }

        if (id is "grass" or "meadow" or "forest")
        {
            for (int i = 0; i < 77; i++)
            {
                int x = random.Next(Size), y = random.Next(Size);
                int bend = random.Next(-1, 2), height = random.Next(1, 4);
                bitmap.SetPixel(x, y, Shade(color, -21));
                bitmap.SetPixel((x + bend + Size) % Size, (y - height + Size) % Size, Shade(color, random.Next(7, 28)));
            }
        }
        if (id == "flowers")
        {
            for (int i = 0; i < 9; i++)
            {
                int x = random.Next(3, 29), y = random.Next(3, 29);
                bitmap.SetPixel(x, y + 1, SKColor.Parse("#627944"));
                bitmap.SetPixel(x, y, SKColor.Parse("#dfc86e"));
                bitmap.SetPixel(x - 1, y, SKColor.Parse("#e9dfbc"));
                bitmap.SetPixel(x, y - 1, SKColor.Parse("#e9dfbc"));
            }
        }

        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    private static SKColor Shade(SKColor c, int amount)
    {
        byte Shift(byte value) => (byte)Math.Clamp(value + amount, 0, 255);
        return new SKColor(Shift(c.Red), Shift(c.Green), Shift(c.Blue));
    }

    private static int Water(double u, double v, int grain, bool shallow)
    {
        double ripple = Math.Sin(3 * v + 1.1 * Math.Sin(u) + .6 * Math.Sin(2 * u - v));
        double crossing = Math.Cos(2 * u + v + Math.Sin(v));
        return (int)(6 * ripple + 4 * crossing + (ripple + crossing > 1.65 ? shallow ? 16 : 8 : 0)) + grain / 3;
    }

    private static int Stone(double u, double v, int grain)
    {
        double grainLine = Math.Sin(2 * u - v + Math.Sin(2 * v));
        double seam = Math.Sin(u + 3 * v + .45 * Math.Cos(2 * u));
        return (int)(grainLine * 10) + (Math.Abs(seam) < .16 ? -19 : seam > .85 ? 10 : 0) + grain;
    }

    private static int Shingle(int x, int y, int grain)
    {
        int row = y / 8;
        int offset = (x + (row % 2) * 4) % 8;
        return y % 8 == 7 ? -24 + grain : (offset == 7 ? -17 : 10 - (y % 8)) + grain;
    }
}
