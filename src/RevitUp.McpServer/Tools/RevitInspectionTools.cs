using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using RevitUp.Core.Layout;
using RevitUp.Core.Models;
using RevitUp.Core.Protocol;

namespace RevitUp.McpServer.Tools;

[McpServerToolType]
public sealed class RevitInspectionTools
{
    private readonly IBridgeClient _bridge;

    public RevitInspectionTools(IBridgeClient bridge)
    {
        _bridge = bridge;
    }

    [McpServerTool(Name = "ping_revit")]
    [Description("Checks whether Autodesk Revit 2026 is running with the RevitUp bridge active, and returns the open project title and read-only status.")]
    public async Task<string> PingRevitAsync(CancellationToken cancellationToken = default)
    {
        var result = await _bridge.SendAsync<object?, PingResult>(BridgeCommands.Ping, null, cancellationToken);
        return JsonSerializer.Serialize(result, BridgeJson.IndentedOptions);
    }

    [McpServerTool(Name = "get_project_inventory")]
    [Description("Inspects the open Revit 2026 project and returns project metadata, firm titleblocks (with bounds and editable parameters), drawings/views, saved renderings, schedules, view templates, text styles, and existing sheets. Always call this first before planning or assembling report sheets.")]
    public async Task<string> GetProjectInventoryAsync(CancellationToken cancellationToken = default)
    {
        var result = await _bridge.SendAsync<object?, ProjectInventory>(BridgeCommands.GetProjectInventory, null, cancellationToken);
        return JsonSerializer.Serialize(result, BridgeJson.IndentedOptions);
    }

    [McpServerTool(Name = "get_schedule_data")]
    [Description("Extracts live headers and rows from a Revit ViewSchedule (such as Room Schedule, Area/GFA Schedule, Unit Mix, or Material Takeoff) so written report narratives match the live BIM model.")]
    public async Task<string> GetScheduleDataAsync(
        [Description("ElementId of the schedule from get_project_inventory (optional if scheduleName is provided).")] long? scheduleId = null,
        [Description("Exact name of the schedule in Revit (optional if scheduleId is provided).")] string? scheduleName = null,
        [Description("Maximum number of body rows to return (default 200, max 2000).")] int maxRows = 200,
        CancellationToken cancellationToken = default)
    {
        var req = new GetScheduleDataRequest
        {
            ScheduleId = scheduleId,
            ScheduleName = scheduleName,
            MaxRows = maxRows
        };

        var result = await _bridge.SendAsync<GetScheduleDataRequest, ScheduleDataResult>(
            BridgeCommands.GetScheduleData, req, cancellationToken);

        return JsonSerializer.Serialize(result, BridgeJson.IndentedOptions);
    }

    [McpServerTool(Name = "list_layout_presets")]
    [Description("Lists all deterministic slot-based sheet layout presets (e.g., FullBleed, TwoColumn, HeroPlusSidebar, PlanPlusSchedule, ThreeUpHeroTop, FourUpGrid) and their valid slot names.")]
    public string ListLayoutPresets()
    {
        var presets = SheetLayoutEngine.DescribePresets();
        return JsonSerializer.Serialize(presets, BridgeJson.IndentedOptions);
    }

    [McpServerTool(Name = "preview_sheet_layout")]
    [Description("Dry-run geometry calculator: computes exact drawable canvas bounds and slot rectangles (in Revit internal feet) for a given titleblock width, height, and layout preset without modifying Revit.")]
    public string PreviewSheetLayout(
        [Description("Titleblock width in feet (e.g., 3.0 for 36in ARCH D, 1.4167 for 17in tabloid).")] double titleBlockWidthFeet,
        [Description("Titleblock height in feet (e.g., 2.0 for 24in ARCH D, 0.9167 for 11in tabloid).")] double titleBlockHeightFeet,
        [Description("Layout preset name: fullBleed, twoColumn, twoRow, heroPlusSidebar, planPlusSchedule, threeUpHeroTop, or fourUpGrid.")] LayoutPreset layout = LayoutPreset.HeroPlusSidebar,
        [Description("True if the titleblock strip runs along the bottom instead of the right edge.")] bool bottomTitleStrip = false)
    {
        var tbBounds = new Rect2D(0, 0, titleBlockWidthFeet, titleBlockHeightFeet);
        var profile = bottomTitleStrip
            ? SheetMarginProfile.StandardBottomTitleStrip
            : SheetMarginProfile.StandardRightTitleStrip;

        var canvas = SheetLayoutEngine.ComputeDrawableCanvas(tbBounds, profile);
        var slots = SheetLayoutEngine.ComputeSlots(tbBounds, layout, profile);

        return JsonSerializer.Serialize(new
        {
            titleBlockBoundsFeet = tbBounds,
            drawableCanvasFeet = canvas,
            layout,
            slots
        }, BridgeJson.IndentedOptions);
    }
}
