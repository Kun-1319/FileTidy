# SPDX-License-Identifier: GPL-3.0-only
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$sdk = Get-ChildItem -LiteralPath "$env:ProgramFiles\dotnet\sdk" -Directory |
    Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'Roslyn\bincore\csc.dll') } |
    Sort-Object { [version]($_.Name -replace '-.*$','') } -Descending | Select-Object -First 1
if (!$sdk) {throw 'A local .NET SDK is required to rebuild.'}
$compiler = Join-Path $sdk.FullName 'Roslyn\bincore\csc.dll'
$ref = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
if(!(Test-Path -LiteralPath "$ref\mscorlib.dll")) {throw 'The .NET Framework 4.8 targeting pack is required.'}
$refs = @('mscorlib','System','System.Core','System.Drawing','System.Xml','System.Xml.Linq','System.IO.Compression','System.Xaml','System.Web.Extensions','WindowsBase','PresentationCore','PresentationFramework','Facades\System.Runtime','Facades\System.IO','Facades\System.Runtime.InteropServices','Facades\System.Runtime.InteropServices.WindowsRuntime') |
    ForEach-Object { "/reference:$ref\$_.dll" }
$metaRoot = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\UnionMetadata'
$meta = Get-ChildItem -LiteralPath $metaRoot -Directory | Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' -and (Test-Path -LiteralPath (Join-Path $_.FullName 'Windows.winmd')) } |
    Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if(!$meta) { throw 'Windows SDK metadata is required for PDF and OCR preview.' }
$refs+=@("/reference:$($meta.FullName)\Windows.winmd","/reference:$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.WindowsRuntime.dll")
$common = @('/noconfig','/nostdlib+','/nologo','/langversion:9.0','/utf8output','/codepage:65001','/optimize+','/deterministic+') + $refs
function Invoke-LocalBuild([string[]] $options) {
    & dotnet $compiler @common @options
    if($LASTEXITCODE -ne 0) {throw 'Compilation failed.'}
}
$sources = @('Language.cs','Theme.cs','Preferences.cs','RuleBook.cs','Core.cs','Scan.cs','Protection.cs','Explorer.cs','NativeIcons.cs','Summary.cs',
             'WinPreview.cs','Details.cs','Moves.cs','RecycleBin.cs','Recycle.cs','LensMotion.cs','Backdrop.cs','LiquidBar.cs','Sidebar.cs','App.cs','Settings.cs','FolderPicker.cs',
             '/resource:MainWindow.xaml,ui.xaml','/resource:Settings.xaml,settings.xaml',
             '/resource:LICENSE,LICENSE','/resource:folder.ico,FileTidy.ico','/win32icon:folder.ico')
Invoke-LocalBuild @('/target:exe','/out:IconMaker.exe','Icon.cs')
& .\IconMaker.exe
if ($LASTEXITCODE -ne 0) {throw 'Icon generation failed.'}
Invoke-LocalBuild ($sources + @('/target:winexe','/win32manifest:app.manifest','/out:FileTidy.exe','/main:FileTidy.App'))
Invoke-LocalBuild ($sources + @('Tests.cs','BriefChecks.cs','FeatureChecks.cs','RecycleChecks.cs','LiquidChecks.cs','/target:exe','/out:Tests.exe','/main:FileTidy.Tests'))
