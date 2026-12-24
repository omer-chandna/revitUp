<#
.SYNOPSIS
    Builds RevitUp (Revit 2026 add-in + C# MCP server) and deploys the add-in to Revit 2026.
.EXAMPLE
    .\scripts\install-addin.ps1
#>
[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$AddinDir = Join-Path $env:APPDATA "Autodesk\Revit\Addins\2026"
$AddinPayloadDir = Join-Path $AddinDir "RevitUp"

Write-Host "==> Building RevitUp solution ($Configuration)..." -ForegroundColor Cyan
dotnet build (Join-Path $RepoRoot "RevitUp.sln") -c $Configuration

Write-Host "==> Deploying RevitUp.Addin to $AddinDir..." -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $AddinPayloadDir | Out-Null

$AddinOut = Join-Path $RepoRoot "src\RevitUp.Addin\bin\$Configuration\net8.0-windows"
Copy-Item (Join-Path $AddinOut "RevitUp.addin") -Destination (Join-Path $AddinDir "RevitUp.addin") -Force
Copy-Item (Join-Path $AddinOut "*.dll") -Destination $AddinPayloadDir -Force
Copy-Item (Join-Path $AddinOut "*.json") -Destination $AddinPayloadDir -Force -ErrorAction SilentlyContinue

$McpExe = Join-Path $RepoRoot "src\RevitUp.McpServer\bin\$Configuration\net8.0\RevitUp.McpServer.exe"
$McpDll = Join-Path $RepoRoot "src\RevitUp.McpServer\bin\$Configuration\net8.0\RevitUp.McpServer.dll"

Write-Host ""
Write-Host "RevitUp installed for Autodesk Revit 2026!" -ForegroundColor Green
Write-Host "1. Launch Autodesk Revit 2026 and open any .rvt project."
Write-Host "2. Look for the 'RevitUp' panel in the Add-Ins ribbon tab."
Write-Host "3. Add this MCP server entry to Claude Desktop / Cursor / your MCP client:" -ForegroundColor Yellow
Write-Host ""

$configSnippet = @{
    mcpServers = @{
        revitup = @{
            command = if (Test-Path $McpExe) { $McpExe } else { "dotnet" }
            args    = if (Test-Path $McpExe) { @() } else { @($McpDll) }
        }
    }
} | ConvertTo-Json -Depth 4

Write-Host $configSnippet
