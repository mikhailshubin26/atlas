
namespace Atlas.Core;

public interface ITerrainGenerator { void Fill(World world); }
public static class Terrain
{
    public static World Create(string name,int width,int height,int seed,Generation mode)
    {
        if(width is < 4 or > 128 || height is < 4 or > 128) throw new ArgumentException("Размер стороны — от 4 до 128 клеток.");
        var m = new World { Name = name, Width = width, Height = height, Seed = seed, Mode = mode,
            Ground = new string?[width*height], Objects = new string?[width*height], Tiles = Tileset.Make() };
        ITerrainGenerator generator = mode switch { Generation.Empty => new Blank(), Generation.Random => new Scatter(), _ => new Islands() };
        generator.Fill(m);
        return m;
    }
    private sealed class Blank : ITerrainGenerator { public void Fill(World m) { } }
    private sealed class Scatter : ITerrainGenerator
    {
        public void Fill(World m)
        {
            var random = new Random(m.Seed);
            for (int i=0;i<m.Ground.Length;i++) m.Ground[i]=m.Tiles[random.Next(8)].Id;
        }
    }
    private sealed class Islands : ITerrainGenerator
    {
        public void Fill(World m)
        {
            var noise = new Perlin(m.Seed);
            for(int y=0;y<m.Height;y++)
            for(int x=0;x<m.Width;x++)
            {
                double u=(x+.5)/m.Width, v=(y+.5)/m.Height;
                double n=noise.At(u*3.6+1.3,v*3.2+.8) + .4*noise.At(u*7.2+.4,v*6.4+.2)
                        + .16*noise.At(u*15+.8,v*13+.7);
                double coast = Math.Min(Math.Min(u,1-u),Math.Min(v,1-v));
                n += .16 - Math.Max(0,.19-coast)*3.3;
                m.Ground[y*m.Width+x]=n switch { < -.20 => "deep", < -.07 => "sea", < .025 => "sand",
                    < .26 => "grass", < .48 => "meadow", < .64 => "forest", < .76 => "rock", _ => "snow" };
            }
        }
    }
}
internal sealed class Perlin
{
    private readonly int[] p;
    public Perlin(int seed)
    {
        var order=Enumerable.Range(0,256).ToArray();
        new Random(seed).Shuffle(order);
        p=[..order,..order];
    }
    private static double Fade(double t)=>t*t*t*(t*(t*6-15)+10);
    private static double Mix(double a,double b,double t)=>a+(b-a)*t;
    private static double Grad(int h,double x,double y)=>(h&7) switch
    { 0=>x+y,1=>x-y,2=>-x+y,3=>-x-y,4=>x,5=>-x,6=>y,_=>-y };
    public double At(double x,double y)
    {
        int i=(int)Math.Floor(x)&255,j=(int)Math.Floor(y)&255;
        x-=Math.Floor(x); y-=Math.Floor(y);
        double t=Fade(x);
        return Mix(Mix(Grad(p[p[i]+j],x,y),Grad(p[p[i+1]+j],x-1,y),t),
            Mix(Grad(p[p[i]+j+1],x,y-1),Grad(p[p[i+1]+j+1],x-1,y-1),t),Fade(y));
    }
}

