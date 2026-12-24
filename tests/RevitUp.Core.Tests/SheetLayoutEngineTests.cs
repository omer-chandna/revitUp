using RevitUp.Core.Layout;
using RevitUp.Core.Models;
using Xunit;

namespace RevitUp.Core.Tests;

public sealed class SheetLayoutEngineTests
{
    private static readonly Rect2D ArchD = new(0, 0, 3.0, 2.0); // 36" x 24" in Revit feet

    [Theory]
    [InlineData(LayoutPreset.FullBleed, 1)]
    [InlineData(LayoutPreset.TwoColumn, 2)]
    [InlineData(LayoutPreset.TwoRow, 2)]
    [InlineData(LayoutPreset.HeroPlusSidebar, 3)]
    [InlineData(LayoutPreset.PlanPlusSchedule, 2)]
    [InlineData(LayoutPreset.ThreeUpHeroTop, 3)]
    [InlineData(LayoutPreset.FourUpGrid, 4)]
    public void AllPresets_ProduceNonOverlappingSlotsStrictlyInsideCanvas(LayoutPreset preset, int expectedCount)
    {
        var canvas = SheetLayoutEngine.ComputeDrawableCanvas(ArchD);
        var slots = SheetLayoutEngine.ComputeSlots(ArchD, preset);

        Assert.Equal(expectedCount, slots.Count);

        foreach (var slot in slots)
        {
            Assert.True(slot.Bounds.IsValid);
            Assert.True(canvas.Contains(slot.Bounds), $"Slot '{slot.Name}' escaped drawable canvas.");
        }

        for (var i = 0; i < slots.Count; i++)
        {
            for (var j = i + 1; j < slots.Count; j++)
            {
                Assert.False(
                    slots[i].Bounds.Intersects(slots[j].Bounds),
                    $"Slots '{slots[i].Name}' and '{slots[j].Name}' overlap in preset {preset}.");
            }
        }
    }

    [Fact]
    public void StandardRightTitleStrip_ReservesLargerRightMargin()
    {
        var canvas = SheetLayoutEngine.ComputeDrawableCanvas(ArchD, SheetMarginProfile.StandardRightTitleStrip);

        var leftMargin = canvas.MinX - ArchD.MinX;
        var rightMargin = ArchD.MaxX - canvas.MaxX;

        Assert.True(rightMargin > leftMargin * 3.0);
        Assert.Equal(0.12, leftMargin, 4);
        Assert.Equal(0.42, rightMargin, 4);
    }

    [Fact]
    public void EvaluatePlacement_RecommendsStandardImperialScaleWhenOversized()
    {
        var slots = SheetLayoutEngine.ComputeSlots(ArchD, LayoutPreset.PlanPlusSchedule);
        var planSlot = SheetLayoutEngine.ResolveSlot(slots, "plan");

        // Item is ~1.5x wider than the plan slot at 1/4"=1'-0" (scale 48).
        var eval = SheetLayoutEngine.EvaluatePlacement(
            planSlot,
            itemWidthFeet: planSlot.Bounds.Width * 1.5,
            itemHeightFeet: planSlot.Bounds.Height * 0.8,
            currentScaleDenominator: 48,
            usesMetricUnits: false);

        Assert.False(eval.FitsInSlot);
        Assert.NotNull(eval.RecommendedScaleDenominator);
        // 48 * 1.5 / 0.92 = 78.26 -> next standard imperial scale is 96 (1/8" = 1'-0")
        Assert.Equal(96, eval.RecommendedScaleDenominator);
        Assert.Contains("1:96", eval.Warning);
    }

    [Fact]
    public void EvaluatePlacement_RecommendsStandardMetricScaleWhenOversized()
    {
        var slots = SheetLayoutEngine.ComputeSlots(ArchD, LayoutPreset.TwoColumn);
        var leftSlot = SheetLayoutEngine.ResolveSlot(slots, "left");

        var eval = SheetLayoutEngine.EvaluatePlacement(
            leftSlot,
            itemWidthFeet: leftSlot.Bounds.Width * 1.6,
            itemHeightFeet: leftSlot.Bounds.Height * 0.9,
            currentScaleDenominator: 100,
            usesMetricUnits: true);

        Assert.False(eval.FitsInSlot);
        // 100 * 1.6 / 0.92 = 173.9 -> next standard metric scale is 200 (1:200)
        Assert.Equal(200, eval.RecommendedScaleDenominator);
    }

    [Fact]
    public void ResolveSlot_ThrowsHelpfulErrorWithValidNames()
    {
        var slots = SheetLayoutEngine.ComputeSlots(ArchD, LayoutPreset.HeroPlusSidebar);
        var ex = Assert.Throws<ArgumentException>(() => SheetLayoutEngine.ResolveSlot(slots, "invalid_slot"));

        Assert.Contains("hero", ex.Message);
        Assert.Contains("sidebar_top", ex.Message);
        Assert.Contains("sidebar_bottom", ex.Message);
    }

    [Fact]
    public void DescribePresets_MatchesEveryEnumValue()
    {
        var described = SheetLayoutEngine.DescribePresets().Select(d => d.Preset).ToHashSet();
        foreach (var preset in Enum.GetValues<LayoutPreset>())
        {
            Assert.Contains(preset, described);
        }
    }
}
