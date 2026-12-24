namespace RevitUp.Core.Models;

public sealed class PingResult
{
    public string Status { get; set; } = "ok";
    public string RevitVersion { get; set; } = string.Empty;
    public string AddinVersion { get; set; } = "0.1.0";
    public bool ReadOnlyMode { get; set; }
    public bool HasActiveDocument { get; set; }
    public string? ActiveDocumentTitle { get; set; }
}

public sealed class ProjectInventory
{
    public ProjectMetadata Project { get; set; } = new();
    public bool ReadOnlyMode { get; set; }
    public List<TitleBlockInfo> TitleBlocks { get; set; } = [];
    public List<ViewInfo> Views { get; set; } = [];
    public List<ViewInfo> Renderings { get; set; } = [];
    public List<ScheduleInfo> Schedules { get; set; } = [];
    public List<ViewTemplateInfo> ViewTemplates { get; set; } = [];
    public List<TextTypeInfo> TextTypes { get; set; } = [];
    public List<ExistingSheetInfo> ExistingSheets { get; set; } = [];
}

public sealed class ProjectMetadata
{
    public string DocumentTitle { get; set; } = string.Empty;
    public string? FilePath { get; set; }
    public string? ProjectName { get; set; }
    public string? ProjectNumber { get; set; }
    public string? ClientName { get; set; }
    public string? ProjectAddress { get; set; }
    public string? BuildingName { get; set; }
    public string? IssueDate { get; set; }
    public string? Status { get; set; }
    public string? Author { get; set; }
    public string? OrganizationName { get; set; }
    public bool UsesMetricUnits { get; set; }
    public List<string> Levels { get; set; } = [];
}

public sealed class TitleBlockInfo
{
    public long TypeId { get; set; }
    public string FamilyName { get; set; } = string.Empty;
    public string TypeName { get; set; } = string.Empty;
    public double? WidthFeet { get; set; }
    public double? HeightFeet { get; set; }
    public Rect2D? ObservedBoundsFeet { get; set; }
    public List<string> EditableParameters { get; set; } = [];
}

public sealed class ViewInfo
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ViewType { get; set; } = string.Empty;
    public string? LevelName { get; set; }
    public int Scale { get; set; }
    public long? ViewTemplateId { get; set; }
    public string? ViewTemplateName { get; set; }
    public bool IsPlacedOnSheet { get; set; }
    public string? PlacedOnSheetNumber { get; set; }
    public bool IsRendering { get; set; }
    public bool CanDuplicate { get; set; }
}

public sealed class ScheduleInfo
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? CategoryName { get; set; }
    public int RowCount { get; set; }
    public int ColumnCount { get; set; }
    public bool IsTitleblockRevisionSchedule { get; set; }
}

public sealed class ViewTemplateInfo
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ViewType { get; set; } = string.Empty;
}

public sealed class TextTypeInfo
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public double? TextSizeFeet { get; set; }
}

public sealed class ExistingSheetInfo
{
    public long Id { get; set; }
    public string SheetNumber { get; set; } = string.Empty;
    public string SheetName { get; set; } = string.Empty;
    public long? TitleBlockTypeId { get; set; }
    public string? TitleBlockName { get; set; }
    public Rect2D? TitleBlockBoundsFeet { get; set; }
    public int PlacedViewportCount { get; set; }
    public int PlacedScheduleCount { get; set; }
    public Dictionary<string, string> Parameters { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
