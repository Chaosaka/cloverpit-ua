param(
    [Parameter(Mandatory = $true)]
    [string] $GamePath,
    [string] $OutputDirectory = (Join-Path $PSScriptRoot 'build')
)

$ErrorActionPreference = 'Stop'

$gameFolder = (Resolve-Path -LiteralPath $GamePath).Path
$outputFolder = [IO.Path]::GetFullPath($OutputDirectory)
[void][IO.Directory]::CreateDirectory($outputFolder)

$pythonPath = (Get-Command python.exe -CommandType Application -TotalCount 1).Source
$frameworkCompiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $frameworkCompiler -PathType Leaf)) {
    throw 'The 64-bit .NET Framework C# compiler was not found.'
}

$localePath = Join-Path $outputFolder 'locale.gz'
$builder = Join-Path $PSScriptRoot 'build_locale.py'
& $pythonPath $builder --game $gameFolder --output $localePath --locale
if ($LASTEXITCODE -ne 0) {
    throw 'Locale payload build failed.'
}

$managed = Join-Path $gameFolder 'CloverPit_Data\Managed'
$modulePath = Join-Path $outputFolder 'CloverPit.Ukrainian.dll'
$moduleReferences = @('mscorlib', 'netstandard', 'System', 'System.Core', 'System.IO.Compression', 'Assembly-CSharp',
    'Unity.TextMeshPro', 'UnityEngine.CoreModule', 'UnityEngine.TextCoreFontEngineModule',
    'UnityEngine.TextCoreTextEngineModule', 'UnityEngine.TextRenderingModule', 'UnityEngine.UI',
    'UnityEngine.UIModule', 'UnityEngine.ImageConversionModule')
$moduleOptions = @('/nologo', '/noconfig', '/nostdlib', '/optimize+', '/target:library', '/codepage:65001',
    "/resource:$localePath,locale.gz", "/out:$modulePath")
$moduleOptions += $moduleReferences | ForEach-Object { "/reference:$(Join-Path $managed "$_.dll")" }
& $frameworkCompiler @moduleOptions (Join-Path $PSScriptRoot 'Locale.cs') (Join-Path $PSScriptRoot 'MenuShadow.cs') (Join-Path $PSScriptRoot 'TextLayout.cs') (Join-Path $PSScriptRoot 'FanArt.cs')
if ($LASTEXITCODE -ne 0) {
    throw 'Unity module compilation failed.'
}

$patchPath = Join-Path $outputFolder 'CloverPit-UA.patch.gz'
& $pythonPath $builder --game $gameFolder --output $patchPath --module $modulePath
if ($LASTEXITCODE -ne 0) {
    throw 'Localization patch build failed.'
}

$exePath = Join-Path $outputFolder 'CloverPit-UA.exe'
$compilerOptions = @('/nologo', '/optimize+', '/target:winexe', '/platform:anycpu', '/codepage:65001',
    '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll', '/reference:System.Web.Extensions.dll',
    "/resource:$patchPath,clover-ua.patch.gz", "/out:$exePath")
& $frameworkCompiler @compilerOptions (Join-Path $PSScriptRoot 'CloverPit-UA.cs') (Join-Path $PSScriptRoot 'InstallerWindow.cs') (Join-Path $PSScriptRoot 'UnityRegistration.cs')
if ($LASTEXITCODE -ne 0) {
    throw 'Installer compilation failed.'
}

$manual = Join-Path $outputFolder 'manual'
[void][IO.Directory]::CreateDirectory($manual)
Copy-Item -LiteralPath $modulePath -Destination $manual
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CloverPit-UA-fan-art.zip') -Destination $manual

$archivePath = Join-Path $outputFolder 'CloverPit-UA-v1.2.7-22785177.zip'
$files = @((Join-Path $PSScriptRoot 'COMPAT.md'), $exePath, $patchPath, (Join-Path $PSScriptRoot 'README.md'), (Join-Path $PSScriptRoot 'MANUAL.md'),
    (Join-Path $PSScriptRoot 'INTEGRATION.md'), (Join-Path $PSScriptRoot 'Prepare-Manual.py'), (Join-Path $PSScriptRoot 'LICENSE'), $manual)
Compress-Archive -LiteralPath $files -DestinationPath $archivePath -Force
Get-Item -LiteralPath $archivePath
