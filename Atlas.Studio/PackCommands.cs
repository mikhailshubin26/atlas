using System.Text.Json;
using Atlas.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace Atlas.Studio;

public sealed partial class StudioWindow
{
    private IEnumerable<Tile> AvailableTiles()
    {
        var used=Map.Ground.Concat(Map.Objects).OfType<string>().ToHashSet();
        used.Add(Map.View.Selected);
        var catalog=packLibrary.Tiles(PackRoots).ToArray();
        var builtIns=defaultTileIds;
        return Map.Tiles.Where(tile=>used.Contains(tile.Id))
            .Concat(catalog)
            .Concat(Map.Tiles.Where(tile=>!builtIns.Contains(tile.Id) && !tile.Id.StartsWith("pack-",StringComparison.Ordinal)))
            .DistinctBy(tile=>tile.Id);
    }

    private static readonly HashSet<string> defaultTileIds=Tileset.Make().Select(tile=>tile.Id).ToHashSet();

    private void SelectTile(Tile tile)
    {
        int index=Map.Tiles.FindIndex(t=>t.Id==tile.Id);
        if(index<0)Map.Tiles.Add(tile);
        else if(Map.Tiles[index]!=tile)Map.Tiles[index]=tile;
        Map.View.Selected=tile.Id;
        if(Tileset.IsOverlay(tile.Id))layerPicker.SelectedIndex=(int)Plane.Objects;
        SelectTool(Tool.Brush);
        Palette();
    }

    private void UseDiskDefaults(World world)
    {
        var byId=packLibrary.Tiles(PackRoots).ToDictionary(tile=>tile.Id);
        for(int i=0;i<world.Tiles.Count;i++)
            if(byId.TryGetValue(world.Tiles[i].Id,out var tile))world.Tiles[i]=tile;
    }


    private void SavePreferences(Preferences next)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(settingsFile)!);
        string temporary=settingsFile+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(temporary,JsonSerializer.Serialize(next));
            File.Move(temporary,settingsFile,true);
        }
        finally { if(File.Exists(temporary))File.Delete(temporary); }
        prefs=next;
    }

    private string ScanSummary(IEnumerable<string> roots)
    {
        var results=roots.Select(packLibrary.Result).OfType<PackScan>().ToArray();
        int count=results.Sum(result=>result.Tiles.Count), errors=results.Sum(result=>result.Errors.Count);
        return errors==0?$"Библиотека · {count} тайлов":$"Библиотека · {count} тайлов · ошибок: {errors}";
    }

    private async Task RefreshPacks()
    {
        packLibrary.ScanAll(PackRoots);
        if(active!=null)SetStatus(ScanSummary(PackRoots));
        Build();
        var errors=PackRoots.Select(packLibrary.Result).OfType<PackScan>().SelectMany(scan=>scan.Errors).ToArray();
        if(errors.Length>0)await Notice("Ошибки сканирования",string.Join("\n",errors.Take(5)));
    }

    private async Task PackSettings()
    {
        var body=Col(10);
        var info=Text("В каждом каталоге храните паки в отдельных подпапках с квадратными изображениями.",12,Muted);
        info.TextWrapping=TextWrapping.Wrap;info.TextTrimming=TextTrimming.None;body.Children.Add(info);
        var actions=Row(4);
        var list=Col(8);
        var summary=Text("",11,Muted);
        var rows=new Dictionary<string,Border>(PackLibrary.Paths);
        Border? highlighted=null;
        var highlightTimer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(650) };
        void ClearHighlight()
        {
            highlightTimer.Stop();
            if(highlighted!=null)highlighted.Background=Brushes.Transparent;
            highlighted=null;
        }
        highlightTimer.Tick+=(_,_)=>ClearHighlight();
        void HighlightDefault()
        {
            if(!rows.TryGetValue(defaultPackRoot,out var row))return;
            ClearHighlight();
            highlighted=row;
            row.Background=Ink(prefs.Light?"#ccdfbc":"#354730");
            row.BringIntoView();
            highlightTimer.Start();
        }
        body.Children.Add(actions);
        body.Children.Add(new ScrollViewer{Content=list,MaxHeight=350});
        body.Children.Add(summary);

        void RefreshList()
        {
            ClearHighlight();rows.Clear();list.Children.Clear();summary.Text=ScanSummary(PackRoots);
            foreach(string root in PackRoots)
            {
                var group=Col(4);
                var title= new SelectableTextBlock{Text=root,FontSize=12,TextWrapping=TextWrapping.Wrap,Foreground=Foreground};
                ToolTip.SetTip(title,root);
                group.Children.Add(title);
                var row=Row(4);
                var open=Btn("",async ()=>
                {
                    var folder=new DirectoryInfo(root);
                    var owner=TopLevel.GetTopLevel(body) ?? this;
                    if(!folder.Exists || !await owner.Launcher.LaunchDirectoryInfoAsync(folder))
                        summary.Text="Не удалось открыть папку. Проверьте, что каталог доступен.";
                },"Открыть папку");
                open.Content=ToolIcons.Folder(Foreground!);
                open.Padding=new Thickness(5,4);
                Avalonia.Automation.AutomationProperties.SetName(open,"Открыть папку "+root);
                row.Children.Add(open);
                row.Children.Add(Act("Сканировать",()=>{packLibrary.Scan(root);RefreshList();},"Сканировать только этот каталог"));
                row.Children.Add(Act("Убрать",()=>
                {
                    SavePreferences(prefs with { PackRoots=PackRoots.Where(p=>!PackLibrary.Paths.Equals(p,root)).ToArray() });
                    packLibrary.Remove(root);RefreshList();
                },"Убрать из списка каталогов"));
                if(packLibrary.Result(root) is {} result)
                {
                    var count=Text(result.Errors.Count==0?$"{result.Tiles.Count} тайлов":$"Ошибок: {result.Errors.Count}",11,Muted);
                    if(result.Errors.Count>0)ToolTip.SetTip(count,string.Join("\n",result.Errors.Take(5)));
                    row.Children.Add(count);
                }
                group.Children.Add(row);
                var card=new Border{Child=group,Padding=new Thickness(6,4),CornerRadius=new CornerRadius(5),
                    Background=Brushes.Transparent};
                rows.Add(root,card);list.Children.Add(card);
            }
            if(PackRoots.Length==0)list.Children.Add(Text("Каталогов нет",12,Muted));
        }

        actions.Children.Add(Btn("+ Каталог",async ()=>
        {
            var owner=TopLevel.GetTopLevel(body) ?? this;
            var folders=await owner.StorageProvider.OpenFolderPickerAsync(new(){Title="Выбрать каталоги с паками",AllowMultiple=true});
            var added=folders.Select(f=>f.TryGetLocalPath()).OfType<string>().Select(PackLibrary.Normalize)
                .Distinct(PackLibrary.Paths).Except(PackRoots,PackLibrary.Paths).ToArray();
            if(added.Length==0)return;
            SavePreferences(prefs with { PackRoots=[..PackRoots,..added] });
            packLibrary.ScanAll(added);RefreshList();
        }));
        actions.Children.Add(Act("Сканировать все",()=>{packLibrary.ScanAll(PackRoots);RefreshList();}));
        actions.Children.Add(Act("Папка по умолчанию",()=>
        {
            if(PackRoots.Contains(defaultPackRoot,PackLibrary.Paths))
            {
                HighlightDefault();
                return;
            }
            packLibrary.InitializeDefaults();
            SavePreferences(prefs with { PackRoots=[..PackRoots,defaultPackRoot] });
            packLibrary.Scan(defaultPackRoot);RefreshList();HighlightDefault();
        },"Подключить встроенную папку packs"));
        RefreshList();
        try { await Dialog("Каталоги паков",body,"Готово"); }
        finally { ClearHighlight(); }
        if(active!=null)SetStatus(ScanSummary(PackRoots));
        Build();
    }
}
