using System.Globalization;
using System.Text.Json;
using Atlas.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace Atlas.Studio;

public sealed partial class StudioWindow
{
    private static readonly FilePickerFileType MapType=new("Карта Atlas"){Patterns=["*.atlasmap"]};
    private static readonly FilePickerFileType ImagesType=new("Изображения"){Patterns=["*.png","*.jpg","*.jpeg","*.webp","*.bmp"]};
    private async Task<string?> Pick(string title,FilePickerFileType type)
    {
        var items=await StorageProvider.OpenFilePickerAsync(new(){Title=title,FileTypeFilter=[type]});
        return items.FirstOrDefault()?.TryGetLocalPath();
    }
    private async Task OpenMap()
    {
        string? path=await Pick("Открыть карту",MapType);
        if(path!=null)OpenDocument(path);
    }
    private Task<bool> Save(bool copy) => Save(active!,copy);

    private async Task<bool> Save(Document document,bool copy)
    {
        var map=document.Editor.Map;
        string? path=document.Path;
        if(copy || path==null)
        {
            var target=await StorageProvider.SaveFilePickerAsync(new(){Title="Сохранить карту",SuggestedFileName=map.Name+".atlasmap",DefaultExtension="atlasmap",FileTypeChoices=[MapType]});
            path=target?.TryGetLocalPath();
        }
        if(path==null)return false;
        path=Path.GetFullPath(path);
        if(documents.Any(d=>d!=document && PathComparer.Equals(path,d.Path)))
            throw new IOException("Этот файл уже открыт в другой вкладке.");
        WorldFile.Save(map,path);document.Path=path;document.Dirty=false;
        document.Message="Сохранено · "+Path.GetFileName(path);
        if(document==active)SetStatus(document.Message);
        UpdateTitle();return true;
    }
    private async Task Export()
    {
        var target=await StorageProvider.SaveFilePickerAsync(new(){Title="Экспорт карты",SuggestedFileName=Map.Name,DefaultExtension="png",
            FileTypeChoices=[new("PNG"){Patterns=["*.png"]},new("JPEG"){Patterns=["*.jpg"]},new("WebP"){Patterns=["*.webp"]}]});
        if(target?.TryGetLocalPath() is {} path){MapImage.Export(Map,path);SetStatus("Экспортировано · "+Path.GetFileName(path));}
    }
    private async Task ImportTile()
    {
        if(await Pick("Добавить квадратный тайл",ImagesType) is not {} path)return;
        AddTiles([Images.ImportTile(path,"Мои тайлы")]);
    }
    private async Task ImportPack()
    {
        var dirs=await StorageProvider.OpenFolderPickerAsync(new(){Title="Папка с квадратными изображениями"});
        if(dirs.FirstOrDefault()?.TryGetLocalPath() is {} dir) AddTiles(Images.Pack(dir));
    }
    private void AddTiles(List<Tile> tiles)
    {
        editor.Begin();Map.Tiles.AddRange(tiles);pack=tiles[0].Pack;Map.View.Selected=tiles[0].Id;
        tool=Tool.Brush;editor.Notify();SetStatus($"Добавлено тайлов · {tiles.Count}");Build();
    }
    private async Task ImportBackground()
    {
        if(await Pick("Изображение под тайлами",ImagesType) is not {} path)return;
        byte[] image=Images.Import(path,false);editor.Begin();Map.Background=image;editor.Notify();
        SetStatus("Фон виден под прозрачными и пустыми клетками");Build();
    }
    private Task<string?> Dialog(string title,Control body,params string[] choices) =>
        Dialog(title,body,null,choices);

    private async Task<string?> Dialog(string title,Control body,Func<bool>? validate,params string[] choices)
    {
        var w=new Window{Title=title,Width=440,SizeToContent=SizeToContent.Height,CanResize=false,ShowInTaskbar=false,
            Background=PanelColor,Foreground=Foreground,FontFamily=FontFamily,RequestedThemeVariant=RequestedThemeVariant,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var col=Col(16);col.Margin=new Thickness(22);col.Children.Add(Text(title,21,null,true));col.Children.Add(body);
        var buttons=Row(6);buttons.HorizontalAlignment=HorizontalAlignment.Right;
        foreach(var name in choices)
        {
            var b=Act(name,()=>{if(name!=choices[^1] || validate==null || validate())w.Close(name);},null,name==choices[^1]);buttons.Children.Add(b);
        }
        col.Children.Add(buttons);w.Content=col;
        w.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)w.Close();};
        return await w.ShowDialog<string?>(this);
    }
    private async Task Notice(string title,string body)
    {
        var t=Text(body);t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.None;
        await Dialog(title,t,"Закрыть");
    }
    private async Task<bool> CanLeave(Document document)
    {
        if(!document.Dirty)return true;
        var result=await Dialog("Сохранить изменения?",Text(document.Editor.Map.Name),"Отмена","Пропустить","Сохранить");
        if(result=="Сохранить")
        {
            try{return await Save(document,false);}catch(Exception ex){await Notice("Сохранение не удалось",ex.Message);return false;}
        }
        return result=="Пропустить";
    }
    private async Task NewMap()
    {
        var form=Col(8);var name=new TextBox{Text="Новая карта"};
        form.Children.Add(Label("НАЗВАНИЕ"));form.Children.Add(name);form.Children.Add(Label("ГЕНЕРАЦИЯ"));
        var mode=Combo(["Пустая карта","Случайные тайлы","Шум Перлина"],2,_=>{});form.Children.Add(mode);
        var sizes=Row(12);
        NumericUpDown Number(int value,int min,int max,double width)=>new(){Value=value,Minimum=min,Maximum=max,Increment=1,FormatString="0",Width=width};
        var w=Number(52,0,999999,186);var h=Number(36,0,999999,186);
        foreach(var (label,num) in new[]{("ШИРИНА",w),("ВЫСОТА",h)}){var field=Col(4);field.Children.Add(Label(label));field.Children.Add(num);sizes.Children.Add(field);}
        form.Children.Add(sizes);
        form.Children.Add(Text("Размер карты: от 4 до 128 клеток по каждой стороне.",11,Muted));
        form.Children.Add(Label("ЗЕРНО ГЕНЕРАЦИИ"));
        var seedRow=Row(10);
        var seed=Number(Random.Shared.Next(100000),int.MinValue,int.MaxValue,186);
        seedRow.Children.Add(seed);
        const string explanation="При одинаковых размере, режиме и зерне генератор создаёт одну и ту же карту.";
        var info=new Border{Width=19,Height=19,CornerRadius=new CornerRadius(10),BorderBrush=Muted,
            BorderThickness=new Thickness(1),Background=Brushes.Transparent,VerticalAlignment=VerticalAlignment.Center,Focusable=true};
        var glyph=Text("i",11,Muted,true);
        glyph.HorizontalAlignment=HorizontalAlignment.Center;info.Child=glyph;
        Avalonia.Automation.AutomationProperties.SetName(info,explanation);
        ToolTip.SetTip(info,explanation);seedRow.Children.Add(info);form.Children.Add(seedRow);
        var error=Text("",12,Accent);
        error.IsVisible=false;form.Children.Add(error);
        bool Validate()
        {
            bool valid=w.Value is >=4 and <=128 && h.Value is >=4 and <=128 &&
                w.Value==decimal.Truncate(w.Value.Value) && h.Value==decimal.Truncate(h.Value.Value);
            error.Text="Введите целые размеры от 4 до 128 клеток.";
            error.IsVisible=!valid;
            return valid;
        }
        if(await Dialog("Создать карту",form,Validate,"Отмена","Создать")!="Создать")return;
        var map=Terrain.Create(string.IsNullOrWhiteSpace(name.Text)?"Новая карта":name.Text.Trim(),(int)w.Value!.Value,(int)h.Value!.Value,(int)(seed.Value??0),(Generation)mode.SelectedIndex);
        UseDiskDefaults(map);
        AddDocument(map,null,true,"Новая карта");
    }
    private async Task Settings()
    {
        var form=Col(10);form.Children.Add(Label("ОФОРМЛЕНИЕ"));
        var theme=Combo(["Тёмная тема","Светлая тема"],prefs.Light?1:0,_=>{});form.Children.Add(theme);form.Children.Add(Label("ШРИФТ ИНТЕРФЕЙСА"));
        var fonts=new[]{"Системный"}.Concat(FontManager.Current.SystemFonts.Select(f=>f.Name).Distinct().Order()).ToArray();
        var font=Combo(fonts,Math.Max(0,Array.IndexOf(fonts,prefs.Font)),_=>{});
        var neutralFont=new FontFamily("Arial");
        var fontLabel=new FuncDataTemplate<string>((name,_)=>new TextBlock
        {
            Text=name,FontFamily=neutralFont,TextTrimming=TextTrimming.CharacterEllipsis
        });
        font.FontFamily=neutralFont;
        font.ItemTemplate=fontLabel;
        font.SelectionBoxItemTemplate=fontLabel;
        form.Children.Add(font);
        var result=await Dialog("Настройки",form,"Отмена","Каталоги паков…","Применить");
        if(result=="Каталоги паков…"){await PackSettings();return;}
        if(result!="Применить")return;
        SavePreferences(prefs with { Light=theme.SelectedIndex==1, Font=font.SelectedIndex==0?"":fonts[font.SelectedIndex] });Build();
    }
    private Task Help()=>Notice("Управление", """
        B — кисть, E — ластик, H — рука, L — свет.
        Колесо — масштаб. Перетаскивание средней кнопкой — сдвиг карты. Ластик сначала снимает светильник, затем тайл активного слоя.

        Ctrl / ⌘ + N, O, S — создать, открыть, сохранить.
        Shift + Ctrl / ⌘ + S — сохранить как; Ctrl / ⌘ + W — закрыть вкладку.
        Ctrl / ⌘ + Z — отменить, с Shift — повторить.

        Пак — папка квадратных PNG, JPEG, BMP или WebP. Выберите слой «Объекты» для деталей над рельефом. Фон растягивается под всей картой.

        CLI из папки решения:
        dotnet run --project Atlas.Cli -- help
        Открытие в редакторе:
        dotnet run --project Atlas.Studio -- map.atlasmap
        """);
    protected override async void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);if(e.Handled)return;
        bool mod=(e.KeyModifiers&(KeyModifiers.Control|KeyModifiers.Meta))!=0, shift=e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        Func<Task>? action=(mod,e.Key) switch
        { (true,Key.N)=>NewMap,(true,Key.O)=>OpenMap,(true,Key.S) when active!=null=>()=>Save(shift),(true,Key.W) when active is {} tab=>()=>CloseDocument(tab),(true,Key.Z) when active!=null=>()=>{History(shift);return Task.CompletedTask;},
            (_,Key.F1)=>Help,_=>null };
        if(action!=null){e.Handled=true;await Safe(action);return;}
        if(active!=null && !mod && e.Key is Key.B or Key.E or Key.H or Key.L)
        {SelectTool(e.Key switch{Key.E=>Tool.Eraser,Key.H=>Tool.Hand,Key.L=>Tool.Light,_=>Tool.Brush});e.Handled=true;}
    }
}

