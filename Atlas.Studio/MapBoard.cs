using Atlas.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Atlas.Studio;

public sealed class MapBoard : Control
{
    private readonly Func<Editor> editor;
    private readonly Action<string> position;
    private Bitmap? preview;
    private Point? previous;
    private (int X,int Y)? last, hover;
    private bool dragging, panning;
    private bool stale=true;
    public Action? ViewChanged { get; set; }
    public Tool Tool { get; set; }
    public Fixture Fixture { get; set; }
    public MapBoard(Func<Editor> editor,Action<string> position)
    {
        this.editor=editor;this.position=position;ClipToBounds=true;
        Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(this,BitmapInterpolationMode.None);
    }
    public void Refresh(){stale=true;InvalidateVisual();}
    public void Release(){preview?.Dispose();preview=null;}
    private Rect Frame()
    {
        var m=editor().Map; var v=m.View;
        double cell=Math.Max(.1,Math.Min((Bounds.Width-40)/m.Width,(Bounds.Height-40)/m.Height))*v.Zoom;
        return new Rect((Bounds.Width-cell*m.Width)/2+v.PanX,(Bounds.Height-cell*m.Height)/2+v.PanY,cell*m.Width,cell*m.Height);
    }
    public override void Render(DrawingContext dc)
    {
        var m=editor().Map;
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(Bounds.Size));
        if(Bounds.Width<1 || Bounds.Height<1) return;
        if(stale)
        {
            using var bmp=MapImage.Render(m);
            var next=new Bitmap(PixelFormat.Bgra8888,AlphaFormat.Premul,bmp.GetPixels(),
                new PixelSize(bmp.Width,bmp.Height),new Vector(96,96),bmp.RowBytes);
            preview?.Dispose();preview=next;stale=false;
        }
        var f=Frame();var cell=f.Width/m.Width;
        var checker1=new SolidColorBrush(Color.Parse("#343e3e"));
        var checker2=new SolidColorBrush(Color.Parse("#3e4847"));
        dc.FillRectangle(checker1,f);
        if(m.Background==null && m.Ground.Contains(null))
            for(int y=0;y<m.Height;y++) for(int x=y%2;x<m.Width;x+=2)
                dc.FillRectangle(checker2,new Rect(f.X+x*cell,f.Y+y*cell,cell,cell));
        if(preview!=null)dc.DrawImage(preview,f);
        if(m.View.Grid && cell>=4)
        {
            var pen=new Pen(new SolidColorBrush(Color.Parse("#40414746")),1);
            for(int x=0;x<=m.Width;x++) dc.DrawLine(pen,new(f.X+x*cell,f.Y),new(f.X+x*cell,f.Bottom));
            for(int y=0;y<=m.Height;y++) dc.DrawLine(pen,new(f.X,f.Y+y*cell),new(f.Right,f.Y+y*cell));
        }
        if(hover is {} h && Tool!=Tool.Hand)
            dc.DrawRectangle(null,new Pen(Brushes.White,1.5),new Rect(f.X+h.X*cell,f.Y+h.Y*cell,cell,cell));
    }
    private (int X,int Y)? Cell(Point pt)
    {
        var f=Frame();var m=editor().Map;
        int x=(int)Math.Floor((pt.X-f.X)*m.Width/f.Width),y=(int)Math.Floor((pt.Y-f.Y)*m.Height/f.Height);
        return x>=0 && x<m.Width && y>=0 && y<m.Height?(x,y):null;
    }
    private void Apply(Point pt)
    {
        var c=Cell(pt); if(c==null){last=null;return;}
        if(c==last)return;
        var e=editor();var (x,y)=c.Value;
        if(Tool==Tool.Light) e.Illuminate(x,y,Fixture);
        else
        {
            var a=last??c.Value;
            int steps=Math.Max(1,Math.Max(Math.Abs(a.X-x),Math.Abs(a.Y-y)));
            for(int i=1;i<=steps;i++)
            {
                int xx=(int)Math.Round(a.X+(x-a.X)*i/(double)steps),yy=(int)Math.Round(a.Y+(y-a.Y)*i/(double)steps);
                if(Tool==Tool.Eraser && e.Map.Lights.Any(l=>l.X==xx && l.Y==yy)) e.Illuminate(xx,yy,null);
                else e.Paint(xx,yy,Tool==Tool.Eraser?null:e.Map.View.Selected);
            }
        }
        last=c;
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);var p=e.GetCurrentPoint(this);
        if(!p.Properties.IsLeftButtonPressed && !p.Properties.IsMiddleButtonPressed)return;
        panning=Tool==Tool.Hand || p.Properties.IsMiddleButtonPressed;
        if(!panning && Cell(p.Position)==null)return;
        dragging=true;previous=p.Position;last=null;e.Pointer.Capture(this);
        if(!panning){editor().Begin();Apply(p.Position);} e.Handled=true;
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var pt=e.GetPosition(this);hover=Cell(pt);
        position(hover is {} h?$"X  {h.X}     Y  {h.Y}":"X  —     Y  —");
        if(dragging && panning && previous is {} prev)
        {
            var v=editor().Map.View;v.PanX+=pt.X-prev.X;v.PanY+=pt.Y-prev.Y;ViewChanged?.Invoke();
        }
        else if(dragging)Apply(pt);
        previous=pt;InvalidateVisual();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    { dragging=false;last=null;e.Pointer.Capture(null); }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    { dragging=false;last=null;base.OnPointerCaptureLost(e); }
    protected override void OnPointerExited(PointerEventArgs e)
    {hover=null;position("X  —     Y  —");InvalidateVisual();}
    public void Zoom(double factor,Point? point=null)
    {
        var v=editor().Map.View;double old=v.Zoom;v.Zoom=Math.Clamp(old*factor,.25,8);
        var anchor=point??new Point(Bounds.Width/2,Bounds.Height/2);
        double dx=anchor.X-Bounds.Width/2,dy=anchor.Y-Bounds.Height/2;
        v.PanX=dx+(v.PanX-dx)*v.Zoom/old;v.PanY=dy+(v.PanY-dy)*v.Zoom/old;
        ViewChanged?.Invoke();InvalidateVisual();
    }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {Zoom(e.Delta.Y>0?1.2:1/1.2,e.GetPosition(this));e.Handled=true;}
}

