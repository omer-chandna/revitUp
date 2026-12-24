using Autodesk.Revit.DB;
using RevitUp.Core.Models;

namespace RevitUp.Addin.Handlers;

public static class ExportHandler
{
    public static ExportThumbnailsResult ExportViewThumbnails(Document doc, ExportThumbnailsRequest request)
    {
        var pixelSize = Math.Clamp(request.PixelSize, 256, 2048);
        var result = new ExportThumbnailsResult();

        var sessionDir = Path.Combine(Path.GetTempPath(), "RevitUp", "thumbnails", DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff"));
        Directory.CreateDirectory(sessionDir);

        // Cap batch size so a single tool call doesn't stall Revit or blow up LLM context.
        foreach (var viewId in request.ViewIds.Take(12))
        {
            var view = doc.GetElement(new ElementId(viewId)) as View;
            if (view is null || view.IsTemplate)
            {
                result.Images.Add(new ExportedImageItem
                {
                    ViewId = viewId,
                    Error = $"View {viewId} not found or is a template."
                });
                continue;
            }

            result.Images.Add(ExportSingleViewPng(doc, view, sessionDir, pixelSize, request.IncludeBase64));
        }

        return result;
    }

    public static ExportedImageItem ExportSheetPreview(Document doc, ExportSheetPreviewRequest request)
    {
        var sheet = SheetAssemblyHandler.ResolveExistingSheet(doc, request.SheetId, request.SheetNumber)
            ?? throw new ArgumentException("Sheet not found. Provide a valid sheetId or sheetNumber.");

        var pixelSize = Math.Clamp(request.PixelSize, 512, 3000);
        var sessionDir = Path.Combine(Path.GetTempPath(), "RevitUp", "previews", DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff"));
        Directory.CreateDirectory(sessionDir);

        return ExportSingleViewPng(doc, sheet, sessionDir, pixelSize, request.IncludeBase64);
    }

    public static ExportPdfPackageResult ExportPdfPackage(Document doc, ExportPdfPackageRequest request)
    {
        var sheetIds = ResolveTargetSheetIds(doc, request.SheetIds, request.SheetNumbers);
        if (sheetIds.Count == 0)
        {
            throw new ArgumentException("No matching sheets found to export. Provide sheetIds or sheetNumbers.");
        }

        var outputDir = string.IsNullOrWhiteSpace(request.OutputDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "RevitUpExports")
            : request.OutputDirectory.Trim();

        Directory.CreateDirectory(outputDir);

        var safeFileName = string.IsNullOrWhiteSpace(request.FileName)
            ? "RevitUp_Report"
            : Path.GetFileNameWithoutExtension(request.FileName.Trim());

        var beforeFiles = Directory.GetFiles(outputDir, "*.pdf")
            .ToDictionary(f => f, f => File.GetLastWriteTimeUtc(f), StringComparer.OrdinalIgnoreCase);

        var pdfOptions = new PDFExportOptions
        {
            Combine = request.CombineIntoSinglePdf,
            FileName = safeFileName,
            HideCropBoundaries = request.HideCropBoundaries,
            HideScopeBoxes = request.HideScopeBoxes,
            HideReferencePlane = request.HideReferencePlanes,
            AlwaysUseRaster = false,
            ColorDepth = ColorDepthType.Color,
            ExportQuality = PDFExportQualityType.DPI300
        };

        var exported = doc.Export(outputDir, sheetIds, pdfOptions);
        if (!exported)
        {
            throw new InvalidOperationException("Revit PDF export returned false. Verify sheet viewports and output directory permissions.");
        }

        var exportedFiles = Directory.GetFiles(outputDir, "*.pdf")
            .Where(f => !beforeFiles.TryGetValue(f, out var prevTime) || File.GetLastWriteTimeUtc(f) > prevTime)
            .OrderBy(f => f)
            .ToList();

        return new ExportPdfPackageResult
        {
            OutputDirectory = outputDir,
            ExportedFiles = exportedFiles,
            SheetCount = sheetIds.Count
        };
    }

    private static ExportedImageItem ExportSingleViewPng(
        Document doc,
        View view,
        string rootDir,
        int pixelSize,
        bool includeBase64)
    {
        var itemDir = Path.Combine(rootDir, $"v_{view.Id.Value}");
        Directory.CreateDirectory(itemDir);

        try
        {
            var basePath = Path.Combine(itemDir, "export");
            var options = new ImageExportOptions
            {
                ExportRange = ExportRange.SetOfViews,
                FilePath = basePath,
                HLRandWFViewsFileType = ImageFileType.PNG,
                ShadowViewsFileType = ImageFileType.PNG,
                ImageResolution = ImageResolution.DPI_150,
                ZoomType = ZoomFitType.FitToPage,
                PixelSize = pixelSize,
                FitDirection = FitDirectionType.Horizontal
            };

            options.SetViewsAndSheets(new List<ElementId> { view.Id });
            doc.ExportImage(options);

            var pngPath = Directory.GetFiles(itemDir, "*.png").FirstOrDefault();
            if (pngPath is null)
            {
                return new ExportedImageItem
                {
                    ViewId = view.Id.Value,
                    ViewName = view.Name,
                    ViewType = view.ViewType.ToString(),
                    Error = "Revit ExportImage completed but produced no PNG output."
                };
            }

            string? base64 = includeBase64 ? Convert.ToBase64String(File.ReadAllBytes(pngPath)) : null;

            return new ExportedImageItem
            {
                ViewId = view.Id.Value,
                ViewName = view.Name,
                ViewType = view.ViewType.ToString(),
                FilePath = pngPath,
                MimeType = "image/png",
                Base64Png = base64
            };
        }
        catch (Exception ex)
        {
            return new ExportedImageItem
            {
                ViewId = view.Id.Value,
                ViewName = view.Name,
                ViewType = view.ViewType.ToString(),
                Error = $"{ex.GetType().Name}: {ex.Message}"
            };
        }
    }

    private static IList<ElementId> ResolveTargetSheetIds(
        Document doc,
        List<long>? sheetIds,
        List<string>? sheetNumbers)
    {
        var resolved = new List<ElementId>();
        var seen = new HashSet<long>();

        if (sheetIds is { Count: > 0 })
        {
            foreach (var id in sheetIds)
            {
                if (seen.Add(id) && doc.GetElement(new ElementId(id)) is ViewSheet)
                {
                    resolved.Add(new ElementId(id));
                }
            }
        }

        if (sheetNumbers is { Count: > 0 })
        {
            var numberSet = new HashSet<string>(sheetNumbers.Select(n => n.Trim()), StringComparer.OrdinalIgnoreCase);
            var sheets = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSheet))
                .Cast<ViewSheet>()
                .Where(s => numberSet.Contains(s.SheetNumber))
                .OrderBy(s => s.SheetNumber);

            foreach (var sheet in sheets)
            {
                if (seen.Add(sheet.Id.Value))
                {
                    resolved.Add(sheet.Id);
                }
            }
        }

        return resolved;
    }
}
