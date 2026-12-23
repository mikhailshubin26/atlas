using System.Globalization;
using Atlas.Core;

const string help="""
Atlas Studio · командная строка
  generate OUT.atlasmap empty|random|perlin WIDTH HEIGHT SEED [NAME]
  info MAP.atlasmap
  tiles MAP.atlasmap
  paint MAP.atlasmap X Y TILE_ID [ground|objects]
  erase MAP.atlasmap X Y [ground|objects]
  sky MAP.atlasmap day|moon|sunset
  light MAP.atlasmap X Y torch|lamp|lantern|off
  pack MAP.atlasmap DIRECTORY
  tile MAP.atlasmap IMAGE
  background MAP.atlasmap IMAGE|off
  export MAP.atlasmap OUT.png|OUT.jpg|OUT.webp

Координаты начинаются с нуля. Размер каждой стороны — 4…128 клеток.
Команды изменения сохраняют результат в переданный файл карты.
""";
try
{
    if(args.Length==0 || args[0] is "help" or "--help" or "-h"){Console.WriteLine(help);return 0;}
    int Num(int i)=>int.Parse(args[i],CultureInfo.InvariantCulture);
    T Choice<T>(string text) where T:struct,Enum =>
        Enum.TryParse<T>(text,true,out var v) && Enum.IsDefined(v)?v:throw new ArgumentException("Недопустимый вариант: "+text);
    if(args is ["generate",_,_,_,_,_,..] && args.Length<=7)
    {
        WorldFile.Save(Terrain.Create(args.Length==7?args[6]:Path.GetFileNameWithoutExtension(args[1]),Num(3),Num(4),Num(5),Choice<Generation>(args[2])),args[1]);return 0;
    }
    if(args.Length<2)throw new ArgumentException(help);
    var m=WorldFile.Load(args[1]);var editor=new Editor(m);
    switch(args)
    {
        case ["info",_]:
            Console.WriteLine($"{m.Name} · {m.Width} × {m.Height} · {m.Mode} · seed {m.Seed} · {m.Sky} · источников света: {m.Lights.Count}");return 0;
        case ["tiles",_]:
            foreach(var t in m.Tiles)Console.WriteLine($"{t.Id}\t{t.Pack}\t{t.Name}");return 0;
        case ["export",_,var target]: MapImage.Export(m,target);return 0;
        case ["paint",_,_,_,var id,..] when args.Length<=6:
            if(!m.Tiles.Any(t=>t.Id==id))throw new ArgumentException("Неизвестный ID тайла.");
            m.View.Layer=args.Length==6?Choice<Plane>(args[5]):Plane.Ground;editor.Paint(Num(2),Num(3),id);break;
        case ["erase",_,_,_,..] when args.Length<=5:
            m.View.Layer=args.Length==5?Choice<Plane>(args[4]):Plane.Ground;editor.Paint(Num(2),Num(3),null);break;
        case ["sky",_,var sky]:m.Sky=Choice<Sky>(sky);break;
        case ["light",_,_,_,var kind]:editor.Illuminate(Num(2),Num(3),kind=="off"?null:Choice<Fixture>(kind));break;
        case ["pack",_,var dir]:m.Tiles.AddRange(Images.Pack(dir));break;
        case ["tile",_,var path]:m.Tiles.Add(Images.ImportTile(path,"Мои тайлы"));break;
        case ["background",_,var bg]:m.Background=bg=="off"?null:Images.Import(bg,false);break;
        default:throw new ArgumentException(help);
    }
    WorldFile.Save(m,args[1]);return 0;
}
catch(Exception ex){Console.Error.WriteLine(ex.Message);return 1;}

