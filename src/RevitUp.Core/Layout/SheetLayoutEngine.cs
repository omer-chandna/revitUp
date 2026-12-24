using RevitUp.Core.Models;

namespace RevitUp.Core.Layout;

/// <summary>
/// Deterministic slot-based 2D layout engine for Autodesk Revit sheets.
/// Converts titleblock dimensions + a high-level LayoutPreset into guaranteed non-overlapping
/// slot rectangles and aligned placement coordinates in Revit internal feet.
/// </summary>
public static class SheetLayoutEngine
{
    private static readonly int[] ImperialStandardScales =
    [
        4, 8, 12, 16, 24, 32, 48, 64, 96, 128, 192, 240, 384, 480, 600, 1200
    ];

    private static readonly int[] MetricStandardScales =
    [
        5, 10, 20, 25, 50, 100, 150, 200, 250, 500, 1000, 2000
    ];

    public static IReadOnlyList<LayoutPresetDescriptor> DescribePresets() =>
    [
        new LayoutPresetDescriptor
        {
            Preset = LayoutPreset.FullBleed,
            Summary = "Single full-canvas slot filling the drawable titleblock area.",
            SlotNames = ["main"],
            RecommendedUse = "Cover hero rendering, site plan, or large floor plan."
        },
        new LayoutPresetDescriptor
        {
            Preset = LayoutPreset.TwoColumn,
            Summary = "Two equal side-by-side vertical columns.",
            SlotNames = ["left", "right"],
            RecommendedUse = "Two floor plans, before/after views, or paired renders."
        },
        new LayoutPresetDescriptor
        {
            Preset = LayoutPreset.TwoRow,
            Summary = "Two stacked horizontal rows.",
            SlotNames = ["top", "bottom"],
            RecommendedUse = "Wide elevations or longitudinal building sections."
        },
        new LayoutPresetDescriptor
        {
            Preset = LayoutPreset.HeroPlusSidebar,
            Summary = "70% main hero visual on the left with top & bottom sidebar slots on the right.",
            SlotNames = ["hero", "sidebar_top", "sidebar_bottom"],
            RecommendedUse = "Cover sheet or presentation sheet with hero render + narrative + key schedule."
        },
        new LayoutPresetDescriptor
        {
            Preset = LayoutPreset.PlanPlusSchedule,
            Summary = "65% drawing area on the left paired with a 35% full-height schedule column on the right.",
            SlotNames = ["plan", "schedule"],
            RecommendedUse = "Floor plan paired with Room/Area schedule or Door/Window schedule."
        },
        new LayoutPresetDescriptor
        {
            Preset = LayoutPreset.ThreeUpHeroTop,
            Summary = "Wide top hero slot (58% height) above two equal bottom slots (42% height).",
            SlotNames = ["hero", "bottom_left", "bottom_right"],
            RecommendedUse = "Exterior hero rendering above two interior renders or key detail views."
        },
        new LayoutPresetDescriptor
        {
            Preset = LayoutPreset.FourUpGrid,
            Summary = "Balanced 2x2 grid of equal quadrants.",
            SlotNames = ["top_left", "top_right", "bottom_left", "bottom_right"],
            RecommendedUse = "Four elevations, four perspective renderings, or unit type comparisons."
        }
    ];

    public static Rect2D ComputeDrawableCanvas(Rect2D titleBlockBounds, SheetMarginProfile? profile = null)
    {
        if (!titleBlockBounds.IsValid)
        {
            throw new ArgumentException("Titleblock bounds must have positive width and height.", nameof(titleBlockBounds));
        }

        var margins = profile ?? SheetMarginProfile.StandardRightTitleStrip;
        var left = margins.LeftFeet ?? (titleBlockBounds.Width * margins.LeftRatio);
        var right = margins.RightFeet ?? (titleBlockBounds.Width * margins.RightRatio);
        var top = margins.TopFeet ?? (titleBlockBounds.Height * margins.TopRatio);
        var bottom = margins.BottomFeet ?? (titleBlockBounds.Height * margins.BottomRatio);

        return titleBlockBounds.Inset(left, bottom, right, top);
    }

    public static IReadOnlyList<LayoutSlot> ComputeSlots(
        Rect2D titleBlockBounds,
        LayoutPreset preset,
        SheetMarginProfile? profile = null)
    {
        var canvas = ComputeDrawableCanvas(titleBlockBounds, profile);
        var margins = profile ?? SheetMarginProfile.StandardRightTitleStrip;
        var gutterX = margins.GutterFeet ?? (canvas.Width * margins.GutterRatio);
        var gutterY = margins.GutterFeet ?? (canvas.Height * margins.GutterRatio);

        return preset switch
        {
            LayoutPreset.FullBleed =>
            [
                new LayoutSlot
                {
                    Name = "main",
                    Description = "Full drawable sheet area",
                    Bounds = canvas,
                    DefaultAlignment = SlotAlignment.Center
                }
            ],

            LayoutPreset.TwoColumn => BuildTwoColumn(canvas, gutterX),
            LayoutPreset.TwoRow => BuildTwoRow(canvas, gutterY),
            LayoutPreset.HeroPlusSidebar => BuildHeroPlusSidebar(canvas, gutterX, gutterY),
            LayoutPreset.PlanPlusSchedule => BuildPlanPlusSchedule(canvas, gutterX),
            LayoutPreset.ThreeUpHeroTop => BuildThreeUpHeroTop(canvas, gutterX, gutterY),
            LayoutPreset.FourUpGrid => BuildFourUpGrid(canvas, gutterX, gutterY),
            _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unsupported layout preset.")
        };
    }

    public static LayoutSlot ResolveSlot(IReadOnlyList<LayoutSlot> slots, string? slotName)
    {
        if (slots.Count == 0)
        {
            throw new InvalidOperationException("Layout produced zero slots.");
        }

        if (string.IsNullOrWhiteSpace(slotName))
        {
            return slots[0];
        }

        var match = slots.FirstOrDefault(s => string.Equals(s.Name, slotName.Trim(), StringComparison.OrdinalIgnoreCase));
        if (match is not null)
        {
            return match;
        }

        var validNames = string.Join(", ", slots.Select(s => s.Name));
        throw new ArgumentException($"Unknown slot '{slotName}'. Valid slots for this layout are: {validNames}.", nameof(slotName));
    }

    /// <summary>
    /// Computes the exact placement coordinate for an item inside a slot and checks whether it fits.
    /// </summary>
    public static SlotFitEvaluation EvaluatePlacement(
        LayoutSlot slot,
        double itemWidthFeet,
        double itemHeightFeet,
        SlotAlignment? alignmentOverride = null,
        int? currentScaleDenominator = null,
        bool usesMetricUnits = false)
    {
        var alignment = alignmentOverride ?? slot.DefaultAlignment;
        var bounds = slot.Bounds;

        var placement = alignment switch
        {
            SlotAlignment.TopLeft => new Point2D(
                bounds.MinX + (itemWidthFeet / 2.0),
                bounds.MaxY - (itemHeightFeet / 2.0)),
            SlotAlignment.TopCenter => new Point2D(
                bounds.Center.X,
                bounds.MaxY - (itemHeightFeet / 2.0)),
            _ => bounds.Center
        };

        var widthUtil = bounds.Width > 0 ? itemWidthFeet / bounds.Width : 0;
        var heightUtil = bounds.Height > 0 ? itemHeightFeet / bounds.Height : 0;
        var fits = itemWidthFeet <= bounds.Width + 1e-4 && itemHeightFeet <= bounds.Height + 1e-4;

        int? recommendedScale = null;
        string? warning = null;

        if (!fits)
        {
            var overflowFactor = Math.Max(widthUtil, heightUtil);
            if (currentScaleDenominator is > 0)
            {
                recommendedScale = SuggestScaleDenominator(currentScaleDenominator.Value, overflowFactor, usesMetricUnits);
                warning = $"Item ({itemWidthFeet:F2}x{itemHeightFeet:F2} ft) exceeds slot '{slot.Name}' ({bounds.Width:F2}x{bounds.Height:F2} ft). Recommended scale: 1:{recommendedScale}.";
            }
            else
            {
                warning = $"Item ({itemWidthFeet:F2}x{itemHeightFeet:F2} ft) exceeds slot '{slot.Name}' ({bounds.Width:F2}x{bounds.Height:F2} ft). Consider cropping or choosing a larger slot.";
            }
        }

        return new SlotFitEvaluation
        {
            SlotName = slot.Name,
            PlacementPoint = placement,
            SlotBounds = bounds,
            ItemWidthFeet = itemWidthFeet,
            ItemHeightFeet = itemHeightFeet,
            FitsInSlot = fits,
            WidthUtilization = Math.Round(widthUtil, 3),
            HeightUtilization = Math.Round(heightUtil, 3),
            RecommendedScaleDenominator = recommendedScale,
            Warning = warning
        };
    }

    /// <summary>
    /// Computes the next standard architectural scale denominator that will shrink an oversized view
    /// to fit comfortably (~92% max fill) inside its slot.
    /// </summary>
    public static int SuggestScaleDenominator(int currentScaleDenominator, double overflowFactor, bool usesMetricUnits = false)
    {
        if (currentScaleDenominator <= 0)
        {
            return usesMetricUnits ? 100 : 96;
        }

        // Target ~92% utilization so view titles and callouts have breathing room.
        var requiredDenominator = (int)Math.Ceiling(currentScaleDenominator * overflowFactor / 0.92);
        var ladder = usesMetricUnits ? MetricStandardScales : ImperialStandardScales;

        foreach (var standard in ladder)
        {
            if (standard >= requiredDenominator)
            {
                return standard;
            }
        }

        return requiredDenominator;
    }

    private static IReadOnlyList<LayoutSlot> BuildTwoColumn(Rect2D c, double gutterX)
    {
        var colW = (c.Width - gutterX) / 2.0;
        return
        [
            new LayoutSlot
            {
                Name = "left",
                Description = "Left column (50%)",
                Bounds = new Rect2D(c.MinX, c.MinY, c.MinX + colW, c.MaxY)
            },
            new LayoutSlot
            {
                Name = "right",
                Description = "Right column (50%)",
                Bounds = new Rect2D(c.MinX + colW + gutterX, c.MinY, c.MaxX, c.MaxY)
            }
        ];
    }

    private static IReadOnlyList<LayoutSlot> BuildTwoRow(Rect2D c, double gutterY)
    {
        var rowH = (c.Height - gutterY) / 2.0;
        return
        [
            new LayoutSlot
            {
                Name = "top",
                Description = "Top row (50%)",
                Bounds = new Rect2D(c.MinX, c.MinY + rowH + gutterY, c.MaxX, c.MaxY)
            },
            new LayoutSlot
            {
                Name = "bottom",
                Description = "Bottom row (50%)",
                Bounds = new Rect2D(c.MinX, c.MinY, c.MaxX, c.MinY + rowH)
            }
        ];
    }

    private static IReadOnlyList<LayoutSlot> BuildHeroPlusSidebar(Rect2D c, double gutterX, double gutterY)
    {
        var usableW = c.Width - gutterX;
        var heroW = usableW * 0.70;
        var sideX = c.MinX + heroW + gutterX;
        var sideRowH = (c.Height - gutterY) / 2.0;

        return
        [
            new LayoutSlot
            {
                Name = "hero",
                Description = "Primary hero area (70% width)",
                Bounds = new Rect2D(c.MinX, c.MinY, c.MinX + heroW, c.MaxY),
                DefaultAlignment = SlotAlignment.Center
            },
            new LayoutSlot
            {
                Name = "sidebar_top",
                Description = "Upper sidebar (30% width) for narrative or project summary",
                Bounds = new Rect2D(sideX, c.MinY + sideRowH + gutterY, c.MaxX, c.MaxY),
                DefaultAlignment = SlotAlignment.TopLeft
            },
            new LayoutSlot
            {
                Name = "sidebar_bottom",
                Description = "Lower sidebar (30% width) for schedule, key plan, or notes",
                Bounds = new Rect2D(sideX, c.MinY, c.MaxX, c.MinY + sideRowH),
                DefaultAlignment = SlotAlignment.TopLeft
            }
        ];
    }

    private static IReadOnlyList<LayoutSlot> BuildPlanPlusSchedule(Rect2D c, double gutterX)
    {
        var usableW = c.Width - gutterX;
        var planW = usableW * 0.65;
        return
        [
            new LayoutSlot
            {
                Name = "plan",
                Description = "Primary drawing canvas (65% width)",
                Bounds = new Rect2D(c.MinX, c.MinY, c.MinX + planW, c.MaxY),
                DefaultAlignment = SlotAlignment.Center
            },
            new LayoutSlot
            {
                Name = "schedule",
                Description = "Right schedule/notes column (35% width)",
                Bounds = new Rect2D(c.MinX + planW + gutterX, c.MinY, c.MaxX, c.MaxY),
                DefaultAlignment = SlotAlignment.TopLeft
            }
        ];
    }

    private static IReadOnlyList<LayoutSlot> BuildThreeUpHeroTop(Rect2D c, double gutterX, double gutterY)
    {
        var usableH = c.Height - gutterY;
        var bottomH = usableH * 0.42;
        var halfW = (c.Width - gutterX) / 2.0;

        return
        [
            new LayoutSlot
            {
                Name = "hero",
                Description = "Top hero visual (58% height)",
                Bounds = new Rect2D(c.MinX, c.MinY + bottomH + gutterY, c.MaxX, c.MaxY)
            },
            new LayoutSlot
            {
                Name = "bottom_left",
                Description = "Bottom-left visual (42% height, 50% width)",
                Bounds = new Rect2D(c.MinX, c.MinY, c.MinX + halfW, c.MinY + bottomH)
            },
            new LayoutSlot
            {
                Name = "bottom_right",
                Description = "Bottom-right visual (42% height, 50% width)",
                Bounds = new Rect2D(c.MinX + halfW + gutterX, c.MinY, c.MaxX, c.MinY + bottomH)
            }
        ];
    }

    private static IReadOnlyList<LayoutSlot> BuildFourUpGrid(Rect2D c, double gutterX, double gutterY)
    {
        var halfW = (c.Width - gutterX) / 2.0;
        var halfH = (c.Height - gutterY) / 2.0;
        var rightX = c.MinX + halfW + gutterX;
        var topY = c.MinY + halfH + gutterY;

        return
        [
            new LayoutSlot
            {
                Name = "top_left",
                Description = "Top-left quadrant",
                Bounds = new Rect2D(c.MinX, topY, c.MinX + halfW, c.MaxY)
            },
            new LayoutSlot
            {
                Name = "top_right",
                Description = "Top-right quadrant",
                Bounds = new Rect2D(rightX, topY, c.MaxX, c.MaxY)
            },
            new LayoutSlot
            {
                Name = "bottom_left",
                Description = "Bottom-left quadrant",
                Bounds = new Rect2D(c.MinX, c.MinY, c.MinX + halfW, c.MinY + halfH)
            },
            new LayoutSlot
            {
                Name = "bottom_right",
                Description = "Bottom-right quadrant",
                Bounds = new Rect2D(rightX, c.MinY, c.MaxX, c.MinY + halfH)
            }
        ];
    }
}
