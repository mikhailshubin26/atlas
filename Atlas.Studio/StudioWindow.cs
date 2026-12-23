using System.Text.Json;
using Atlas.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Platform.Storage;

namespace Atlas.Studio;

public sealed record Preferences(bool Light=false,string Font="",string[]? PackRoots=null);
public sealed partial class StudioWindow : Window
{
        private sealed class Document(World map, string? path, bool modified, string message)
    {
        public Editor Editor { get; } = new(map);
        public string? Path { get; set; } = path;
        public bool Dirty { get; set; } = modified;
        public string Message { get; set; } = message;
    }
    private readonly List<Document> documents = [];
    private readonly Dictionary<Document, TextBlock> tabLabels = [];
    private Document? active;
    private Editor editor => active!.Editor;
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private World Map => editor.Map;
    private MapBoard board=null!;
    private TextBlock status=null!, coords=null!, zoom=null!, selection=null!;
    private StackPanel palette=null!,tools=null!;
    private Tool tool { get=>Map.View.Tool; set=>Map.View.Tool=value; }
    private Fixture fixture { get=>Map.View.Fixture; set=>Map.View.Fixture=value; }
    private Preferences prefs=new();
    private string pack { get=>Map.View.Pack; set=>Map.View.Pack=value; }
    private string message { get=>active!.Message; set=>active!.Message=value; }
    private bool dirty { get=>active!.Dirty; set=>active!.Dirty=value; }
    private bool closing, checkingClose;
    private ComboBox layerPicker=null!;
    private readonly List<Bitmap> thumbs=[];
        private static readonly string AppData=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"AtlasStudio");
    private readonly string settingsFile;
    private readonly string defaultPackRoot;
    private readonly PackLibrary packLibrary;
    private string[] PackRoots => prefs.PackRoots ?? [defaultPackRoot];
    private IBrush Ink(string hex)=>new SolidColorBrush(Color.Parse(hex));
    private IBrush PanelColor=>Ink(prefs.Light?"#f5f4ef":"#202321");
    private IBrush Back=>Ink(prefs.Light?"#e9e9e2":"#151816");
    private IBrush Stage=>Ink(prefs.Light?"#d7dad0":"#101411");
    private IBrush Muted=>Ink(prefs.Light?"#565f55":"#a5afa4");
    private IBrush Edge=>Ink(prefs.Light?"#c9cec4":"#383e38");
    private IBrush Accent=>Ink(prefs.Light?"#365f28":"#b3dc90");
    public StudioWindow(string? initial) : this(initial, AppData) { }

    public StudioWindow(string? initial,string settingsDirectory)
    {
        settingsFile=Path.Combine(settingsDirectory,"settings.json");
        defaultPackRoot=Path.Combine(settingsDirectory,"packs");
        packLibrary=new PackLibrary(defaultPackRoot);
        Width=1250;Height=800;MinWidth=960;MinHeight=590;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        try { if(File.Exists(settingsFile)) prefs=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(settingsFile))??new(); } catch(IOException){}
        catch(JsonException){}
        string? initializationError=null;
        try { packLibrary.InitializeDefaults(); }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { initializationError=ex.Message; }
        packLibrary.ScanAll(PackRoots);
        var sample=Terrain.Create("Северный архипелаг",52,36,1407,Generation.Perlin);
        sample.View.Zoom=1.5;
        UseDiskDefaults(sample);
        AddDocument(sample,null,false,initializationError??ScanSummary(PackRoots));
        if(initial!=null)
            Opened+=async (_,_)=>await Safe(()=>{OpenDocument(initial);return Task.CompletedTask;});
        Closing+=async (_,e)=>{
            if(closing || !documents.Any(d=>d.Dirty))return;
            e.Cancel=true;
            if(checkingClose)return;
            checkingClose=true;
            try
            {
                foreach(var document in documents.ToArray())
                    if(!await CanLeave(document))return;
                closing=true;Close();
            }
            finally { checkingClose=false; }
        };
        Closed+=(_,_)=>{board.Release();foreach(var b in thumbs)b.Dispose();};
    }
    private void Changed(object? sender,EventArgs e)
    {dirty=true;board.Refresh();UpdateTitle();SetStatus("Есть изменения");}
        private static string TabName(Document d) => $"{(d.Dirty?"• ":"")}{d.Editor.Map.Name}";
    private void UpdateTitle()
    {
        Title=active==null?"Atlas Studio":$"{TabName(active)} — Atlas Studio";
        foreach (var (document,label) in tabLabels) label.Text=TabName(document);
    }
    private void SetStatus(string s){message=s;status.Text=s;}
    private TextBlock Text(string s,double size=13,IBrush? color=null,bool bold=false)=>new()
    {Text=s,FontSize=size,Foreground=color??Foreground,FontWeight=bold?FontWeight.SemiBold:FontWeight.Normal,
        VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    private TextBlock Label(string s)=>Text(s,10,Muted,true);
    private static StackPanel Row(double gap=6)=>new(){Orientation=Orientation.Horizontal,Spacing=gap,VerticalAlignment=VerticalAlignment.Center};
    private static StackPanel Col(double gap=8)=>new(){Spacing=gap};
    private Border Box(Control c,IBrush? color=null,Thickness? pad=null)=>new()
    {Child=c,Background=color??PanelColor,Padding=pad??new Thickness(14),BorderBrush=Edge,BorderThickness=new Thickness(0,0,0,1)};
    private Button Btn(string name,Func<Task> action,string? tip=null,bool active=false)
    {
        var b=new Button{Content=name,FontSize=12,Padding=new Thickness(10,5),MinHeight=28,
            Background=active?Ink(prefs.Light?"#ccdfbc":"#354730"):Brushes.Transparent,
            Foreground=active?Accent:Foreground,CornerRadius=new CornerRadius(5),BorderThickness=new Thickness(0)};
        if(tip!=null)ToolTip.SetTip(b,tip);
        b.Click+=async (_,_)=>await Safe(action);return b;
    }
    private Button Act(string name,Action a,string? tip=null,bool active=false)=>Btn(name,()=>{a();return Task.CompletedTask;},tip,active);
    private async Task Safe(Func<Task> action)
    {
        try { await action(); }
        catch(Exception ex){await Notice("Операция не выполнена",ex.Message);}
    }
    private static void Put(Grid g,Control c,int row=0,int col=0)
    { Grid.SetRow(c,row); Grid.SetColumn(c,col);g.Children.Add(c); }
    private void Build()
    {
        board?.Release();foreach(var b in thumbs)b.Dispose();thumbs.Clear();
        RequestedThemeVariant=prefs.Light?ThemeVariant.Light:ThemeVariant.Dark;
        Background=Back;Foreground=Ink(prefs.Light?"#202820":"#ecf0e9");
        FontFamily=string.IsNullOrWhiteSpace(prefs.Font)?FontFamily.Default:new FontFamily(prefs.Font);
        tabLabels.Clear();
        var root=new Grid{RowDefinitions=new("54,43,*,30")};
        var top=new Grid{ColumnDefinitions=new("210,*,Auto")};
        var brand=Row(10);
        var logo=new Avalonia.Controls.Shapes.Path{Data=Geometry.Parse("M 1,21 L 10,3 L 15,13 L 19,6 L 26,21 Z M 8,17 L 12,17 L 10,12 Z"),Fill=Accent,Width=28,Height=24};
        brand.Children.Add(logo);brand.Children.Add(Text("Atlas Studio",18,null,true));Put(top,brand);
        var actions=Row(1);
        actions.Children.Add(Btn("Создать",NewMap));actions.Children.Add(Btn("Открыть",OpenMap));
        if(active!=null){actions.Children.Add(Btn("Сохранить",()=>Save(false)));actions.Children.Add(Btn("Копия…",()=>Save(true),"Сохранить как"));}
        Put(top,actions,0,1);
        var right=Row(4);if(active!=null)right.Children.Add(Btn("Экспорт ↗",Export,null,true));right.Children.Add(Btn("Настройки",Settings));right.Children.Add(Btn("?",Help,"Справка · F1"));
        Put(top,right,0,2);Put(root,Box(top,PanelColor,new Thickness(16,6)));
        if(active==null)
        {
            var empty=Text("Создайте карту или откройте файл .atlasmap",16,Muted);
            empty.HorizontalAlignment=HorizontalAlignment.Center;Put(root,empty,2);
            Content=root;UpdateTitle();return;
        }
        Put(root,DocumentStrip(),1);
        var area=new Grid{ColumnDefinitions=new("192,*,180")};Put(root,area,2);
        var library=new DockPanel{LastChildFill=true};
        var imports=Col(2);imports.Children.Add(Btn("Обновить паки",RefreshPacks));
        imports.Children.Add(Btn("+  Добавить пак",ImportPack));
        imports.Children.Add(Btn("+  Импорт тайла",ImportTile));DockPanel.SetDock(imports,Dock.Bottom);library.Children.Add(imports);
        var lib=Col(12);lib.Children.Add(Label("БИБЛИОТЕКА"));lib.Children.Add(Text("Тайлы",22,null,true));
        var names=AvailableTiles().Select(t=>t.Pack).Distinct().ToArray();
        if(!names.Contains(pack))pack=names[0];
        var packs=Combo(names,Array.IndexOf(names,pack),i=>{pack=names[i];dirty=true;UpdateTitle();Palette();});
        lib.Children.Add(packs);palette=Col(8);lib.Children.Add(palette);
        library.Children.Add(new ScrollViewer{Content=lib,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        Put(area,Box(library,PanelColor,new Thickness(12,18,12,10)));
        var center=new Grid{RowDefinitions=new("76,*,42")};
        var doc=Col(4);doc.Children.Add(Label("РАБОЧАЯ КАРТА"));doc.Children.Add(Text(Map.Name,22,null,true));
        Put(center,Box(doc,Back,new Thickness(20,12)));
        coords=Text("X  —     Y  —",11,Muted);
        board=new MapBoard(()=>editor,s=>coords.Text=s){Tool=tool,Fixture=fixture};
        board.ViewChanged=()=>{dirty=true;UpdateTitle();zoom.Text=$"{Map.View.Zoom:P0}";};
        Put(center,new Border{Background=Stage,Child=board},1);
        var bar=new Grid{ColumnDefinitions=new("*,Auto")};
        tools=Row(1);Put(bar,tools);
        var scale=Row(0);scale.Children.Add(Act("−",()=>board.Zoom(1/1.2)));
        zoom=Text($"{Map.View.Zoom:P0}",11,Muted);scale.Children.Add(zoom);scale.Children.Add(Act("+",()=>board.Zoom(1.2)));
        scale.Children.Add(Act("Вписать",()=>{Map.View.Zoom=1;Map.View.PanX=Map.View.PanY=0;board.ViewChanged();board.InvalidateVisual();}));
        Put(bar,scale,0,1);Put(center,Box(bar,PanelColor,new Thickness(5,3)),2);Put(area,center,0,1);
        var inspector=Col(10);inspector.Children.Add(Label("ИНСПЕКТОР"));inspector.Children.Add(Text("Карта",20,null,true));
        inspector.Children.Add(Text($"{Map.Width} × {Map.Height} клеток",13,Muted));
        inspector.Children.Add(Text($"Seed   {Map.Seed}",11,Muted));
        void Section(string s){inspector.Children.Add(new Border{Height=1,Background=Edge,Margin=new Thickness(0,5)});inspector.Children.Add(Label(s));}
        Section("АКТИВНЫЙ СЛОЙ");
        layerPicker=Combo(["Рельеф","Объекты"],(int)Map.View.Layer,i=>{Map.View.Layer=(Plane)i;dirty=true;UpdateTitle();});
        inspector.Children.Add(layerPicker);
        var grid=new CheckBox{Content="Сетка",FontSize=12,IsChecked=Map.View.Grid};
        grid.IsCheckedChanged+=(_,_)=>{Map.View.Grid=grid.IsChecked==true;dirty=true;UpdateTitle();board.InvalidateVisual();};
        inspector.Children.Add(grid);Section("ОСВЕЩЕНИЕ");
        inspector.Children.Add(Combo(["Солнце","Луна","Закат"],(int)Map.Sky,i=>{editor.Begin();Map.Sky=(Sky)i;editor.Notify();}));
        inspector.Children.Add(Text("Источник света",12,Muted));
        inspector.Children.Add(Combo(["Факел","Лампа","Фонарь"],(int)fixture,i=>{fixture=(Fixture)i;board.Fixture=fixture;SelectTool(Tool.Light);}));
        Section("ФОНОВОЕ ИЗОБРАЖЕНИЕ");inspector.Children.Add(Btn("Загрузить фон…",ImportBackground));
        if(Map.Background!=null)inspector.Children.Add(Act("Убрать фон",()=>{editor.Begin();Map.Background=null;editor.Notify();Build();}));
        Section("ИСТОРИЯ");var history=Row(1);history.Children.Add(Act("Назад",()=>History(false),"Отменить"));history.Children.Add(Act("Вперёд",()=>History(true),"Повторить"));inspector.Children.Add(history);
        Put(area,Box(new ScrollViewer{Content=inspector},PanelColor,new Thickness(12,18)),0,2);
        var foot=new Grid{ColumnDefinitions=new("*,*,Auto")};status=Text(message,11,Muted);Put(foot,status);
        selection=Text("",11,Muted);Put(foot,selection,0,1);Put(foot,coords,0,2);
        Put(root,Box(foot,Back,new Thickness(14,3)),3);Content=root;Palette();ToolBar();UpdateTitle();
    }
    private ComboBox Combo(string[] names,int index,Action<int> change)
    {
        var c=new ComboBox{ItemsSource=names,SelectedIndex=index,HorizontalAlignment=HorizontalAlignment.Stretch,FontSize=12,MinHeight=28,Padding=new Thickness(7,4)};
        c.SelectionChanged+=(_,_)=>{if(c.SelectedIndex>=0)change(c.SelectedIndex);};return c;
    }
    private void Palette()
    {
        palette.Children.Clear();foreach(var b in thumbs)b.Dispose();thumbs.Clear();
        StackPanel? row=null;int i=0;
        foreach(var tile in AvailableTiles().Where(t=>t.Pack==pack))
        {
            if(i++%2==0){row=Row(6);palette.Children.Add(row);}
            using var stream=new MemoryStream(tile.Png);var bmp=new Bitmap(stream);thumbs.Add(bmp);
            var im=new Image{Source=bmp,Width=66,Height=55,Stretch=Stretch.Uniform};
            Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(im,BitmapInterpolationMode.None);
            var content=Col(4);content.Children.Add(new Border{Background=Stage,Child=im,ClipToBounds=true,CornerRadius=new CornerRadius(3)});
            content.Children.Add(Text(tile.Name,11));
            var btn=Act(tile.Name,()=>SelectTile(tile),tile.Name);
            btn.Content=content;btn.Padding=new Thickness(3);btn.BorderThickness=new Thickness(1);
            btn.BorderBrush=tile.Id==Map.View.Selected?Accent:Brushes.Transparent;row!.Children.Add(btn);
        }
        selection.Text=Map.Tiles.First(t=>t.Id==Map.View.Selected).Name;
    }
    private void ToolBar()
    {
        tools.Children.Clear();
        string[] labels=["Кисть · B","Ластик · E","Рука — перетаскивание · H","Свет · L"];
        foreach(Tool t in Enum.GetValues<Tool>())
        {
            string label=labels[(int)t];
            var button=Act("",()=>SelectTool(t),label,t==tool);
            button.Content=ToolIcons.Create((int)t,t==tool?Accent:Foreground!);
            Avalonia.Automation.AutomationProperties.SetName(button,label);
            tools.Children.Add(button);
        }
    }
    private void SelectTool(Tool t){tool=t;board.Tool=t;dirty=true;UpdateTitle();ToolBar();}
    private void History(bool redo){if(redo)editor.Redo();else editor.Undo();Build();}
    private Control DocumentStrip()
    {
        var strip=Row(3);
        foreach(var document in documents)
        {
            bool selected=document==active;
            var tab=Row(0);
            var tabFill=selected?Ink(prefs.Light?"#ccdfbc":"#354730"):Brushes.Transparent;
            var label=Text(TabName(document),12,selected?Accent:Foreground);
            label.MaxWidth=160;tabLabels[document]=label;
            var select=Act("",()=>Activate(document),document.Editor.Map.Name);
            select.Content=label;select.Foreground=label.Foreground;
            select.Padding=new Thickness(10,4,0,4);
            Avalonia.Automation.AutomationProperties.SetName(select,document.Editor.Map.Name);
            tab.Children.Add(select);
            var close=Btn("×",()=>CloseDocument(document),"Закрыть "+document.Editor.Map.Name);
            close.Foreground=label.Foreground;close.Padding=new Thickness(4,4,7,4);tab.Children.Add(close);
            strip.Children.Add(new Border{Background=tabFill,CornerRadius=new CornerRadius(5),Child=tab});
        }
        strip.Children.Add(Btn("+",NewMap,"Создать карту"));
        return new ScrollViewer{Content=strip,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Padding=new Thickness(9,0)};
    }

    private void AddDocument(World map,string? path,bool modified,string message)
    {
        var document=new Document(map,path,modified,message);
        document.Editor.Changed+=Changed;
        documents.Add(document);
        Activate(document);
    }

    private void Activate(Document document)
    {
        if(active==document)return;
        active=document;Build();
        if(tabLabels.TryGetValue(document,out var label))label.BringIntoView();
    }

    private void OpenDocument(string path)
    {
        path=Path.GetFullPath(path);
        var existing=documents.FirstOrDefault(d=>PathComparer.Equals(path,d.Path));
        if(existing!=null){Activate(existing);return;}
        AddDocument(WorldFile.Load(path),path,false,"Карта открыта");
    }

    private async Task CloseDocument(Document document)
    {
        if(!await CanLeave(document))return;
        int index=documents.IndexOf(document);
        if(index<0)return;
        document.Editor.Changed-=Changed;
        documents.RemoveAt(index);
        if(active==document)
            active=documents.Count==0?null:documents[Math.Min(index,documents.Count-1)];
        Build();
    }
}
