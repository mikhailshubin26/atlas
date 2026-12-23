using Avalonia.Controls;
using Avalonia.Media;

namespace Atlas.Studio;

// Lucide icons, ISC license. See LICENSE-Lucide.txt.
internal static class ToolIcons
{
    private static readonly string[][] Paths =
    [
        ["m14.622 17.897-10.68-2.913", "M18.376 2.622a1 1 0 1 1 3.002 3.002L17.36 9.643a.5.5 0 0 0 0 .707l.944.944a2.41 2.41 0 0 1 0 3.408l-.944.944a.5.5 0 0 1-.707 0L8.354 7.348a.5.5 0 0 1 0-.707l.944-.944a2.41 2.41 0 0 1 3.408 0l.944.944a.5.5 0 0 0 .707 0z", "M9 8c-1.804 2.71-3.97 3.46-6.583 3.948a.507.507 0 0 0-.302.819l7.32 8.883a1 1 0 0 0 1.185.204C12.735 20.405 16 16.792 16 15"],
        ["M21 21H8a2 2 0 0 1-1.42-.587l-3.994-3.999a2 2 0 0 1 0-2.828l10-10a2 2 0 0 1 2.829 0l5.999 6a2 2 0 0 1 0 2.828L12.834 21", "m5.082 11.09 8.828 8.828"],
        ["M18 11V6a2 2 0 0 0-2-2 2 2 0 0 0-2 2", "M14 10V4a2 2 0 0 0-2-2 2 2 0 0 0-2 2v2", "M10 10.5V6a2 2 0 0 0-2-2 2 2 0 0 0-2 2v8", "M18 8a2 2 0 1 1 4 0v6a8 8 0 0 1-8 8h-2c-2.8 0-4.5-.86-5.99-2.34l-3.6-3.6a2 2 0 0 1 2.83-2.82L7 15"],
        ["M15 14c.2-1 .7-1.7 1.5-2.5 1-.9 1.5-2.2 1.5-3.5A6 6 0 0 0 6 8c0 1 .2 2.2 1.5 3.5.7.7 1.3 1.5 1.5 2.5", "M9 18h6", "M10 22h4"],
    ];

    public static Image Create(int index, IBrush color) => Draw(Paths[index],color,19);

    public static Image Folder(IBrush color) => Draw(
        ["M3 5 H9 L11 8 H21 V19 H3 Z"],color,16);

    private static Image Draw(IEnumerable<string> paths, IBrush color,int size)
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing { Brush = Brushes.Transparent, Geometry = Geometry.Parse("M0 0 H24 V24 H0 Z") });
        var pen = new Pen(color, 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        foreach (var path in paths)
            group.Children.Add(new GeometryDrawing { Pen = pen, Geometry = Geometry.Parse(path) });
        return new Image { Width = size, Height = size, Source = new DrawingImage { Drawing = group } };
    }
}
