using Autodesk.Revit.DB;
using RevitUp.Addin.Bridge;
using RevitUp.Core.Layout;
using RevitUp.Core.Models;

namespace RevitUp.Addin.Handlers;

/// <summary>
/// Populates Revit sheets natively using firm titleblocks, views, saved renderings, schedules,
/// and text styles with deterministic slot-based placement and single-Undo TransactionGroup safety.
/// </summary>
public static class SheetAssemblyHandler
{
    public static SheetAssemblyResult AssembleSheet(Document doc, AssembleSheetRequest request)
    {
        using var group = new TransactionGroup(doc, $"RevitUp: Assemble Sheet {request.SheetNumber}");
        group.Start();

        var result = AssembleSheetInternal(doc, request);

        group.Assimilate();
        return result;
    }

    public static SheetAssemblyResult PopulateExistingSheet(Document doc, PopulateExistingSheetRequest request)
    {
        using var group = new TransactionGroup(doc, $"RevitUp: Populate Sheet {request.SheetNumber ?? request.SheetId?.ToString()}");
        group.Start();

        var result = PopulateExistingSheetInternal(doc, request);

        group.Assimilate();
        return result;
    }

    public static ReportPackageResult AssembleReportPackage(Document doc, AssembleReportPackageRequest request)
    {
        var groupName = string.IsNullOrWhiteSpace(request.TransactionGroupName)
            ? "RevitUp: Assemble Report Package"
            : request.TransactionGroupName;

        var packageResult = new ReportPackageResult
        {
            TransactionGroupName = groupName
        };

        using var group = new TransactionGroup(doc, groupName);
        group.Start();

        if (request.ProjectInfoUpdates is { Count: > 0 })
        {
            using var tx = StartSilentTransaction(doc, "RevitUp: Update Project Info", out var failures);
            ApplyStringParameters(doc.ProjectInformation, request.ProjectInfoUpdates, packageResult.Warnings);
            tx.Commit();
            packageResult.Warnings.AddRange(failures.CapturedMessages);
        }

        foreach (var existingReq in request.ExistingSheets)
        {
            packageResult.Sheets.Add(PopulateExistingSheetInternal(doc, existingReq));
        }

        foreach (var newReq in request.NewSheets)
        {
            packageResult.Sheets.Add(AssembleSheetInternal(doc, newReq));
        }

        group.Assimilate();
        return packageResult;
    }

    private static SheetAssemblyResult AssembleSheetInternal(Document doc, AssembleSheetRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.SheetNumber))
        {
            throw new ArgumentException("sheetNumber is required.");
        }

        var titleBlockSymbol = ResolveTitleBlockSymbol(doc, request.TitleBlockTypeId, request.TitleBlockName)
            ?? throw new ArgumentException("No matching titleblock family found in project. Call get_project_inventory first.");

        var warnings = new List<string>();
        ViewSheet sheet;

        using (var tx = StartSilentTransaction(doc, $"RevitUp: Create Sheet {request.SheetNumber}", out var failures))
        {
            if (!titleBlockSymbol.IsActive)
            {
                titleBlockSymbol.Activate();
                doc.Regenerate();
            }

            sheet = ViewSheet.Create(doc, titleBlockSymbol.Id);
            sheet.SheetNumber = request.SheetNumber.Trim();
            if (!string.IsNullOrWhiteSpace(request.SheetName))
            {
                sheet.Name = request.SheetName.Trim();
            }

            ApplySheetAndTitleBlockParameters(doc, sheet, request.SheetParameters, request.TitleBlockParameters, warnings);
            doc.Regenerate();
            tx.Commit();
            warnings.AddRange(failures.CapturedMessages);
        }

        return PopulateSheetItems(doc, sheet, request.Layout, request.Margins, request.Items, warnings);
    }

    private static SheetAssemblyResult PopulateExistingSheetInternal(Document doc, PopulateExistingSheetRequest request)
    {
        var sheet = ResolveExistingSheet(doc, request.SheetId, request.SheetNumber)
            ?? throw new ArgumentException("Existing sheet not found. Provide a valid sheetId or sheetNumber.");

        var warnings = new List<string>();

        using (var tx = StartSilentTransaction(doc, $"RevitUp: Update Sheet {sheet.SheetNumber}", out var failures))
        {
            if (!string.IsNullOrWhiteSpace(request.NewSheetName))
            {
                sheet.Name = request.NewSheetName.Trim();
            }

            if (request.ClearExistingViewports)
            {
                foreach (var vpId in sheet.GetAllViewports().ToList())
                {
                    doc.Delete(vpId);
                }
            }

            ApplySheetAndTitleBlockParameters(doc, sheet, request.SheetParameters, request.TitleBlockParameters, warnings);
            doc.Regenerate();
            tx.Commit();
            warnings.AddRange(failures.CapturedMessages);
        }

        return PopulateSheetItems(doc, sheet, request.Layout, request.Margins, request.Items, warnings);
    }

    private static SheetAssemblyResult PopulateSheetItems(
        Document doc,
        ViewSheet sheet,
        LayoutPreset layout,
        SheetMarginProfile? margins,
        List<SheetSlotItem> items,
        List<string> warnings)
    {
        var tbBounds = MeasureTitleBlockBounds(doc, sheet);
        var canvas = SheetLayoutEngine.ComputeDrawableCanvas(tbBounds, margins);
        var slots = SheetLayoutEngine.ComputeSlots(tbBounds, layout, margins);
        var usesMetric = InventoryHandler.UsesMetricLengthUnits(doc);

        var placed = new List<PlacedItemSummary>();

        using var tx = StartSilentTransaction(doc, $"RevitUp: Populate Items on {sheet.SheetNumber}", out var failures);

        foreach (var item in items)
        {
            var slot = SheetLayoutEngine.ResolveSlot(slots, item.SlotName);
            switch (item.Kind)
            {
                case SheetItemKind.View:
                    placed.Add(PlaceViewInSlot(doc, sheet, slot, item, usesMetric, warnings));
                    break;
                case SheetItemKind.Schedule:
                    placed.Add(PlaceScheduleInSlot(doc, sheet, slot, item, warnings));
                    break;
                case SheetItemKind.TextNote:
                    placed.Add(PlaceTextNoteInSlot(doc, sheet, slot, item, warnings));
                    break;
                default:
                    warnings.Add($"Unsupported item kind '{item.Kind}' for slot '{item.SlotName}'.");
                    break;
            }
        }

        tx.Commit();
        warnings.AddRange(failures.CapturedMessages);

        return new SheetAssemblyResult
        {
            SheetId = sheet.Id.Value,
            SheetNumber = sheet.SheetNumber,
            SheetName = sheet.Name,
            Layout = layout,
            DrawableCanvasFeet = canvas,
            PlacedItems = placed,
            Warnings = warnings
        };
    }

    private static PlacedItemSummary PlaceViewInSlot(
        Document doc,
        ViewSheet sheet,
        LayoutSlot slot,
        SheetSlotItem item,
        bool usesMetric,
        List<string> warnings)
    {
        var sourceView = ResolveView(doc, item.ElementId, item.ElementName)
            ?? throw new ArgumentException($"View not found for slot '{item.SlotName}' (elementId={item.ElementId}, elementName={item.ElementName}).");

        var targetView = sourceView;
        var wasDuplicated = false;

        if (!Viewport.CanAddViewToSheet(doc, sheet.Id, targetView.Id))
        {
            if (!item.DuplicateIfPlaced)
            {
                throw new InvalidOperationException(
                    $"View '{sourceView.Name}' cannot be placed on sheet '{sheet.SheetNumber}' (it may already be on another sheet) and duplicateIfPlaced is false.");
            }

            var dupOption = sourceView.CanViewBeDuplicated(ViewDuplicateOption.WithDetailing)
                ? ViewDuplicateOption.WithDetailing
                : sourceView.CanViewBeDuplicated(ViewDuplicateOption.Duplicate)
                    ? ViewDuplicateOption.Duplicate
                    : throw new InvalidOperationException($"View '{sourceView.Name}' cannot be duplicated to place on sheet '{sheet.SheetNumber}'.");

            var dupId = sourceView.Duplicate(dupOption);
            targetView = (View)doc.GetElement(dupId);
            targetView.Name = BuildUniqueViewName(doc, $"{item.DuplicatePrefix}{sourceView.Name}");
            wasDuplicated = true;
        }

        if (item.ViewTemplateId.HasValue)
        {
            var templateId = new ElementId(item.ViewTemplateId.Value);
            if (doc.GetElement(templateId) is View tmpl && tmpl.IsTemplate)
            {
                targetView.ViewTemplateId = templateId;
            }
            else
            {
                warnings.Add($"ViewTemplate {item.ViewTemplateId.Value} not found; skipped for view '{targetView.Name}'.");
            }
        }

        var canAdjustScale = CanAdjustViewScale(targetView);
        if (item.ScaleOverride is > 0 && canAdjustScale)
        {
            targetView.Scale = item.ScaleOverride.Value;
        }

        var tempCenter = new XYZ(slot.Bounds.Center.X, slot.Bounds.Center.Y, 0);
        var viewport = Viewport.Create(doc, sheet.Id, targetView.Id, tempCenter);

        if (!string.IsNullOrWhiteSpace(item.TitleOnSheet))
        {
            var titleParam = targetView.get_Parameter(BuiltInParameter.VIEW_DESCRIPTION);
            if (titleParam is { IsReadOnly: false })
            {
                titleParam.Set(item.TitleOnSheet.Trim());
            }
        }

        doc.Regenerate();

        var outline = viewport.GetBoxOutline();
        var itemW = Math.Abs(outline.MaximumPoint.X - outline.MinimumPoint.X);
        var itemH = Math.Abs(outline.MaximumPoint.Y - outline.MinimumPoint.Y);

        var eval = SheetLayoutEngine.EvaluatePlacement(
            slot,
            itemW,
            itemH,
            item.Alignment,
            canAdjustScale ? targetView.Scale : null,
            usesMetric);

        if (!eval.FitsInSlot && item.AutoFitScale && canAdjustScale && eval.RecommendedScaleDenominator is > 0)
        {
            targetView.Scale = eval.RecommendedScaleDenominator.Value;
            doc.Regenerate();

            outline = viewport.GetBoxOutline();
            itemW = Math.Abs(outline.MaximumPoint.X - outline.MinimumPoint.X);
            itemH = Math.Abs(outline.MaximumPoint.Y - outline.MinimumPoint.Y);

            eval = SheetLayoutEngine.EvaluatePlacement(
                slot,
                itemW,
                itemH,
                item.Alignment,
                targetView.Scale,
                usesMetric);
        }

        viewport.SetBoxCenter(new XYZ(eval.PlacementPoint.X, eval.PlacementPoint.Y, 0));

        if (!string.IsNullOrWhiteSpace(eval.Warning))
        {
            warnings.Add(eval.Warning);
        }

        return new PlacedItemSummary
        {
            SlotName = slot.Name,
            Kind = SheetItemKind.View,
            PlacedElementId = viewport.Id.Value,
            SourceElementId = targetView.Id.Value,
            Name = targetView.Name,
            WasDuplicated = wasDuplicated,
            AppliedScale = targetView.Scale > 0 ? targetView.Scale : null,
            FitsInSlot = eval.FitsInSlot,
            Warning = eval.Warning
        };
    }

    private static PlacedItemSummary PlaceScheduleInSlot(
        Document doc,
        ViewSheet sheet,
        LayoutSlot slot,
        SheetSlotItem item,
        List<string> warnings)
    {
        var schedule = ScheduleHandler.ResolveSchedule(doc, item.ElementId, item.ElementName)
            ?? throw new ArgumentException($"Schedule not found for slot '{item.SlotName}' (elementId={item.ElementId}, elementName={item.ElementName}).");

        // Revit anchors ScheduleSheetInstance at its top-left corner.
        var topLeft = new XYZ(slot.Bounds.MinX, slot.Bounds.MaxY, 0);
        var instance = ScheduleSheetInstance.Create(doc, sheet.Id, schedule.Id, topLeft);
        doc.Regenerate();

        var fits = true;
        string? warning = null;
        var bb = instance.get_BoundingBox(sheet);
        if (bb is not null)
        {
            var width = Math.Abs(bb.Max.X - bb.Min.X);
            var height = Math.Abs(bb.Max.Y - bb.Min.Y);
            var eval = SheetLayoutEngine.EvaluatePlacement(slot, width, height, SlotAlignment.TopLeft);
            fits = eval.FitsInSlot;
            warning = eval.Warning;
            if (!string.IsNullOrWhiteSpace(warning))
            {
                warnings.Add(warning);
            }
        }

        return new PlacedItemSummary
        {
            SlotName = slot.Name,
            Kind = SheetItemKind.Schedule,
            PlacedElementId = instance.Id.Value,
            SourceElementId = schedule.Id.Value,
            Name = schedule.Name,
            FitsInSlot = fits,
            Warning = warning
        };
    }

    private static PlacedItemSummary PlaceTextNoteInSlot(
        Document doc,
        ViewSheet sheet,
        LayoutSlot slot,
        SheetSlotItem item,
        List<string> warnings)
    {
        var content = item.TextContent?.Trim();
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new ArgumentException($"TextNote item in slot '{slot.Name}' requires non-empty textContent.");
        }

        var textTypeId = ResolveTextNoteTypeId(doc, item.TextNoteTypeId);
        var minWidth = TextNote.GetMinimumAllowedWidth(doc, textTypeId);
        var maxWidth = TextNote.GetMaximumAllowedWidth(doc, textTypeId);
        var clampedWidth = Math.Clamp(slot.Bounds.Width, minWidth, maxWidth);

        // TextNote origin is top-left of the text box.
        var origin = new XYZ(slot.Bounds.MinX, slot.Bounds.MaxY, 0);
        var note = TextNote.Create(doc, sheet.Id, origin, clampedWidth, content, textTypeId);

        if (slot.Bounds.Width > maxWidth)
        {
            warnings.Add($"TextNote width in slot '{slot.Name}' was clamped to Revit maximum ({maxWidth:F2} ft).");
        }

        return new PlacedItemSummary
        {
            SlotName = slot.Name,
            Kind = SheetItemKind.TextNote,
            PlacedElementId = note.Id.Value,
            Name = content.Length > 48 ? content[..48] + "..." : content,
            FitsInSlot = true
        };
    }

    private static Rect2D MeasureTitleBlockBounds(Document doc, ViewSheet sheet)
    {
        var tb = new FilteredElementCollector(doc, sheet.Id)
            .OfCategory(BuiltInCategory.OST_TitleBlocks)
            .OfClass(typeof(FamilyInstance))
            .Cast<FamilyInstance>()
            .FirstOrDefault();

        if (tb is not null)
        {
            var bb = tb.get_BoundingBox(sheet);
            if (bb is not null && bb.Max.X > bb.Min.X && bb.Max.Y > bb.Min.Y)
            {
                return new Rect2D(bb.Min.X, bb.Min.Y, bb.Max.X, bb.Max.Y);
            }

            var w = tb.get_Parameter(BuiltInParameter.SHEET_WIDTH)?.AsDouble() ?? 0;
            var h = tb.get_Parameter(BuiltInParameter.SHEET_HEIGHT)?.AsDouble() ?? 0;
            if (w > 0 && h > 0)
            {
                return new Rect2D(0, 0, w, h);
            }
        }

        // Fallback to standard ARCH D (36" x 24" = 3.0 ft x 2.0 ft) if sheet has no titleblock.
        return new Rect2D(0, 0, 3.0, 2.0);
    }

    private static bool CanAdjustViewScale(View view)
    {
        if (view is ImageView || view.ViewType is ViewType.Rendering or ViewType.Legend or ViewType.Schedule)
        {
            return false;
        }

        var scaleParam = view.get_Parameter(BuiltInParameter.VIEW_SCALE);
        return scaleParam is { IsReadOnly: false };
    }

    private static FamilySymbol? ResolveTitleBlockSymbol(Document doc, long? typeId, string? name)
    {
        var symbols = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_TitleBlocks)
            .OfClass(typeof(FamilySymbol))
            .Cast<FamilySymbol>()
            .ToList();

        if (typeId.HasValue)
        {
            return symbols.FirstOrDefault(s => s.Id.Value == typeId.Value);
        }

        if (!string.IsNullOrWhiteSpace(name))
        {
            var trimmed = name.Trim();
            return symbols.FirstOrDefault(s =>
                string.Equals(s.Name, trimmed, StringComparison.OrdinalIgnoreCase)
                || string.Equals($"{s.FamilyName}: {s.Name}", trimmed, StringComparison.OrdinalIgnoreCase)
                || s.FamilyName.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
                || s.Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase));
        }

        return symbols.FirstOrDefault();
    }

    public static ViewSheet? ResolveExistingSheet(Document doc, long? sheetId, string? sheetNumber)
    {
        if (sheetId.HasValue)
        {
            return doc.GetElement(new ElementId(sheetId.Value)) as ViewSheet;
        }

        if (!string.IsNullOrWhiteSpace(sheetNumber))
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSheet))
                .Cast<ViewSheet>()
                .FirstOrDefault(s => string.Equals(s.SheetNumber, sheetNumber.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        return null;
    }

    private static View? ResolveView(Document doc, long? viewId, string? viewName)
    {
        if (viewId.HasValue)
        {
            return doc.GetElement(new ElementId(viewId.Value)) as View;
        }

        if (!string.IsNullOrWhiteSpace(viewName))
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .FirstOrDefault(v => !v.IsTemplate && v is not ViewSheet && v is not ViewSchedule
                    && string.Equals(v.Name, viewName.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        return null;
    }

    private static ElementId ResolveTextNoteTypeId(Document doc, long? textNoteTypeId)
    {
        if (textNoteTypeId.HasValue && doc.GetElement(new ElementId(textNoteTypeId.Value)) is TextNoteType)
        {
            return new ElementId(textNoteTypeId.Value);
        }

        var defaultId = doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType);
        if (defaultId != ElementId.InvalidElementId)
        {
            return defaultId;
        }

        var first = new FilteredElementCollector(doc)
            .OfClass(typeof(TextNoteType))
            .FirstElementId();

        if (first == ElementId.InvalidElementId)
        {
            throw new InvalidOperationException("No TextNoteType exists in this Revit document.");
        }

        return first;
    }

    private static string BuildUniqueViewName(Document doc, string baseName)
    {
        var existingNames = new FilteredElementCollector(doc)
            .OfClass(typeof(View))
            .Cast<View>()
            .Select(v => v.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (!existingNames.Contains(baseName))
        {
            return baseName;
        }

        for (var i = 2; i < 1000; i++)
        {
            var candidate = $"{baseName} ({i})";
            if (!existingNames.Contains(candidate))
            {
                return candidate;
            }
        }

        return $"{baseName} ({Guid.NewGuid().ToString("N")[..6]})";
    }

    private static void ApplySheetAndTitleBlockParameters(
        Document doc,
        ViewSheet sheet,
        Dictionary<string, string>? sheetParams,
        Dictionary<string, string>? tbParams,
        List<string> warnings)
    {
        if (sheetParams is { Count: > 0 })
        {
            ApplyStringParameters(sheet, sheetParams, warnings);
        }

        if (tbParams is { Count: > 0 })
        {
            var tb = new FilteredElementCollector(doc, sheet.Id)
                .OfCategory(BuiltInCategory.OST_TitleBlocks)
                .OfClass(typeof(FamilyInstance))
                .FirstOrDefault();

            if (tb is not null)
            {
                ApplyStringParameters(tb, tbParams, warnings);
            }
            else
            {
                warnings.Add($"Sheet '{sheet.SheetNumber}' has no placed titleblock instance; skipped titleBlockParameters.");
            }
        }
    }

    private static void ApplyStringParameters(Element element, Dictionary<string, string> values, List<string> warnings)
    {
        foreach (var (paramName, value) in values)
        {
            var param = element.LookupParameter(paramName);
            if (param is null)
            {
                warnings.Add($"Parameter '{paramName}' not found on {element.Name}.");
                continue;
            }

            if (param.IsReadOnly)
            {
                warnings.Add($"Parameter '{paramName}' on {element.Name} is read-only.");
                continue;
            }

            if (param.StorageType == StorageType.String)
            {
                param.Set(value);
            }
            else
            {
                warnings.Add($"Parameter '{paramName}' on {element.Name} is {param.StorageType}, expected String.");
            }
        }
    }

    private static Transaction StartSilentTransaction(Document doc, string name, out SilentFailuresPreprocessor preprocessor)
    {
        var tx = new Transaction(doc, name);
        tx.Start();
        preprocessor = new SilentFailuresPreprocessor();
        var opts = tx.GetFailureHandlingOptions();
        opts.SetFailuresPreprocessor(preprocessor);
        opts.SetClearAfterRollback(true);
        tx.SetFailureHandlingOptions(opts);
        return tx;
    }
}
