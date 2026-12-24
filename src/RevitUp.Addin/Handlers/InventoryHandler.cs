using Autodesk.Revit.DB;
using RevitUp.Core.Models;

namespace RevitUp.Addin.Handlers;

public static class InventoryHandler
{
    public static bool UsesMetricLengthUnits(Document doc)
    {
        var lengthUnit = doc.GetUnits().GetFormatOptions(SpecTypeId.Length).GetUnitTypeId();
        return lengthUnit == UnitTypeId.Millimeters
            || lengthUnit == UnitTypeId.Centimeters
            || lengthUnit == UnitTypeId.Decimeters
            || lengthUnit == UnitTypeId.Meters;
    }

    public static ProjectInventory GetInventory(Document doc, bool readOnlyMode)
    {
        var inventory = new ProjectInventory
        {
            ReadOnlyMode = readOnlyMode,
            Project = ExtractProjectMetadata(doc)
        };

        var placedViewToSheet = BuildPlacedViewLookup(doc);
        var titleBlockInstances = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_TitleBlocks)
            .OfClass(typeof(FamilyInstance))
            .Cast<FamilyInstance>()
            .ToList();

        inventory.TitleBlocks = ExtractTitleBlocks(doc, titleBlockInstances);
        ExtractViewsAndRenderings(doc, placedViewToSheet, inventory);
        inventory.Schedules = ExtractSchedules(doc);
        inventory.TextTypes = ExtractTextTypes(doc);
        inventory.ExistingSheets = ExtractExistingSheets(doc, titleBlockInstances);

        return inventory;
    }

    private static ProjectMetadata ExtractProjectMetadata(Document doc)
    {
        var info = doc.ProjectInformation;
        var levels = new FilteredElementCollector(doc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .OrderBy(l => l.Elevation)
            .Select(l => l.Name)
            .ToList();

        return new ProjectMetadata
        {
            DocumentTitle = doc.Title,
            FilePath = string.IsNullOrWhiteSpace(doc.PathName) ? null : doc.PathName,
            ProjectName = info?.Name,
            ProjectNumber = info?.Number,
            ClientName = info?.ClientName,
            ProjectAddress = info?.Address,
            BuildingName = info?.BuildingName,
            IssueDate = info?.IssueDate,
            Status = info?.Status,
            Author = info?.Author,
            OrganizationName = info?.OrganizationName,
            UsesMetricUnits = UsesMetricLengthUnits(doc),
            Levels = levels
        };
    }

    private static Dictionary<long, string> BuildPlacedViewLookup(Document doc)
    {
        var map = new Dictionary<long, string>();
        var sheets = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewSheet))
            .Cast<ViewSheet>();

        foreach (var sheet in sheets)
        {
            foreach (var viewId in sheet.GetAllPlacedViews())
            {
                map.TryAdd(viewId.Value, sheet.SheetNumber);
            }
        }

        return map;
    }

    private static List<TitleBlockInfo> ExtractTitleBlocks(Document doc, List<FamilyInstance> instances)
    {
        var symbols = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_TitleBlocks)
            .OfClass(typeof(FamilySymbol))
            .Cast<FamilySymbol>()
            .OrderBy(s => s.FamilyName)
            .ThenBy(s => s.Name)
            .ToList();

        var results = new List<TitleBlockInfo>(symbols.Count);
        foreach (var symbol in symbols)
        {
            var sampleInstance = instances.FirstOrDefault(i => i.Symbol.Id.Value == symbol.Id.Value);
            double? widthFeet = null;
            double? heightFeet = null;
            Rect2D? observedBounds = null;
            var editableParams = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (sampleInstance is not null)
            {
                var wParam = sampleInstance.get_Parameter(BuiltInParameter.SHEET_WIDTH);
                var hParam = sampleInstance.get_Parameter(BuiltInParameter.SHEET_HEIGHT);
                if (wParam is { HasValue: true }) widthFeet = Math.Round(wParam.AsDouble(), 4);
                if (hParam is { HasValue: true }) heightFeet = Math.Round(hParam.AsDouble(), 4);

                if (doc.GetElement(sampleInstance.OwnerViewId) is View ownerView)
                {
                    var bb = sampleInstance.get_BoundingBox(ownerView);
                    if (bb is not null && bb.Max.X > bb.Min.X && bb.Max.Y > bb.Min.Y)
                    {
                        observedBounds = new Rect2D(
                            Math.Round(bb.Min.X, 4),
                            Math.Round(bb.Min.Y, 4),
                            Math.Round(bb.Max.X, 4),
                            Math.Round(bb.Max.Y, 4));
                        widthFeet ??= Math.Round(observedBounds.Value.Width, 4);
                        heightFeet ??= Math.Round(observedBounds.Value.Height, 4);
                    }
                }

                CollectEditableStringParameters(sampleInstance, editableParams);
            }

            CollectEditableStringParameters(symbol, editableParams);

            results.Add(new TitleBlockInfo
            {
                TypeId = symbol.Id.Value,
                FamilyName = symbol.FamilyName,
                TypeName = symbol.Name,
                WidthFeet = widthFeet,
                HeightFeet = heightFeet,
                ObservedBoundsFeet = observedBounds,
                EditableParameters = editableParams.OrderBy(p => p).ToList()
            });
        }

        return results;
    }

    private static void ExtractViewsAndRenderings(
        Document doc,
        Dictionary<long, string> placedViewToSheet,
        ProjectInventory inventory)
    {
        var allViews = new FilteredElementCollector(doc)
            .OfClass(typeof(View))
            .Cast<View>()
            .ToList();

        var templateNameMap = allViews
            .Where(v => v.IsTemplate)
            .ToDictionary(v => v.Id.Value, v => v.Name);

        foreach (var v in allViews.Where(v => v.IsTemplate).OrderBy(v => v.ViewType.ToString()).ThenBy(v => v.Name))
        {
            inventory.ViewTemplates.Add(new ViewTemplateInfo
            {
                Id = v.Id.Value,
                Name = v.Name,
                ViewType = v.ViewType.ToString()
            });
        }

        foreach (var view in allViews.Where(v => !v.IsTemplate).OrderBy(v => v.ViewType.ToString()).ThenBy(v => v.Name))
        {
            if (view is ViewSheet or ViewSchedule)
            {
                continue;
            }

            // Skip internal system/browser/project views that cannot be placed on sheets.
            if (view.ViewType is ViewType.ProjectBrowser or ViewType.SystemBrowser or ViewType.Internal or ViewType.Undefined)
            {
                continue;
            }

            var isRendering = view is ImageView || view.ViewType == ViewType.Rendering;
            var templateId = view.ViewTemplateId != ElementId.InvalidElementId ? view.ViewTemplateId.Value : (long?)null;
            templateNameMap.TryGetValue(templateId ?? -1, out var templateName);
            var isPlaced = placedViewToSheet.TryGetValue(view.Id.Value, out var sheetNum);

            var info = new ViewInfo
            {
                Id = view.Id.Value,
                Name = view.Name,
                ViewType = view.ViewType.ToString(),
                LevelName = view.GenLevel?.Name,
                Scale = view.Scale,
                ViewTemplateId = templateId,
                ViewTemplateName = templateName,
                IsPlacedOnSheet = isPlaced,
                PlacedOnSheetNumber = sheetNum,
                IsRendering = isRendering,
                CanDuplicate = view.CanViewBeDuplicated(ViewDuplicateOption.WithDetailing)
                    || view.CanViewBeDuplicated(ViewDuplicateOption.Duplicate)
            };

            if (isRendering)
            {
                inventory.Renderings.Add(info);
            }
            else
            {
                inventory.Views.Add(info);
            }
        }
    }

    private static List<ScheduleInfo> ExtractSchedules(Document doc)
    {
        var schedules = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewSchedule))
            .Cast<ViewSchedule>()
            .Where(s => !s.IsTemplate && !s.IsInternalKeynoteSchedule)
            .OrderBy(s => s.Name)
            .ToList();

        var results = new List<ScheduleInfo>(schedules.Count);
        foreach (var schedule in schedules)
        {
            var body = schedule.GetTableData().GetSectionData(SectionType.Body);
            Category? cat = null;
            if (schedule.Definition.CategoryId != ElementId.InvalidElementId)
            {
                cat = Category.GetCategory(doc, schedule.Definition.CategoryId);
            }

            results.Add(new ScheduleInfo
            {
                Id = schedule.Id.Value,
                Name = schedule.Name,
                CategoryName = cat?.Name,
                RowCount = body?.NumberOfRows ?? 0,
                ColumnCount = body?.NumberOfColumns ?? 0,
                IsTitleblockRevisionSchedule = schedule.IsTitleblockRevisionSchedule
            });
        }

        return results;
    }

    private static List<TextTypeInfo> ExtractTextTypes(Document doc)
    {
        return new FilteredElementCollector(doc)
            .OfClass(typeof(TextNoteType))
            .Cast<TextNoteType>()
            .OrderBy(t => t.Name)
            .Select(t =>
            {
                var sizeParam = t.get_Parameter(BuiltInParameter.TEXT_SIZE);
                return new TextTypeInfo
                {
                    Id = t.Id.Value,
                    Name = t.Name,
                    TextSizeFeet = sizeParam is { HasValue: true } ? Math.Round(sizeParam.AsDouble(), 5) : null
                };
            })
            .ToList();
    }

    private static List<ExistingSheetInfo> ExtractExistingSheets(Document doc, List<FamilyInstance> titleBlockInstances)
    {
        var sheets = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewSheet))
            .Cast<ViewSheet>()
            .Where(s => !s.IsPlaceholder)
            .OrderBy(s => s.SheetNumber)
            .ToList();

        var scheduleInstancesBySheet = new FilteredElementCollector(doc)
            .OfClass(typeof(ScheduleSheetInstance))
            .Cast<ScheduleSheetInstance>()
            .Where(s => !s.IsTitleblockRevisionSchedule)
            .GroupBy(s => s.OwnerViewId.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        var results = new List<ExistingSheetInfo>(sheets.Count);
        foreach (var sheet in sheets)
        {
            var tb = titleBlockInstances.FirstOrDefault(i => i.OwnerViewId.Value == sheet.Id.Value);
            Rect2D? bounds = null;
            if (tb is not null)
            {
                var bb = tb.get_BoundingBox(sheet);
                if (bb is not null && bb.Max.X > bb.Min.X && bb.Max.Y > bb.Min.Y)
                {
                    bounds = new Rect2D(
                        Math.Round(bb.Min.X, 4),
                        Math.Round(bb.Min.Y, 4),
                        Math.Round(bb.Max.X, 4),
                        Math.Round(bb.Max.Y, 4));
                }
            }

            var paramValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Parameter p in sheet.Parameters)
            {
                if (!p.IsReadOnly && p.StorageType == StorageType.String && p.Definition is not null)
                {
                    var val = p.AsString();
                    if (!string.IsNullOrEmpty(val))
                    {
                        paramValues.TryAdd(p.Definition.Name, val);
                    }
                }
            }

            scheduleInstancesBySheet.TryGetValue(sheet.Id.Value, out var schedCount);

            results.Add(new ExistingSheetInfo
            {
                Id = sheet.Id.Value,
                SheetNumber = sheet.SheetNumber,
                SheetName = sheet.Name,
                TitleBlockTypeId = tb?.Symbol.Id.Value,
                TitleBlockName = tb is not null ? $"{tb.Symbol.FamilyName}: {tb.Symbol.Name}" : null,
                TitleBlockBoundsFeet = bounds,
                PlacedViewportCount = sheet.GetAllViewports().Count,
                PlacedScheduleCount = schedCount,
                Parameters = paramValues
            });
        }

        return results;
    }

    private static void CollectEditableStringParameters(Element element, HashSet<string> target)
    {
        foreach (Parameter p in element.Parameters)
        {
            if (!p.IsReadOnly && p.StorageType == StorageType.String && p.Definition is not null)
            {
                target.Add(p.Definition.Name);
            }
        }
    }
}
