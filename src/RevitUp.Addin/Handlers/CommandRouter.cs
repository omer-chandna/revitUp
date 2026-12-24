using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitUp.Core.Models;
using RevitUp.Core.Protocol;

namespace RevitUp.Addin.Handlers;

public sealed class CommandRouter
{
    public bool ReadOnlyMode { get; set; }

    public BridgeResponse Execute(UIApplication app, BridgeRequest request)
    {
        var activeDoc = app.ActiveUIDocument?.Document;

        if (string.Equals(request.Command, BridgeCommands.Ping, StringComparison.OrdinalIgnoreCase))
        {
            return BridgeResponse.Ok(request.Id, new PingResult
            {
                Status = "ok",
                RevitVersion = app.Application.VersionNumber,
                AddinVersion = "0.1.0",
                ReadOnlyMode = ReadOnlyMode,
                HasActiveDocument = activeDoc is not null,
                ActiveDocumentTitle = activeDoc?.Title
            });
        }

        if (activeDoc is null)
        {
            return BridgeResponse.Fail(
                request.Id,
                "NO_ACTIVE_DOCUMENT",
                "No Revit project document is currently open. Open a .rvt project in Revit 2026 and try again.");
        }

        if (activeDoc.IsFamilyDocument)
        {
            return BridgeResponse.Fail(
                request.Id,
                "FAMILY_DOCUMENT_UNSUPPORTED",
                "The active document is a Family (.rfa). Switch to a Project (.rvt) document.");
        }

        if (ReadOnlyMode && BridgeCommands.IsWriteCommand(request.Command))
        {
            return BridgeResponse.Fail(
                request.Id,
                "READ_ONLY_MODE",
                "RevitUp is currently in Read-Only Mode. Toggle Read-Only Mode off from the RevitUp ribbon panel to allow sheet assembly.");
        }

        return request.Command switch
        {
            BridgeCommands.GetProjectInventory =>
                BridgeResponse.Ok(request.Id, InventoryHandler.GetInventory(activeDoc, ReadOnlyMode)),

            BridgeCommands.GetScheduleData =>
                BridgeResponse.Ok(request.Id, ScheduleHandler.GetScheduleData(
                    activeDoc,
                    request.DeserializePayload<GetScheduleDataRequest>() ?? new GetScheduleDataRequest())),

            BridgeCommands.ExportViewThumbnails =>
                BridgeResponse.Ok(request.Id, ExportHandler.ExportViewThumbnails(
                    activeDoc,
                    request.DeserializePayload<ExportThumbnailsRequest>() ?? new ExportThumbnailsRequest())),

            BridgeCommands.AssembleSheet =>
                BridgeResponse.Ok(request.Id, SheetAssemblyHandler.AssembleSheet(
                    activeDoc,
                    request.DeserializePayload<AssembleSheetRequest>()
                        ?? throw new ArgumentException("Missing assemble_sheet payload."))),

            BridgeCommands.PopulateExistingSheet =>
                BridgeResponse.Ok(request.Id, SheetAssemblyHandler.PopulateExistingSheet(
                    activeDoc,
                    request.DeserializePayload<PopulateExistingSheetRequest>()
                        ?? throw new ArgumentException("Missing populate_existing_sheet payload."))),

            BridgeCommands.AssembleReportPackage =>
                BridgeResponse.Ok(request.Id, SheetAssemblyHandler.AssembleReportPackage(
                    activeDoc,
                    request.DeserializePayload<AssembleReportPackageRequest>()
                        ?? throw new ArgumentException("Missing assemble_report_package payload."))),

            BridgeCommands.ExportSheetPreview =>
                BridgeResponse.Ok(request.Id, ExportHandler.ExportSheetPreview(
                    activeDoc,
                    request.DeserializePayload<ExportSheetPreviewRequest>()
                        ?? throw new ArgumentException("Missing export_sheet_preview payload."))),

            BridgeCommands.ExportPdfPackage =>
                BridgeResponse.Ok(request.Id, ExportHandler.ExportPdfPackage(
                    activeDoc,
                    request.DeserializePayload<ExportPdfPackageRequest>()
                        ?? throw new ArgumentException("Missing export_pdf_package payload."))),

            _ => BridgeResponse.Fail(request.Id, "UNKNOWN_COMMAND", $"Unsupported command '{request.Command}'.")
        };
    }
}
