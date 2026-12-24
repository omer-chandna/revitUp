using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using RevitUp.Core.Models;
using RevitUp.Core.Protocol;

namespace RevitUp.McpServer.Tools;

[McpServerToolType]
public sealed class RevitSheetTools
{
    private readonly IBridgeClient _bridge;

    public RevitSheetTools(IBridgeClient bridge)
    {
        _bridge = bridge;
    }

    [McpServerTool(Name = "assemble_sheet")]
    [Description("Creates a new Revit sheet using an existing firm titleblock, populates sheet/titleblock parameters, and places Revit views, saved renderings, schedules, and narrative text notes into deterministic non-overlapping layout slots. Wrapped in one Revit Undo entry.")]
    public async Task<string> AssembleSheetAsync(
        [Description("JSON object matching AssembleSheetRequest: { sheetNumber, sheetName, titleBlockTypeId?, titleBlockName?, layout, margins?, sheetParameters?, titleBlockParameters?, items: [{ kind: 'view'|'schedule'|'textNote', slotName, elementId?, elementName?, viewTemplateId?, scaleOverride?, autoFitScale?, duplicateIfPlaced?, titleOnSheet?, textContent?, textNoteTypeId? }] }")]
        string requestJson,
        CancellationToken cancellationToken = default)
    {
        var req = JsonSerializer.Deserialize<AssembleSheetRequest>(requestJson, BridgeJson.Options)
            ?? throw new ArgumentException("Could not parse AssembleSheetRequest JSON.");

        var result = await _bridge.SendAsync<AssembleSheetRequest, SheetAssemblyResult>(
            BridgeCommands.AssembleSheet, req, cancellationToken);

        return JsonSerializer.Serialize(result, BridgeJson.IndentedOptions);
    }

    [McpServerTool(Name = "populate_existing_sheet")]
    [Description("Fills an existing firm template/placeholder sheet already in the Revit model with updated parameters, views, saved renderings, schedules, and narrative text notes using slot-based placement. Wrapped in one Revit Undo entry.")]
    public async Task<string> PopulateExistingSheetAsync(
        [Description("JSON object matching PopulateExistingSheetRequest: { sheetId?, sheetNumber?, newSheetName?, layout, margins?, clearExistingViewports?, sheetParameters?, titleBlockParameters?, items: [...] }")]
        string requestJson,
        CancellationToken cancellationToken = default)
    {
        var req = JsonSerializer.Deserialize<PopulateExistingSheetRequest>(requestJson, BridgeJson.Options)
            ?? throw new ArgumentException("Could not parse PopulateExistingSheetRequest JSON.");

        var result = await _bridge.SendAsync<PopulateExistingSheetRequest, SheetAssemblyResult>(
            BridgeCommands.PopulateExistingSheet, req, cancellationToken);

        return JsonSerializer.Serialize(result, BridgeJson.IndentedOptions);
    }

    [McpServerTool(Name = "assemble_report_package")]
    [Description("Builds an entire multi-sheet architectural report package inside Revit in ONE single Undo transaction group: optionally updates Project Information, populates existing template sheets, and creates new sheets from firm titleblocks.")]
    public async Task<string> AssembleReportPackageAsync(
        [Description("JSON object matching AssembleReportPackageRequest: { transactionGroupName?, projectInfoUpdates?, existingSheets: [...], newSheets: [...] }")]
        string requestJson,
        CancellationToken cancellationToken = default)
    {
        var req = JsonSerializer.Deserialize<AssembleReportPackageRequest>(requestJson, BridgeJson.Options)
            ?? throw new ArgumentException("Could not parse AssembleReportPackageRequest JSON.");

        var result = await _bridge.SendAsync<AssembleReportPackageRequest, ReportPackageResult>(
            BridgeCommands.AssembleReportPackage, req, cancellationToken);

        return JsonSerializer.Serialize(result, BridgeJson.IndentedOptions);
    }
}
