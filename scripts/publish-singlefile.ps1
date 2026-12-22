param(
    [string]$OutputDir = 'publish'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.IO.Compression.FileSystem

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$outputPath = if ([System.IO.Path]::IsPathRooted($OutputDir)) { $OutputDir } else { Join-Path $repoRoot $OutputDir }
$outputPath = [System.IO.Path]::GetFullPath($outputPath)
if ($outputPath.TrimEnd('\', '/') -ieq $repoRoot.TrimEnd('\', '/')) {
    throw "输出目录不能是仓库根目录: $outputPath"
}

$tempRoot = Join-Path $repoRoot '.temp'
$stageDir = Join-Path $tempRoot 'singlefile-stage'
$payloadZip = Join-Path $tempRoot 'singlefile-payload.zip'
$webProject = Join-Path $repoRoot 'src\JetBrainsLicenseServer.Web'
$executableName = 'JetBrainsLicenseServer.exe'
$requiredStageFiles = @('JetBrainsLicenseServer.staticwebassets.endpoints.json', 'appsettings.json')

function Invoke-DotNet {
    param([string[]]$Arguments)

    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments[0]) 失败（退出码 $LASTEXITCODE）"
    }
}

New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null

Write-Host '[1/4] 清空 stage 目录并执行框架依赖发布...'
if (Test-Path -LiteralPath $stageDir) {
    Remove-Item -LiteralPath $stageDir -Recurse -Force
}
New-Item -ItemType Directory -Path $stageDir -Force | Out-Null
if (Test-Path -LiteralPath $payloadZip) {
    Remove-Item -LiteralPath $payloadZip -Force
}
Invoke-DotNet -Arguments @(
    'publish', $webProject,
    '-c', 'Release',
    '-r', 'win-x64',
    '--self-contained', 'false',
    '-o', $stageDir,
    '--nologo'
)

Write-Host '[2/4] 收集 wwwroot / 静态资源清单 / appsettings.json / Seed 并打包 payload zip...'
$wwwrootDir = Join-Path $stageDir 'wwwroot'
if (-not (Test-Path -LiteralPath $wwwrootDir -PathType Container)) {
    throw "stage 目录缺少 wwwroot: $wwwrootDir"
}
$seedDir = Join-Path $stageDir 'Seed'
if (-not (Test-Path -LiteralPath $seedDir -PathType Container)) {
    throw "stage 目录缺少 Seed: $seedDir"
}
foreach ($requiredFile in $requiredStageFiles) {
    $requiredPath = Join-Path $stageDir $requiredFile
    if (-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)) {
        throw "stage 目录缺少 $requiredFile"
    }
}

$stagePrefix = $stageDir.TrimEnd('\') + '\'
$payloadEntries = New-Object System.Collections.Generic.List[object]
foreach ($rootDir in @($wwwrootDir, $seedDir)) {
    foreach ($file in Get-ChildItem -LiteralPath $rootDir -Recurse -File) {
        $entryName = $file.FullName.Substring($stagePrefix.Length).Replace('\', '/')
        $payloadEntries.Add([pscustomobject]@{ SourcePath = $file.FullName; EntryName = $entryName })
    }
}
foreach ($requiredFile in $requiredStageFiles) {
    $payloadEntries.Add([pscustomobject]@{
        SourcePath = (Join-Path $stageDir $requiredFile)
        EntryName = $requiredFile
    })
}

$zipStream = [System.IO.File]::Open($payloadZip, [System.IO.FileMode]::Create)
try {
    $archive = [System.IO.Compression.ZipArchive]::new($zipStream, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($entry in $payloadEntries) {
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $archive,
                $entry.SourcePath,
                $entry.EntryName,
                [System.IO.Compression.CompressionLevel]::Optimal)
        }
    }
    finally {
        $archive.Dispose()
    }
}
finally {
    $zipStream.Dispose()
}

Write-Host "[2/4] payload 已打包: $payloadZip（$($payloadEntries.Count) 个条目）"

Write-Host '[3/4] 发布单文件 exe（条件内嵌 payload）...'
if (Test-Path -LiteralPath $outputPath) {
    Remove-Item -LiteralPath $outputPath -Recurse -Force
}
Invoke-DotNet -Arguments @(
    'publish', $webProject,
    '-c', 'Release',
    '-r', 'win-x64',
    '--self-contained', 'false',
    '-p:PublishSingleFile=true',
    "-p:EmbeddedPayload=$payloadZip",
    '-o', $outputPath,
    '--nologo'
)

Write-Host '[4/4] 清理发布目录残留并断言只剩单个 exe...'
$executablePath = Join-Path $outputPath $executableName
if (-not (Test-Path -LiteralPath $executablePath -PathType Leaf)) {
    throw "发布产物缺少 ${executableName}: $outputPath"
}

$residue = @(Get-ChildItem -LiteralPath $outputPath -Force | Where-Object { $_.Name -ne $executableName })
foreach ($item in $residue) {
    Remove-Item -LiteralPath $item.FullName -Recurse -Force
}

$remaining = @(Get-ChildItem -LiteralPath $outputPath -Force)
if ($remaining.Count -ne 1 -or $remaining[0].Name -ne $executableName) {
    $names = ($remaining | ForEach-Object { $_.Name }) -join ', '
    throw "发布目录应只包含 $executableName，实际包含: $names"
}

$executableSize = (Get-Item -LiteralPath $executablePath).Length
Write-Host "完成: $executablePath（$executableSize 字节）；已清理残留 $($residue.Count) 项"
