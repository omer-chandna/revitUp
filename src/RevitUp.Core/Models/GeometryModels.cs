namespace RevitUp.Core.Models;

/// <summary>
/// 2D point in Revit sheet coordinates (internal feet).
/// </summary>
public readonly record struct Point2D(double X, double Y);

/// <summary>
/// Axis-aligned 2D rectangle in Revit sheet coordinates (internal feet).
/// Origin (0,0) is typically the bottom-left corner of the titleblock.
/// </summary>
public readonly record struct Rect2D(double MinX, double MinY, double MaxX, double MaxY)
{
    public double Width => Math.Max(0.0, MaxX - MinX);
    public double Height => Math.Max(0.0, MaxY - MinY);
    public Point2D Center => new((MinX + MaxX) / 2.0, (MinY + MaxY) / 2.0);
    public Point2D TopLeft => new(MinX, MaxY);
    public Point2D TopCenter => new((MinX + MaxX) / 2.0, MaxY);

    public bool IsValid => MaxX > MinX && MaxY > MinY;

    public Rect2D Inset(double left, double bottom, double right, double top)
    {
        var minX = MinX + left;
        var minY = MinY + bottom;
        var maxX = MaxX - right;
        var maxY = MaxY - top;
        if (maxX <= minX || maxY <= minY)
        {
            throw new ArgumentException("Insets exceed rectangle bounds.");
        }

        return new Rect2D(minX, minY, maxX, maxY);
    }

    public bool Intersects(Rect2D other, double tolerance = 1e-6)
    {
        return MinX < other.MaxX - tolerance
            && MaxX > other.MinX + tolerance
            && MinY < other.MaxY - tolerance
            && MaxY > other.MinY + tolerance;
    }

    public bool Contains(Rect2D inner, double tolerance = 1e-6)
    {
        return inner.MinX >= MinX - tolerance
            && inner.MaxX <= MaxX + tolerance
            && inner.MinY >= MinY - tolerance
            && inner.MaxY <= MaxY + tolerance;
    }
}

public enum LayoutPreset
{
    FullBleed,
    TwoColumn,
    TwoRow,
    HeroPlusSidebar,
    PlanPlusSchedule,
    ThreeUpHeroTop,
    FourUpGrid
}

public enum SlotAlignment
{
    Center,
    TopLeft,
    TopCenter
}

/// <summary>
/// Margins deducted from the raw titleblock bounding box to find the safe drawable canvas.
/// Ratios are relative to the titleblock width/height unless explicit foot overrides are supplied.
/// </summary>
public sealed class SheetMarginProfile
{
    public double LeftRatio { get; set; } = 0.04;
    public double RightRatio { get; set; } = 0.14;
    public double TopRatio { get; set; } = 0.04;
    public double BottomRatio { get; set; } = 0.05;
    public double GutterRatio { get; set; } = 0.025;

    public double? LeftFeet { get; set; }
    public double? RightFeet { get; set; }
    public double? TopFeet { get; set; }
    public double? BottomFeet { get; set; }
    public double? GutterFeet { get; set; }

    public static SheetMarginProfile StandardRightTitleStrip => new();

    public static SheetMarginProfile StandardBottomTitleStrip => new()
    {
        LeftRatio = 0.04,
        RightRatio = 0.04,
        TopRatio = 0.04,
        BottomRatio = 0.14,
        GutterRatio = 0.025
    };
}

public sealed class LayoutSlot
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public Rect2D Bounds { get; set; }
    public SlotAlignment DefaultAlignment { get; set; } = SlotAlignment.Center;
}

public sealed class LayoutPresetDescriptor
{
    public LayoutPreset Preset { get; set; }
    public string Summary { get; set; } = string.Empty;
    public List<string> SlotNames { get; set; } = [];
    public string RecommendedUse { get; set; } = string.Empty;
}

public sealed class SlotFitEvaluation
{
    public string SlotName { get; set; } = string.Empty;
    public Point2D PlacementPoint { get; set; }
    public Rect2D SlotBounds { get; set; }
    public double ItemWidthFeet { get; set; }
    public double ItemHeightFeet { get; set; }
    public bool FitsInSlot { get; set; }
    public double WidthUtilization { get; set; }
    public double HeightUtilization { get; set; }
    public int? RecommendedScaleDenominator { get; set; }
    public string? Warning { get; set; }
}
