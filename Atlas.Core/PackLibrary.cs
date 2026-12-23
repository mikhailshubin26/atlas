using System.Security.Cryptography;
using System.Text;

namespace Atlas.Core;

public sealed record PackScan(IReadOnlyList<Tile> Tiles, IReadOnlyList<string> Errors);

public sealed class PackLibrary(string defaultRoot)
{
    public static StringComparer Paths { get; } = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private readonly Dictionary<string, PackScan> indexed = new(Paths);
    private readonly List<Tile> defaults = Tileset.Make();

    public static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    public void InitializeDefaults()
    {
        Directory.CreateDirectory(defaultRoot);
        string marker=Path.Combine(defaultRoot,".atlas-defaults-v1");
        if(File.Exists(marker))return;

        foreach(var tile in defaults)
        {
            string folder=Path.Combine(defaultRoot,tile.Pack);
            Directory.CreateDirectory(folder);
            string file=Path.Combine(folder,tile.Id+".png");
            if(!File.Exists(file))File.WriteAllBytes(file,tile.Png);
        }
        File.WriteAllText(marker,"Atlas Studio");
    }

    public void Remove(string root) => indexed.Remove(Normalize(root));

    public PackScan Scan(string root)
    {
        root=Normalize(root);
        var tiles=new List<Tile>();
        var errors=new List<string>();
        bool builtIn=Paths.Equals(root,Normalize(defaultRoot));
        string[] directories=[];
        try { directories=Directory.GetDirectories(root).Order(StringComparer.Ordinal).ToArray(); }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        { errors.Add($"{root}: {ex.Message}"); }

        foreach(string directory in directories)
        {
            string pack=Path.GetFileName(directory);
            string[] images;
            try { images=Directory.GetFiles(directory).Where(Images.IsTileFile).Order(StringComparer.Ordinal).ToArray(); }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
            { errors.Add($"{directory}: {ex.Message}");continue; }

            foreach(string path in images)
            {
                string name=Path.GetFileNameWithoutExtension(path);
                try
                {
                    var png=Images.Import(path,true);
                    var known=builtIn ? defaults.Find(t=>t.Pack==pack && t.Id==name) : null;
                    string pathKey=OperatingSystem.IsWindows()?path.ToUpperInvariant():path;
                    string id=known?.Id ?? "pack-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(pathKey)));
                    if(tiles.Any(t=>t.Id==id))
                    {
                        errors.Add($"{path}: в паке уже есть тайл с этим идентификатором.");
                        continue;
                    }
                    tiles.Add(new Tile(id,known?.Name??name,pack,png));
                }
                catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
                { errors.Add($"{path}: {ex.Message}"); }
            }
        }
        return indexed[root]=new PackScan(tiles,errors);
    }

    public IEnumerable<Tile> Tiles(IEnumerable<string> roots) => roots
        .Where(indexed.ContainsKey).SelectMany(root=>indexed[root].Tiles).DistinctBy(tile=>tile.Id);

    public void ScanAll(IEnumerable<string> roots)
    {
        foreach(string root in roots) Scan(root);
    }

    public PackScan? Result(string root) => indexed.GetValueOrDefault(root);
}
