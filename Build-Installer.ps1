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

$patchPath = Join-Path $outputFolder 'clover-ua.patch.gz'
& $pythonPath (Join-Path $PSScriptRoot 'build_clover_ua.py') --game $gameFolder --output $patchPath
if ($LASTEXITCODE -ne 0) {
    throw 'Localization patch build failed.'
}

$exePath = Join-Path $outputFolder 'CloverPit-UA.exe'
$compilerOptions = @('/nologo', '/optimize+', '/target:winexe', '/platform:anycpu', '/codepage:65001',
    '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll',
    "/resource:$patchPath,clover-ua.patch.gz", "/out:$exePath")
& $frameworkCompiler @compilerOptions (Join-Path $PSScriptRoot 'CloverPit-UA.cs')
if ($LASTEXITCODE -ne 0) {
    throw 'Installer compilation failed.'
}

$archivePath = Join-Path $outputFolder 'CloverPit-UA-v1.0.5-22785177.zip'
Compress-Archive -LiteralPath $exePath, (Join-Path $PSScriptRoot 'README.md') -DestinationPath $archivePath -Force
Get-Item -LiteralPath $archivePath
