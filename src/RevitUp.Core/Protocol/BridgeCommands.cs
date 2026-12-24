namespace RevitUp.Core.Protocol;

/// <summary>
/// Wire command names exchanged between the RevitUp MCP server and the Revit 2026 add-in.
/// </summary>
public static class BridgeCommands
{
    public const string Ping = "ping";
    public const string GetProjectInventory = "get_project_inventory";
    public const string GetScheduleData = "get_schedule_data";
    public const string ExportViewThumbnails = "export_view_thumbnails";
    public const string AssembleSheet = "assemble_sheet";
    public const string PopulateExistingSheet = "populate_existing_sheet";
    public const string AssembleReportPackage = "assemble_report_package";
    public const string ExportSheetPreview = "export_sheet_preview";
    public const string ExportPdfPackage = "export_pdf_package";

    public static readonly IReadOnlySet<string> WriteCommands = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        AssembleSheet,
        PopulateExistingSheet,
        AssembleReportPackage
    };

    public static bool IsWriteCommand(string command) => WriteCommands.Contains(command);
}
