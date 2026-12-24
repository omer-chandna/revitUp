namespace RevitUp.Core.Models;

public enum SheetItemKind
{
    View,
    Schedule,
    TextNote
}

public sealed class SheetSlotItem
{
    public SheetItemKind Kind { get; set; } = SheetItemKind.View;
    public string SlotName { get; set; } = "main";
    public SlotAlignment? Alignment { get; set; }

    /// <summary>
    /// ElementId of the View, ImageView (rendering), or ViewSchedule to place.
    /// </summary>
    public long? ElementId { get; set; }

    /// <summary>
    /// Optional name lookup if ElementId is not supplied.
    /// </summary>
    public string? ElementName { get; set; }

    /// <summary>
    /// Optional ViewTemplate to apply before placing a view.
    /// </summary>
    public long? ViewTemplateId { get; set; }

    /// <summary>
    /// Optional explicit scale denominator (e.g., 48 for 1/4"=1'-0", 100 for 1:100).
    /// </summary>
    public int? ScaleOverride { get; set; }

    /// <summary>
    /// Automatically adjusts view scale to a clean standard architectural scale if the viewport overflows its slot.
    /// </summary>
    public bool AutoFitScale { get; set; } = true;

    /// <summary>
    /// If true and the view is already placed on another sheet, creates a duplicate view with detailing rather than failing.
    /// </summary>
    public bool DuplicateIfPlaced { get; set; } = true;

    /// <summary>
    /// Prefix used when duplicating an already-placed view (e.g., "Report - ").
    /// </summary>
    public string DuplicatePrefix { get; set; } = "Report - ";

    /// <summary>
    /// Optional title-on-sheet override for placed viewports.
    /// </summary>
    public string? TitleOnSheet { get; set; }

    /// <summary>
    /// Narrative/caption body when Kind == TextNote.
    /// </summary>
    public string? TextContent { get; set; }

    /// <summary>
    /// Optional TextNoteType ElementId when Kind == TextNote.
    /// </summary>
    public long? TextNoteTypeId { get; set; }
}

public sealed class AssembleSheetRequest
{
    public string SheetNumber { get; set; } = string.Empty;
    public string SheetName { get; set; } = string.Empty;
    public long? TitleBlockTypeId { get; set; }
    public string? TitleBlockName { get; set; }
    public LayoutPreset Layout { get; set; } = LayoutPreset.FullBleed;
    public SheetMarginProfile? Margins { get; set; }
    public Dictionary<string, string>? SheetParameters { get; set; }
    public Dictionary<string, string>? TitleBlockParameters { get; set; }
    public List<SheetSlotItem> Items { get; set; } = [];
}

public sealed class PopulateExistingSheetRequest
{
    public long? SheetId { get; set; }
    public string? SheetNumber { get; set; }
    public string? NewSheetName { get; set; }
    public LayoutPreset Layout { get; set; } = LayoutPreset.FullBleed;
    public SheetMarginProfile? Margins { get; set; }
    public bool ClearExistingViewports { get; set; } = false;
    public Dictionary<string, string>? SheetParameters { get; set; }
    public Dictionary<string, string>? TitleBlockParameters { get; set; }
    public List<SheetSlotItem> Items { get; set; } = [];
}

public sealed class AssembleReportPackageRequest
{
    public string TransactionGroupName { get; set; } = "RevitUp: Assemble Report Package";
    public Dictionary<string, string>? ProjectInfoUpdates { get; set; }
    public List<AssembleSheetRequest> NewSheets { get; set; } = [];
    public List<PopulateExistingSheetRequest> ExistingSheets { get; set; } = [];
}

public sealed class PlacedItemSummary
{
    public string SlotName { get; set; } = string.Empty;
    public SheetItemKind Kind { get; set; }
    public long PlacedElementId { get; set; }
    public long? SourceElementId { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool WasDuplicated { get; set; }
    public int? AppliedScale { get; set; }
    public bool FitsInSlot { get; set; } = true;
    public string? Warning { get; set; }
}

public sealed class SheetAssemblyResult
{
    public long SheetId { get; set; }
    public string SheetNumber { get; set; } = string.Empty;
    public string SheetName { get; set; } = string.Empty;
    public LayoutPreset Layout { get; set; }
    public Rect2D DrawableCanvasFeet { get; set; }
    public List<PlacedItemSummary> PlacedItems { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
}

public sealed class ReportPackageResult
{
    public string TransactionGroupName { get; set; } = string.Empty;
    public List<SheetAssemblyResult> Sheets { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
}

public sealed class ExportThumbnailsRequest
{
    public List<long> ViewIds { get; set; } = [];
    public int PixelSize { get; set; } = 1024;
    public bool IncludeBase64 { get; set; } = true;
}

public sealed class ExportedImageItem
{
    public long ViewId { get; set; }
    public string ViewName { get; set; } = string.Empty;
    public string ViewType { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string MimeType { get; set; } = "image/png";
    public string? Base64Png { get; set; }
    public string? Error { get; set; }
}

public sealed class ExportThumbnailsResult
{
    public List<ExportedImageItem> Images { get; set; } = [];
}

public sealed class ExportSheetPreviewRequest
{
    public long? SheetId { get; set; }
    public string? SheetNumber { get; set; }
    public int PixelSize { get; set; } = 1600;
    public bool IncludeBase64 { get; set; } = true;
}

public sealed class ExportPdfPackageRequest
{
    public List<long>? SheetIds { get; set; }
    public List<string>? SheetNumbers { get; set; }
    public string OutputDirectory { get; set; } = string.Empty;
    public string FileName { get; set; } = "RevitUp_Report";
    public bool CombineIntoSinglePdf { get; set; } = true;
    public bool HideCropBoundaries { get; set; } = true;
    public bool HideScopeBoxes { get; set; } = true;
    public bool HideReferencePlanes { get; set; } = true;
}

public sealed class ExportPdfPackageResult
{
    public string OutputDirectory { get; set; } = string.Empty;
    public List<string> ExportedFiles { get; set; } = [];
    public int SheetCount { get; set; }
}
