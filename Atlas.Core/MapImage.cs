using SkiaSharp;

namespace Atlas.Core;

public static class MapImage
{
    public static SKBitmap Render(World m,int cell=32)
    {
        if(cell is < 1 or > 32) throw new ArgumentOutOfRangeException(nameof(cell));
        var bitmap=new SKBitmap(new SKImageInfo(m.Width*cell,m.Height*cell,SKColorType.Bgra8888,SKAlphaType.Premul));
        using var c=new SKCanvas(bitmap);
        using var p=new SKPaint();
        c.Clear(SKColors.Transparent);
        if(m.Background!=null)
        {
            using var bg=SKBitmap.Decode(m.Background);
            c.DrawBitmap(bg,new SKRect(0,0,bitmap.Width,bitmap.Height),p);
        }
        var textures=new Dictionary<string,SKBitmap>();
        try
        {
            var used=m.Ground.Concat(m.Objects).OfType<string>().ToHashSet();
            foreach(var t in m.Tiles.Where(t=>used.Contains(t.Id))) textures[t.Id]=SKBitmap.Decode(t.Png);
            foreach(var layer in new[]{m.Ground,m.Objects})
            {
                for(int i=0;i<layer.Length;i++)
                {
                    if(layer[i] is not string id) continue;
                    int x=(i%m.Width)*cell, y=(i/m.Width)*cell;
                    c.DrawBitmap(textures[id],new SKRect(x,y,x+cell,y+cell),p);
                }
            }
        }
        finally { foreach(var t in textures.Values) t.Dispose(); }
        p.BlendMode=SKBlendMode.SrcATop;
        if(m.Sky!=Sky.Day)
        {
            p.Color=SKColor.Parse(m.Sky==Sky.Moon?"#a81a274d":"#58884a32");
            c.DrawRect(0,0,bitmap.Width,bitmap.Height,p);
        }
        foreach(var light in m.Lights)
        {
            float x=(light.X+.5f)*cell,y=(light.Y+.5f)*cell;
            float radius=cell*(light.Kind switch { Fixture.Torch=>2.8f, Fixture.Lamp=>4.8f,_=>3.7f });
            var glow=SKColor.Parse(light.Kind switch { Fixture.Torch=>"#ebffbb53",Fixture.Lamp=>"#dfd0edff",_=>"#e7ffe08d" });
            using var gradient=SKShader.CreateRadialGradient(new(x,y),radius,[glow,glow.WithAlpha(0)],null,SKShaderTileMode.Clamp);
            p.Color=SKColors.White;p.Shader=gradient;p.BlendMode=SKBlendMode.SrcOver;
            c.DrawCircle(x,y,radius,p);p.Shader=null;
            p.Color=SKColor.Parse("#604b3d");c.DrawRect(x-cell*.07f,y,cell*.14f,cell*.32f,p);
            p.Color=glow.WithAlpha(255);c.DrawCircle(x,y,cell*.16f,p);
        }
        return bitmap;
    }
    public static void Export(World m,string path)
    {
        var format=Path.GetExtension(path).ToLowerInvariant() switch { ".png"=>SKEncodedImageFormat.Png,
            ".jpg" or ".jpeg"=>SKEncodedImageFormat.Jpeg, ".webp"=>SKEncodedImageFormat.Webp,
            _=>throw new ArgumentException("Выберите расширение .png, .jpg или .webp.") };
        using var bmp=Render(m);
        if(format==SKEncodedImageFormat.Jpeg)
        {
            using var c=new SKCanvas(bmp);
            using var p=new SKPaint{Color=SKColors.White,BlendMode=SKBlendMode.DstOver};
            c.DrawRect(0,0,bmp.Width,bmp.Height,p);
        }
        using var data=bmp.Encode(format,95) ?? throw new IOException("Формат недоступен.");
        File.WriteAllBytes(path,data.ToArray());
    }
}

