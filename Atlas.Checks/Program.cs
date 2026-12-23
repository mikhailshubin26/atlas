using Atlas.Core;
using Atlas.Studio;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SkiaSharp;

internal static class Program
{
    private static void Check(bool test,string name)
    { if(!test)throw new Exception(name);Console.WriteLine("OK  "+name); }
    [STAThread]
    public static void Main(string[] args)
    {
        string tmp=Directory.CreateTempSubdirectory("atlas-checks-").FullName;
        try
        {
            var empty=Terrain.Create("Проверка",20,16,5,Generation.Empty);
            var noise=Terrain.Create("Берег",35,28,1407,Generation.Perlin);
            var other=Terrain.Create("Берег",35,28,1407,Generation.Perlin);
            Check(empty.Ground.All(id=>id==null),"Пустая карта");
            Check(noise.Ground.SequenceEqual(other.Ground) && noise.Ground.Distinct().Count()>4,"Перлин, детерминизм и разнообразие");
            Check(!noise.Ground.SequenceEqual(Terrain.Create("Берег",35,28,99,Generation.Perlin).Ground),"Разные зерна");
            Check(Terrain.Create("Тест",20,16,3,Generation.Random).Ground.Distinct().Count()==8,"Случайные тайлы");
            var flowerMap=Terrain.Create("Цветы",4,4,0,Generation.Empty);
            flowerMap.Ground[0]="grass";
            using var plain=MapImage.Render(flowerMap);
            var flowerEditor=new Editor(flowerMap);
            flowerEditor.Paint(0,0,"flowers");
            using var flowering=MapImage.Render(flowerMap);
            int changedPixels=0;
            for(int y=0;y<32;y++)
            for(int x=0;x<32;x++)
                if(plain.GetPixel(x,y)!=flowering.GetPixel(x,y))changedPixels++;
            Check(flowerMap.Ground[0]=="grass" && flowerMap.Objects[0]=="flowers" && changedPixels is >0 and <100,
                "Цветы сохраняют текстуру рельефа под прозрачными пикселями");
            Check(new[]{"Дороги","Постройки","Подземелье"}.All(pack=>flowerMap.Tiles.Count(t=>t.Pack==pack)==4),
                "Три новых пака по четыре тайла");
            foreach(var id in new[]{"stones","tree"})
            {
                flowerMap.View.Layer=Plane.Ground;
                flowerEditor.Paint(0,0,id);
                using var result=MapImage.Render(flowerMap);
                int unchanged=0, changed=0;
                for(int y=0;y<32;y++)
                for(int x=0;x<32;x++)
                    if(result.GetPixel(x,y)==plain.GetPixel(x,y))unchanged++;
                    else changed++;
                Check(flowerMap.Ground[0]=="grass" && flowerMap.Objects[0]==id && unchanged>100 && changed>100,
                    $"{id}: видны и объект, и текстура под его прозрачными участками");
            }

            string builtInRoot=Path.Combine(tmp,"builtin","packs");

            var library=new PackLibrary(builtInRoot);
            library.InitializeDefaults();
            Check(File.Exists(Path.Combine(builtInRoot,"Постройки","build-brick.png")) &&
                library.Scan(builtInRoot).Tiles.Count==24,"Встроенные паки разворачиваются в каталог packs");

            string rootA=Directory.CreateDirectory(Path.Combine(tmp,"A")).FullName;
            string rootB=Directory.CreateDirectory(Path.Combine(tmp,"B")).FullName;
            string packA=Directory.CreateDirectory(Path.Combine(rootA,"Тестовый пак")).FullName;
            string packB=Directory.CreateDirectory(Path.Combine(rootB,"Другой пак")).FullName;
            string fileA=Path.Combine(packA,"Квадрат.png");
            string fileB=Path.Combine(packB,"Квадрат.png");
            File.WriteAllBytes(fileA,empty.Tiles[0].Png);
            File.WriteAllBytes(fileB,empty.Tiles[1].Png);
            File.WriteAllText(Path.Combine(packA,"Повреждён.png"),"bad data");
            library.ScanAll([rootA,rootB]);
            var external=library.Tiles([rootA,rootB]).ToArray();
            Check(external.Length==2 && external.Select(t=>t.Id).Distinct().Count()==2 &&
                library.Result(rootA)!.Errors.Count==1,"Общее сканирование и пропуск повреждённого файла");
            File.Delete(fileA);File.Delete(fileB);
            library.Scan(rootA);
            Check(!library.Tiles([rootA]).Any() && library.Tiles([rootB]).Single().Id==external[1].Id,
                "Пересканирование одного каталога сохраняет индекс второго");
            library.Remove(rootB);
            Check(!library.Tiles([rootB]).Any(),"Удаление каталога исключает его тайлы из индекса");

            var detail=Terrain.Create("Текстуры",128,4,0,Generation.Empty);
            detail.Ground[0]="build-brick";
            using var render=MapImage.Render(detail);
            using var tile=SKBitmap.Decode(detail.Tiles.Single(t=>t.Id=="build-brick").Png);
            Check(render.Width==4096 && Enumerable.Range(0,32).All(y=>
                Enumerable.Range(0,32).All(x=>render.GetPixel(x,y)==tile.GetPixel(x,y))),
                "Раствор и кирпич сохраняют все пиксели на широкой карте");

            var editor=new Editor(empty);

int events=0;editor.Changed+=(_,_)=>events++;
            editor.Begin();editor.Paint(2,3,"sand");editor.Undo();Check(editor.Map.Ground[62]==null,"Отмена");
            editor.Redo();Check(editor.Map.Ground[62]=="sand" && events==3,"Повтор и события");
            var m=editor.Map;m.View.Layer=Plane.Objects;editor.Paint(2,3,"hut");
            string pack=Directory.CreateDirectory(Path.Combine(tmp,"Pack")).FullName;
            string image=Path.Combine(pack,"tile.png");File.WriteAllBytes(image,m.Tiles[0].Png);
            var imported=Images.Pack(pack);m.Tiles.AddRange(imported);editor.Paint(0,0,imported[0].Id);
            m.Background=Images.Import(image,false);m.Sky=Sky.Moon;editor.Illuminate(4,4,Fixture.Lamp);
            m.View.Zoom=2;m.View.PanX=17;m.View.Grid=true;
            string path=Path.Combine(tmp,"карта.atlasmap");WorldFile.Save(m,path);File.Delete(image);
            var loaded=WorldFile.Load(path);
            Check(loaded.Objects[62]=="hut" && loaded.Ground[62]=="sand" && loaded.Objects[0]==imported[0].Id,"Два слоя и тайлы из разных паков");
            Check(loaded.Background!.SequenceEqual(m.Background) && loaded.View is {Zoom:2,PanX:17,Grid:true},"Фон и состояние после переноса");
            Check(loaded.Lights.Single()==new Light(4,4,Fixture.Lamp) && loaded.Sky==Sky.Moon,"Освещение после загрузки");
            using(var night=MapImage.Render(loaded))
            {
                var center=night.GetPixel(144,144);loaded.Lights.Clear();
                using var unlit=MapImage.Render(loaded);Check(center!=unlit.GetPixel(144,144),"Светильник меняет изображение");
                loaded.Sky=Sky.Day;using var day=MapImage.Render(loaded);
                Check(day.GetPixel(300,300)!=unlit.GetPixel(300,300),"Лунное и дневное освещение");
            }
            foreach(string ext in new[]{"png","jpg","webp"})
            {
                string outPath=Path.Combine(tmp,"test."+ext);MapImage.Export(loaded,outPath);
                using var img=SKBitmap.Decode(outPath);Check(img.Width==640 && img.Height==512,"Экспорт "+ext);
            }
            AppBuilder.Configure<StudioApp>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
            detail.Ground[detail.Index(64,2)]="build-brick";
            detail.View.Zoom=8;
            var detailEditor=new Editor(detail);
            var boardCheck=new MapBoard(()=>detailEditor,_=>{});
            var proofWindow=new Window{Width=552,Height=200,Content=boardCheck};
            proofWindow.Show();Dispatcher.UIThread.RunJobs();
            using(var proof=proofWindow.CaptureRenderedFrame()!)
            {
                using var buffer=new MemoryStream();proof.Save(buffer);buffer.Position=0;
                using var pixels=SKBitmap.Decode(buffer);
                int x0=pixels.Width/2, y0=pixels.Height/2;
                Check(Enumerable.Range(1,30).All(y=>Enumerable.Range(1,30).All(x=>
                    pixels.GetPixel(x0+x,y0+y)==tile.GetPixel(x,y))),
                    "Холст передаёт текстуру кирпича без потерь при масштабе 1:1");
            }
            proofWindow.Close();
            var win=new StudioWindow(null,Path.Combine(tmp,"studio"));
win.Show();Dispatcher.UIThread.RunJobs();
            using var frame=win.CaptureRenderedFrame()??throw new Exception("Нет кадра окна");
            Check(frame.PixelSize.Width>800 && win.GetVisualDescendants().OfType<MapBoard>().Count()==1,"Окно и холст Avalonia");
            if(args.Length>0)frame.Save(args[0]);
            var board=win.GetVisualDescendants().OfType<MapBoard>().Single();
            var point=board.TranslatePoint(new Point(board.Bounds.Width/2,board.Bounds.Height/2),win)!.Value;
            win.KeyPressQwerty(PhysicalKey.E,RawInputModifiers.None);
            win.KeyReleaseQwerty(PhysicalKey.E,RawInputModifiers.None);
            Check(board.Tool==Tool.Eraser,"Выбор ластика клавишей E");
            win.MouseDown(point,MouseButton.Left);win.MouseUp(point,MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            using var erased=win.CaptureRenderedFrame()!;
            static SKColor Pixel(Avalonia.Media.Imaging.Bitmap b,Point at)
            {
                using var buf=new MemoryStream();b.Save(buf);buf.Position=0;using var pixels=SKBitmap.Decode(buf);
                return pixels.GetPixel((int)at.X+2,(int)at.Y+2);
            }
            Check(Pixel(frame,point)!=Pixel(erased,point),"Мышь стирает тайл на холсте");
            win.KeyPressQwerty(PhysicalKey.Z,RawInputModifiers.Control);
            win.KeyReleaseQwerty(PhysicalKey.Z,RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();using var undone=win.CaptureRenderedFrame()!;
            Check(Pixel(frame,point)==Pixel(undone,point),"Ctrl+Z восстанавливает тайл");
            var create=win.GetVisualDescendants().OfType<Button>().First(b=>Equals(b.Content,"Создать"));
            create.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            var dialog=win.OwnedWindows.Single();
            var dimensions=dialog.GetVisualDescendants().OfType<NumericUpDown>().Take(2).ToArray();
            foreach(var dimension in dimensions) dimension.Text="123456";
            Check(dimensions.Length==2 && dimensions.All(d=>d.Text=="123456" && d.Bounds.Width>=180),
                "Шесть цифр помещаются в обоих полях размера");
            var tip=dialog.GetVisualDescendants().OfType<Control>().Select(c=>ToolTip.GetTip(c)).OfType<string>()
                .Single(t=>t.Contains("зерне"));
            Check(tip.EndsWith('.'),"Подсказка о зерне в диалоге создания");
            var submit=dialog.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Content,"Создать"));
            submit.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Check(dialog.IsVisible && dialog.GetVisualDescendants().OfType<TextBlock>()
                .Any(t=>t.IsVisible && t.Text=="Введите целые размеры от 4 до 128 клеток."),
                "Недопустимый размер оставляет диалог открытым");
            dimensions[0].Text="52";dimensions[1].Text="36";
            if(args.Length>1)
            {
                Dispatcher.UIThread.RunJobs();
                using var dialogFrame=dialog.CaptureRenderedFrame()!;
                dialogFrame.Save(args[1]);
            }
            Check(win.GetVisualDescendants().OfType<Button>().Count(b=>b.Content is Image && ToolTip.GetTip(b) is string)==4,
                "Четыре иконки инструментов с подсказками");
            dialog.GetVisualDescendants().OfType<TextBox>().First(t=>t.Text=="Новая карта").Text="Вторая карта";
            submit.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Check(!dialog.IsVisible && win.Title!.Contains("Вторая карта"),"Создание карты открывает отдельную вкладку");
            Button Tab(string text)=>win.GetVisualDescendants().OfType<Button>()
                .Single(b=>b.Content is TextBlock t && t.Text!.EndsWith(text));
            static void Click(Button b)=>b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Click(Tab("Северный архипелаг"));Dispatcher.UIThread.RunJobs();
            Check(win.Title!.Contains("Северный архипелаг") &&
                win.GetVisualDescendants().OfType<MapBoard>().Single().Tool==Tool.Eraser,
                "Переключение вкладок сохраняет инструмент первой карты");
            Click(Tab("Вторая карта"));Dispatcher.UIThread.RunJobs();
            var tabTitle=Tab("Вторая карта");
            var tabClose=win.GetVisualDescendants().OfType<Button>().Single(b=>Equals(ToolTip.GetTip(b),"Закрыть Вторая карта"));
            Check(tabTitle.GetVisualParent()==tabClose.GetVisualParent() &&
                Math.Abs(tabTitle.Bounds.Right-tabClose.Bounds.Left)<1,"Название и крестик образуют одну вкладку");
            Check(win.GetVisualDescendants().OfType<MapBoard>().Single().Tool==Tool.Brush,
                "У второй карты независимый выбранный инструмент");
            var closeTab=win.GetVisualDescendants().OfType<Button>().Single(b=>Equals(ToolTip.GetTip(b),"Закрыть Вторая карта"));
            Click(closeTab);Dispatcher.UIThread.RunJobs();
            var confirmation=win.OwnedWindows.Single(w=>w.IsVisible);
            Click(confirmation.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Content,"Отмена")));
            Dispatcher.UIThread.RunJobs();
            Check(win.Title!.Contains("Вторая карта"),"Отмена закрытия сохраняет вкладку");
            Click(closeTab);Dispatcher.UIThread.RunJobs();
            confirmation=win.OwnedWindows.Single(w=>w.IsVisible);
            Click(confirmation.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Content,"Пропустить")));
            Dispatcher.UIThread.RunJobs();
            Check(win.Title!.Contains("Северный архипелаг") &&
                !win.GetVisualDescendants().OfType<Button>().Any(b=>Equals(ToolTip.GetTip(b),"Закрыть Вторая карта")),
                "Закрытие вкладки возвращает к соседней карте");

            Click(win.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Content,"Настройки")));
            Dispatcher.UIThread.RunJobs();
            var settings=win.OwnedWindows.Single(w=>w.IsVisible);
            settings.FontFamily=new FontFamily("Courier New");
            var fontPicker=settings.GetVisualDescendants().OfType<ComboBox>().Last();
            var dropdownLabel=(TextBlock)fontPicker.ItemTemplate!.Build("Пример")!;
            var selectedLabel=(TextBlock)fontPicker.SelectionBoxItemTemplate!.Build("Пример")!;
            Check(dropdownLabel.FontFamily.Name=="Arial" && selectedLabel.FontFamily.Name=="Arial",
                "Список шрифтов и выбранное значение отображаются в Arial");

            Click(settings.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Content,"Каталоги паков…")));
            Dispatcher.UIThread.RunJobs();
            var packs=win.OwnedWindows.Single(w=>w.IsVisible);
            Check(packs.GetVisualDescendants().OfType<Button>().Any(b=>Equals(b.Content,"Сканировать все")) &&
                packs.GetVisualDescendants().OfType<Button>().Any(b=>Equals(b.Content,"Сканировать")),
                "В настройках доступны общее и отдельное сканирование");
            var defaultButton=packs.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Content,"Папка по умолчанию"));
            var folderButton=packs.GetVisualDescendants().OfType<Button>().Single(b=>Equals(ToolTip.GetTip(b),"Открыть папку"));
            var folderCard=folderButton.GetVisualAncestors().OfType<Border>().First();
            var previousBackground=folderCard.Background;
            Check(folderButton.Content is Image,"У каталога есть кнопка открытия папки");
            string additional=Path.Combine(tmp,"studio","packs","Детали","Тест.png");
            File.WriteAllBytes(additional,empty.Tiles[0].Png);
            Click(defaultButton);Dispatcher.UIThread.RunJobs();
            Check(folderCard.Background!=previousBackground &&
                packs.GetVisualDescendants().OfType<Button>().Contains(folderButton) &&
                packs.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text=="24 тайлов"),
                "Уже подключённый каталог подсвечивается без пересканирования");
            File.Delete(additional);
            if(args.Length>2)
            {
                using var packFrame=packs.CaptureRenderedFrame()!;
                packFrame.Save(args[2]);
            }
            Click(packs.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Content,"Убрать")));
            Dispatcher.UIThread.RunJobs();
            Check(File.ReadAllText(Path.Combine(tmp,"studio","settings.json")).Contains("\"PackRoots\":[]") &&
                File.Exists(Path.Combine(tmp,"studio","packs","Постройки","build-brick.png")),
                "Удаление каталога сохраняет настройки и оставляет файлы");
            Click(packs.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Content,"Папка по умолчанию")));
            Dispatcher.UIThread.RunJobs();
            Check(packs.GetVisualDescendants().OfType<Button>().Any(b=>Equals(b.Content,"Сканировать")),
                "Встроенный каталог можно повторно подключить");
            packs.Close();
            win.Close();


        }
        finally{Directory.Delete(tmp,true);}
    }
}

