using Autodesk.Revit.DB;
using RevitUp.Core.Models;

namespace RevitUp.Addin.Handlers;

public static class ScheduleHandler
{
    public static ScheduleDataResult GetScheduleData(Document doc, GetScheduleDataRequest request)
    {
        var schedule = ResolveSchedule(doc, request.ScheduleId, request.ScheduleName)
            ?? throw new ArgumentException("Schedule not found. Provide a valid scheduleId or scheduleName from get_project_inventory.");

        var tableData = schedule.GetTableData();
        var body = tableData.GetSectionData(SectionType.Body);
        var header = tableData.GetSectionData(SectionType.Header);

        var maxRows = Math.Clamp(request.MaxRows, 1, 2000);
        var colCount = body.NumberOfColumns;
        var bodyRows = body.NumberOfRows;

        var headers = new List<string>(colCount);
        var dataStartRow = 0;

        // Many Revit schedules place column headers in row 0 of Body when "Show Headers" is enabled.
        if (bodyRows > 0)
        {
            for (var c = 0; c < colCount; c++)
            {
                var cell = schedule.GetCellText(SectionType.Body, 0, c)?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(cell) && header is not null && header.NumberOfRows > 0 && c < header.NumberOfColumns)
                {
                    cell = schedule.GetCellText(SectionType.Header, header.NumberOfRows - 1, c)?.Trim() ?? string.Empty;
                }

                headers.Add(string.IsNullOrEmpty(cell) ? $"Column {c + 1}" : cell);
            }

            dataStartRow = 1;
        }

        var rows = new List<List<string>>();
        var totalDataRows = Math.Max(0, bodyRows - dataStartRow);
        var truncated = false;

        for (var r = dataStartRow; r < bodyRows; r++)
        {
            if (rows.Count >= maxRows)
            {
                truncated = true;
                break;
            }

            var row = new List<string>(colCount);
            var hasNonEmpty = false;
            for (var c = 0; c < colCount; c++)
            {
                var value = schedule.GetCellText(SectionType.Body, r, c)?.Trim() ?? string.Empty;
                if (!string.IsNullOrEmpty(value))
                {
                    hasNonEmpty = true;
                }

                row.Add(value);
            }

            if (hasNonEmpty)
            {
                rows.Add(row);
            }
        }

        return new ScheduleDataResult
        {
            ScheduleId = schedule.Id.Value,
            ScheduleName = schedule.Name,
            Headers = headers,
            Rows = rows,
            TotalRowCount = totalDataRows,
            Truncated = truncated
        };
    }

    public static ViewSchedule? ResolveSchedule(Document doc, long? scheduleId, string? scheduleName)
    {
        if (scheduleId.HasValue)
        {
            return doc.GetElement(new ElementId(scheduleId.Value)) as ViewSchedule;
        }

        if (!string.IsNullOrWhiteSpace(scheduleName))
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSchedule))
                .Cast<ViewSchedule>()
                .FirstOrDefault(s => !s.IsTemplate && string.Equals(s.Name, scheduleName.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        return null;
    }
}
