using System.Text.Json;
using System.Text.Json.Serialization;
using SkiaSharp;

namespace Atlas.Core;

public enum Generation { Empty, Random, Perlin }
public enum Sky { Day, Moon, Sunset }
public enum Fixture { Torch, Lamp, Lantern }
public enum Tool { Brush, Eraser, Hand, Light }
public enum Plane { Ground, Objects }
public sealed record Tile(string Id, string Name, string Pack, byte[] Png);
public sealed record Light(int X, int Y, Fixture Kind);
public sealed class ViewState
{
    public Tool Tool { get; set; }
    public Fixture Fixture { get; set; }
    public string Pack { get; set; } = "Ландшафт";
    public Plane Layer { get; set; }
    public string Selected { get; set; } = "grass";
    public bool Grid { get; set; }
    public double Zoom { get; set; } = 1;
    public double PanX { get; set; }
    public double PanY { get; set; }
}

public sealed class World
{
    public int Version { get; set; } = 1;
    public string Name { get; set; } = "Архипелаг";
    public int Width { get; set; }
    public int Height { get; set; }
    public int Seed { get; set; }
    public Generation Mode { get; set; }
    public Sky Sky { get; set; }
    public List<Tile> Tiles { get; set; } = [];
    public string?[] Ground { get; set; } = [];
    public string?[] Objects { get; set; } = [];
    public List<Light> Lights { get; set; } = [];
    public byte[]? Background { get; set; }
    public ViewState View { get; set; } = new();
    public string?[] Layer(Plane plane) => plane == Plane.Ground ? Ground : Objects;
    public int Index(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height
        ? y * Width + x : throw new ArgumentOutOfRangeException(nameof(x), "Клетка за границами карты.");
    public World Copy()
    {
        var copy = (World)MemberwiseClone();
        copy.Tiles = [..Tiles]; copy.Lights = [..Lights];
        copy.Ground = (string?[])Ground.Clone(); copy.Objects = (string?[])Objects.Clone();
        copy.View = new ViewState { Tool = View.Tool, Fixture = View.Fixture, Pack = View.Pack, Layer = View.Layer, Selected = View.Selected, Grid = View.Grid,
            Zoom = View.Zoom, PanX = View.PanX, PanY = View.PanY };
        return copy;
    }
}

public sealed class Editor(World world)
{
    public World Map { get; private set; } = world;
    public event EventHandler? Changed;
    private readonly List<World> undo = [], redo = [];
    public void Begin()
    {
        undo.Add(Map.Copy());
        if (undo.Count > 40) undo.RemoveAt(0);
        redo.Clear();
    }
    public void Notify() => Changed?.Invoke(this, EventArgs.Empty);
    public void Paint(int x, int y, string? id)
    {
        Map.Layer(Tileset.IsOverlay(id) ? Plane.Objects : Map.View.Layer)[Map.Index(x,y)] = id;
        Notify();
    }
    public void Illuminate(int x,int y,Fixture? kind)
    {
        Map.Index(x,y);
        Map.Lights.RemoveAll(l => l.X == x && l.Y == y);
        if (kind.HasValue) Map.Lights.Add(new(x,y,kind.Value));
        Notify();
    }
    public void Undo() => Move(undo,redo);
    public void Redo() => Move(redo,undo);
    private void Move(List<World> from,List<World> to)
    {
        if (from.Count == 0) return;
        to.Add(Map); Map = from[^1]; from.RemoveAt(from.Count-1); Notify();
    }
}

public static class WorldFile
{
    private static readonly JsonSerializerOptions Options = new() { Converters = { new JsonStringEnumConverter() } };
    public static void Save(World map,string path)
    {
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = File.Create(tmp)) JsonSerializer.Serialize(stream,map,Options);
            File.Move(tmp,path,true);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
    public static World Load(string path)
    {
        using var stream = File.OpenRead(path);
        var m = JsonSerializer.Deserialize<World>(stream,Options) ?? throw new InvalidDataException("Пустой файл.");
        if (m.Version != 1 || m.Width is < 4 or > 128 || m.Height is < 4 or > 128 ||
            m.Ground?.Length != m.Width*m.Height || m.Objects?.Length != m.Width*m.Height ||
            m.Tiles == null || m.View == null || m.Lights == null || string.IsNullOrWhiteSpace(m.Name))
            throw new InvalidDataException("Неверная структура или версия карты.");
        var ids = new HashSet<string>();
        foreach (var t in m.Tiles)
        {
            if (t == null || string.IsNullOrEmpty(t.Id) || !ids.Add(t.Id)) throw new InvalidDataException("Неверный ID тайла.");
            Images.Validate(t.Png,true);
        }
        if (!ids.Contains(m.View.Selected) || m.Ground.Concat(m.Objects).Any(id => id != null && !ids.Contains(id)) ||
            m.Lights.Any(l => l == null || l.X < 0 || l.X >= m.Width || l.Y < 0 || l.Y >= m.Height || !Enum.IsDefined(l.Kind)) ||
            !Enum.IsDefined(m.View.Tool) || !Enum.IsDefined(m.View.Fixture) || !Enum.IsDefined(m.View.Layer) || !Enum.IsDefined(m.Sky) || !Enum.IsDefined(m.Mode) ||
            !double.IsFinite(m.View.Zoom) || m.View.Zoom is < 0.25 or > 8 ||
            !double.IsFinite(m.View.PanX) || !double.IsFinite(m.View.PanY))
            throw new InvalidDataException("Некорректные данные карты.");
        if (m.Background != null) Images.Validate(m.Background,false);
        m.Tiles.AddRange(Tileset.Additional().Where(tile => !ids.Contains(tile.Id)));
        return m;
    }
}

public static class Images
{
    public static void Validate(byte[] bytes,bool square)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(bytes)) ?? throw new InvalidDataException("Изображение не читается.");
        var i = codec.Info;
        if (i.Width < 1 || i.Height < 1 || (long)i.Width*i.Height > 16000000 || square && i.Width != i.Height)
            throw new InvalidDataException(square ? "Нужен квадратный тайл, до 16 Мп." : "Допустимый размер фона — до 16 Мп.");
    }
    public static byte[] Import(string path,bool square)
    {
        var bytes = File.ReadAllBytes(path);
        Validate(bytes,square);
        using var bmp = SKBitmap.Decode(bytes) ?? throw new InvalidDataException("Ошибка декодирования.");
        using var png = bmp.Encode(SKEncodedImageFormat.Png,100);
        return png.ToArray();
    }
    public static Tile ImportTile(string path,string pack) =>
        new(Guid.NewGuid().ToString("N"),Path.GetFileNameWithoutExtension(path),pack,Import(path,true));
    public static bool IsTileFile(string path) => Path.GetExtension(path).ToLowerInvariant()
        is ".png" or ".jpg" or ".jpeg" or ".webp" or ".bmp";

    public static List<Tile> Pack(string directory)

    {
        var files = Directory.EnumerateFiles(directory).Where(IsTileFile).OrderBy(p=>p,StringComparer.Ordinal);
        var result = files.Select(p=>ImportTile(p,new DirectoryInfo(directory).Name)).ToList();
        return result.Count > 0 ? result : throw new InvalidDataException("В папке нет изображений тайлов.");
    }
}

