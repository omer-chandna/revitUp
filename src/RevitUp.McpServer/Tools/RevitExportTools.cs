using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using RevitUp.Core.Models;
using RevitUp.Core.Protocol;

namespace RevitUp.McpServer.Tools;

[McpServerToolType]
public sealed class RevitExportTools
{
    private readonly IBridgeClient _bridge;

    public RevitExportTools(IBridgeClient bridge)
    {
        _bridge = bridge;
    }

    [McpServerTool(Name = "export_view_thumbnails")]
    [Description("Exports lightweight PNG thumbnails of Revit views and saved renderings (up to 12 per call) and returns them as visual images so you can inspect each drawing/render before deciding sheet layout and writing accurate captions.")]
    public async Task<CallToolResult> ExportViewThumbnailsAsync(
        [Description("List of Revit ElementIds for views or saved renderings from get_project_inventory.")] long[] viewIds,
        [Description("Horizontal pixel size for each thumbnail (default 1024, range 256-2048).")] int pixelSize = 1024,
        CancellationToken cancellationToken = default)
    {
        var req = new ExportThumbnailsRequest
        {
            ViewIds = viewIds.ToList(),
            PixelSize = pixelSize,
            IncludeBase64 = true
        };

        var result = await _bridge.SendAsync<ExportThumbnailsRequest, ExportThumbnailsResult>(
            BridgeCommands.ExportViewThumbnails, req, cancellationToken);

        var content = new List<ContentBlock>();
        var metadata = result.Images.Select(img => new
        {
            img.ViewId,
            img.ViewName,
            img.ViewType,
            img.FilePath,
            img.Error
        });

        content.Add(new TextContentBlock
        {
            Text = JsonSerializer.Serialize(metadata, BridgeJson.IndentedOptions)
        });

        foreach (var img in result.Images)
        {
            if (!string.IsNullOrEmpty(img.Base64Png))
            {
                content.Add(new ImageContentBlock
                {
                    Data = Convert.FromBase64String(img.Base64Png),
                    MimeType = img.MimeType
                });
            }
        }

        return new CallToolResult { Content = content };
    }

    [McpServerTool(Name = "export_sheet_preview")]
    [Description("Exports a Revit sheet as a PNG preview image and returns it for visual QA so you can verify viewport alignment, scale, margins, and text overflow before final PDF export.")]
    public async Task<CallToolResult> ExportSheetPreviewAsync(
        [Description("ElementId of the sheet to preview (optional if sheetNumber is provided).")] long? sheetId = null,
        [Description("Sheet number to preview, e.g. 'A001' (optional if sheetId is provided).")] string? sheetNumber = null,
        [Description("Horizontal pixel resolution (default 1600, range 512-3000).")] int pixelSize = 1600,
        CancellationToken cancellationToken = default)
    {
        var req = new ExportSheetPreviewRequest
        {
            SheetId = sheetId,
            SheetNumber = sheetNumber,
            PixelSize = pixelSize,
            IncludeBase64 = true
        };

        var img = await _bridge.SendAsync<ExportSheetPreviewRequest, ExportedImageItem>(
            BridgeCommands.ExportSheetPreview, req, cancellationToken);

        var content = new List<ContentBlock>
        {
            new TextContentBlock
            {
                Text = JsonSerializer.Serialize(new
                {
                    img.ViewId,
                    img.ViewName,
                    img.ViewType,
                    img.FilePath,
                    img.Error
                }, BridgeJson.IndentedOptions)
            }
        };

        if (!string.IsNullOrEmpty(img.Base64Png))
        {
            content.Add(new ImageContentBlock
            {
                Data = Convert.FromBase64String(img.Base64Png),
                MimeType = img.MimeType
            });
        }

        return new CallToolResult { Content = content };
    }

    [McpServerTool(Name = "export_pdf_package")]
    [Description("Exports selected Revit sheets to a combined (or individual) publication-grade 300 DPI PDF using Revit 2026's native PDFExportOptions.")]
    public async Task<string> ExportPdfPackageAsync(
        [Description("Sheet numbers to include in the PDF, e.g. ['A001', 'A101', 'A201'] (optional if sheetIds provided).")] string[]? sheetNumbers = null,
        [Description("ElementIds of sheets to include in the PDF (optional if sheetNumbers provided).")] long[]? sheetIds = null,
        [Description("Output directory path (defaults to Documents\\RevitUpExports if omitted).")] string? outputDirectory = null,
        [Description("Output PDF filename without extension (default 'RevitUp_Report').")] string fileName = "RevitUp_Report",
        [Description("True to combine all sheets into a single multi-page PDF; false to export one PDF per sheet.")] bool combineIntoSinglePdf = true,
        CancellationToken cancellationToken = default)
    {
        var req = new ExportPdfPackageRequest
        {
            SheetIds = sheetIds?.ToList(),
            SheetNumbers = sheetNumbers?.ToList(),
            OutputDirectory = outputDirectory ?? string.Empty,
            FileName = fileName,
            CombineIntoSinglePdf = combineIntoSinglePdf
        };

        var result = await _bridge.SendAsync<ExportPdfPackageRequest, ExportPdfPackageResult>(
            BridgeCommands.ExportPdfPackage, req, cancellationToken);

        return JsonSerializer.Serialize(result, BridgeJson.IndentedOptions);
    }
}
