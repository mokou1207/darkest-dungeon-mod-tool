using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace DarkestDungeonModTool.App.Infrastructure;

/// <summary>拖拽排序时在目标插入位置绘制的横线指示器。</summary>
public sealed class InsertionAdorner : Adorner
{
    private static readonly Pen LinePen = CreateLinePen();
    private static readonly Brush DotBrush = CreateDotBrush();
    private double _positionY;

    public InsertionAdorner(UIElement adornedElement) : base(adornedElement)
    {
        IsHitTestVisible = false;
    }

    public void UpdatePosition(double y)
    {
        _positionY = y;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var width = AdornedElement.RenderSize.Width;
        if (width <= 16) return;
        var height = AdornedElement.RenderSize.Height;
        var y = Math.Clamp(_positionY, 2, Math.Max(2, height - 2));

        drawingContext.DrawLine(LinePen, new Point(8, y), new Point(width - 8, y));
        drawingContext.DrawEllipse(DotBrush, null, new Point(8, y), 3, 3);
        drawingContext.DrawEllipse(DotBrush, null, new Point(width - 8, y), 3, 3);
    }

    private static Pen CreateLinePen()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0xE3, 0xBE, 0x7C));
        brush.Freeze();
        var pen = new Pen(brush, 2);
        pen.Freeze();
        return pen;
    }

    private static Brush CreateDotBrush()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0xE3, 0xBE, 0x7C));
        brush.Freeze();
        return brush;
    }
}
