# 编译原生外壳 涂装工坊.exe（.NET Framework 4.x WinForms，无 WebView2）
$ErrorActionPreference = 'Stop'
$csc = 'C:\Program Files\Microsoft Visual Studio\18\Enterprise\MSBuild\Current\Bin\Roslyn\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "csc not found: $csc" }
$src = Join-Path $PSScriptRoot 'Program.cs'
$outExe = Join-Path $PSScriptRoot '涂装工坊.exe'
$args2 = @(
  '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001', '/utf8output',
  '/r:System.dll', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Core.dll', '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll',
  ('/win32manifest:' + (Join-Path $PSScriptRoot 'app.manifest')),
  ('/out:' + $outExe), $src, (Join-Path $PSScriptRoot 'StickerStudio.cs'), (Join-Path $PSScriptRoot 'PresetDecals.cs'), (Join-Path $PSScriptRoot 'AgentExtra.cs')
)
$ico = Join-Path $PSScriptRoot 'app.ico'
if (Test-Path -LiteralPath $ico) { $args2 = @('/win32icon:' + $ico) + $args2 }
& $csc @args2
if ($LASTEXITCODE -ne 0) { throw "csc failed: $LASTEXITCODE" }
Write-Host "BUILD OK -> $outExe"