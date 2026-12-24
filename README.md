# RevitUp

**RevitUp** is a native **C# (.NET 8) Model Context Protocol (MCP) server and Autodesk Revit 2026 add-in** designed to eliminate architectural reporting busywork.

Instead of rebuilding packages in InDesign or PowerPoint, RevitUp reads your project's live **drawings, saved renderings, schedules, view templates, and firm titleblocks** directly from Revit, populates your firm's sheets natively using a deterministic slot-based layout engine, runs visual QA checks, and exports the finished combined PDF—all inside a single Revit `Ctrl+Z` undo transaction.

---

## Architecture

```text
AI Client (Claude Desktop, Cursor, Antigravity, Codex)
   │  MCP over stdio (ModelContextProtocol C# SDK)
   ▼
RevitUp.McpServer (net8.0)
   │  Loopback NDJSON TCP (127.0.0.1 + per-session token)
   ▼
RevitUp.Addin (net8.0-windows, Revit 2026)
   │  ExternalEvent -> Revit UI Thread
   │  TransactionGroup (1 Undo) + SilentFailuresPreprocessor
   ▼
Autodesk Revit 2026 (.rvt)
```

### Solution Layout

| Project | Target | Purpose |
| :--- | :--- | :--- |
| `src/RevitUp.Core` | `net8.0` | Shared wire protocol, BIM DTOs, and deterministic `SheetLayoutEngine` (non-overlapping slot math + imperial/metric scale fitting). |
| `src/RevitUp.Addin` | `net8.0-windows` | Native Revit 2026 `IExternalApplication` add-in, ribbon controls, loopback authenticated bridge, `ExternalEvent` dispatcher, and sheet/schedule/export handlers. |
| `src/RevitUp.McpServer` | `net8.0` | Official C# MCP stdio server exposing 11 inspection, layout, sheet assembly, visual preview, and PDF export tools. |
| `tests/RevitUp.Core.Tests` | `net8.0` | xUnit tests covering slot packing, non-overlap guarantees, scale recommendations, read-only guards, and bridge auth roundtrips. |

---

## MCP Tools

### 1. Inspect & Read Live Model Truth
- `ping_revit` — Checks live connection, Revit version, active document, and read-only mode.
- `get_project_inventory` — Discovers project metadata, firm titleblocks (dimensions & editable parameters), views, saved renderings (`ImageView`), schedules, view templates, text styles, and existing sheets.
- `get_schedule_data` — Extracts live rows and headers from any Revit schedule (Room, Area/GFA, Unit Mix, Material Takeoff) so written report narratives match the BIM database.
- `export_view_thumbnails` — Exports lightweight PNG thumbnails of selected views/renderings as multimodal MCP images so the AI can visually inspect them before laying out sheets and writing captions.

### 2. Plan & Populate Firm Templates (Single Undo)
- `list_layout_presets` — Returns built-in non-overlapping presets (`fullBleed`, `twoColumn`, `twoRow`, `heroPlusSidebar`, `planPlusSchedule`, `threeUpHeroTop`, `fourUpGrid`).
- `preview_sheet_layout` — Dry-run geometry check returning exact drawable canvas and slot coordinates in feet without modifying Revit.
- `assemble_sheet` — Creates a new sheet using a firm titleblock, fills titleblock/sheet parameters, duplicates already-placed views safely when needed, auto-fits view scale to slots, and places views, renderings, schedules, and narrative `TextNote`s.
- `populate_existing_sheet` — Fills an existing firm template/placeholder sheet already in the `.rvt` in-place.
- `assemble_report_package` — Builds an entire multi-sheet package (Project Info + existing template sheets + new sheets) inside one Revit `TransactionGroup` (`Ctrl+Z` undoes the entire report).

### 3. Visual QA & Final PDF Export
- `export_sheet_preview` — Returns a high-res PNG preview of any generated sheet as an MCP image so the AI can visually inspect margins, alignment, and text fit.
- `export_pdf_package` — Runs Revit 2026's native `PDFExportOptions` to output a combined 300 DPI PDF package.

---

## Quick Start (Windows + Revit 2026)

### Prerequisites
- Autodesk Revit 2026
- .NET 8 SDK (or newer)

### 1. Build & Install the Revit 2026 Add-in
```powershell
.\scripts\install-addin.ps1
```
This compiles the solution, deploys `RevitUp.Addin.dll` and `RevitUp.addin` to `%APPDATA%\Autodesk\Revit\Addins\2026\`, and prints the ready-to-paste MCP client JSON config.

### 2. Start Revit 2026
Open any `.rvt` project. On startup, RevitUp automatically starts its loopback bridge on `127.0.0.1` and writes a per-session secret token to `%LOCALAPPDATA%\RevitUp\bridge.json`.

Use the **Add-Ins → RevitUp** ribbon panel to:
- **Bridge On / Off** — start or stop the local listener
- **Read-Only Mode** — block all sheet edits while still allowing inventory, schedule reads, and previews
- **Bridge Status** — view the active localhost port and connection file path

### 3. Connect Your MCP Client
Add to Claude Desktop (`%APPDATA%\Claude\claude_desktop_config.json`) or Cursor (`.cursor/mcp.json`):
```json
{
  "mcpServers": {
    "revitup": {
      "command": "C:\\path\\to\\revitUp\\src\\RevitUp.McpServer\\bin\\Release\\net8.0\\RevitUp.McpServer.exe"
    }
  }
}
```

### Example Prompt
> "Inspect this Revit project, look at the saved renderings and floor plans, read the Area Schedule, and propose a 5-sheet Client Design Report using our firm's 24x36 titleblock. Once I approve, build the sheets in Revit, visually inspect each sheet preview, and export a combined PDF."

---

## Build & Test (Cross-Platform)

The full solution—including the Revit 2026 add-in via NuGet reference assemblies—builds and passes tests on Windows, Linux, and macOS:

```bash
dotnet build RevitUp.sln
dotnet test RevitUp.sln
```
