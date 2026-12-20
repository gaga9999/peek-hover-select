$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$runtimeDir = [System.Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
$csc = Join-Path $runtimeDir 'csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found in $runtimeDir" }

function Get-GacAssembly([string]$name) {
    $base = Join-Path $env:WINDIR "Microsoft.NET\assembly\GAC_MSIL\$name"
    $file = Get-ChildItem -Path $base -Recurse -Filter "$name.dll" -ErrorAction SilentlyContinue |
        Select-Object -First 1 -ExpandProperty FullName
    if (-not $file) { throw "Assembly $name not found in GAC" }
    return $file
}

$out = Join-Path $root 'PeekHighlight.exe'
$src = Join-Path $root 'Program.cs'

$args = @(
    '/nologo',
    '/optimize+',
    '/target:winexe',
    "/out:$out",
    '/r:System.Drawing.dll',
    "/r:$(Get-GacAssembly 'UIAutomationClient')",
    "/r:$(Get-GacAssembly 'UIAutomationTypes')",
    "/r:$(Get-GacAssembly 'WindowsBase')",
    $src
)

& $csc @args
if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE" }
Write-Output "Built: $out"
