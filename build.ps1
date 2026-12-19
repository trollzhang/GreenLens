$ErrorActionPreference = 'Stop'

$compilerCandidates = @(
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)
$compiler = $compilerCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $compiler) {
    throw '未找到 .NET Framework csc.exe。请安装 .NET Framework 开发工具后重试。'
}

$outputDirectory = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
$outputFile = Join-Path $outputDirectory 'GreenLens.exe'
$iconFile = Join-Path $PSScriptRoot 'green.ico'
$sourceFiles = @(
    'Detector.cs',
    'Engine.cs',
    'FontFile.cs',
    'Layout.cs',
    'Raster.cs',
    'Window.cs'
) | ForEach-Object { Join-Path $PSScriptRoot $_ }

$compilerArgs = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    ('/out:' + $outputFile),
    ('/win32icon:' + $iconFile),
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll'
) + $sourceFiles

& $compiler @compilerArgs
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}
Write-Output "构建完成：$outputFile"
