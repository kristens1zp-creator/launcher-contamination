<#
.SYNOPSIS
    Собирает релизные архивы client.zip и jre.zip для лаунчера.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools/pack-archives.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools/pack-archives.ps1 -Owner kristens1zp-creator -Tag v1.7.10-1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools/pack-archives.ps1 -SkipClient
#>
[CmdletBinding()]
param(
    [string]$ClientDir = '',
    [string]$JreDir = '',
    [string]$OutputDir = '',
    [switch]$SkipClient,
    [switch]$SkipJre,
    [string]$Owner = '',
    [string]$Repo = 'launcher-contamination',
    [string]$Tag = 'v1.7.10-1',
    [string]$ServerIp = '',
    [int]$ServerPort = 25565
)

$ErrorActionPreference = 'Stop'

if (-not $ClientDir) { $ClientDir = Join-Path $PSScriptRoot '..\pack\client' }
if (-not $JreDir) { $JreDir = Join-Path $PSScriptRoot '..\pack\jre' }
if (-not $OutputDir) { $OutputDir = Join-Path $PSScriptRoot '..\dist' }

Add-Type -AssemblyName System.IO.Compression | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem | Out-Null

$excludedNames = @(
    'README.md', 'README.txt', '.gitkeep', '.gitignore', '.DS_Store', 'Thumbs.db', 'desktop.ini'
)

function Resolve-ExistingDirectory([string]$path, [string]$role) {
    $full = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path)
    if (-not (Test-Path -LiteralPath $full -PathType Container)) {
        throw "$role не найдена: $full"
    }

    return (Get-Item -LiteralPath $full).FullName
}

function Test-JarCount([string]$directory) {
    if (-not (Test-Path -LiteralPath $directory -PathType Container)) {
        return 0
    }

    return @(Get-ChildItem -LiteralPath $directory -Recurse -File -Filter '*.jar' -ErrorAction SilentlyContinue).Count
}

function New-ZipFromDirectory([string]$sourceDir, [string]$archivePath) {
    if (Test-Path -LiteralPath $archivePath) {
        Remove-Item -LiteralPath $archivePath -Force
    }

    $files = @(
        Get-ChildItem -LiteralPath $sourceDir -Recurse -File -Force |
            Where-Object {
                $excludedNames -notcontains $_.Name -and
                -not $_.Name.EndsWith('.bak', [StringComparison]::OrdinalIgnoreCase)
            } |
            Sort-Object FullName
    )

    if ($files.Count -eq 0) {
        throw "Нечего упаковывать: $sourceDir пуста."
    }

    Write-Host ("  файлов: {0}" -f $files.Count)

    $archive = [System.IO.Compression.ZipFile]::Open(
        $archivePath, [System.IO.Compression.ZipArchiveMode]::Create)

    try {
        $index = 0
        foreach ($file in $files) {
            $relative = $file.FullName.Substring($sourceDir.Length).TrimStart('\', '/')
            $entryName = $relative.Replace('\', '/')
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $archive, $file.FullName, $entryName, [System.IO.Compression.CompressionLevel]::Optimal)

            $index++
            if ($index % 500 -eq 0) {
                Write-Host ("  добавлено {0} / {1}" -f $index, $files.Count)
            }
        }
    }
    finally {
        $archive.Dispose()
    }
}

function Write-ArchiveInfo([string]$path) {
    $item = Get-Item -LiteralPath $path
    $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    Write-Host ("{0}: {1:N1} МБ" -f $item.Name, ($item.Length / 1MB))
    Write-Host ("  SHA256: {0}" -f $hash)
}

function Assert-JavaRuntime([string]$directory) {
    $javaw = Join-Path $directory 'bin\javaw.exe'
    if (-not (Test-Path -LiteralPath $javaw -PathType Leaf)) {
        throw "В Java не найден bin\javaw.exe: $javaw"
    }
}

function Assert-Client([string]$directory) {
    $jarCount = Test-JarCount (Join-Path $directory 'libraries')
    if ($jarCount -eq 0) {
        throw "В $directory\libraries нет ни одного .jar"
    }

    $versionJars = @(Get-ChildItem -LiteralPath (Join-Path $directory 'versions') -Recurse -File -Filter '*.jar' -ErrorAction SilentlyContinue)
    if ($versionJars.Count -eq 0) {
        throw "В $directory\versions нет главного .jar"
    }

    if (-not ($versionJars | Where-Object { $_.Name -eq '1.7.10-Forge.jar' })) {
        Write-Warning "Главный jar не называется 1.7.10-Forge.jar — лаунчер возьмёт самый крупный .jar из versions."
    }

    $nativesDir = Join-Path $directory 'natives'
    $natives = @(Get-ChildItem -LiteralPath $nativesDir -Recurse -File -ErrorAction SilentlyContinue)
    if ($natives.Count -eq 0) {
        throw "В $nativesDir нет dll — игра не запустится."
    }

    if (-not (Test-Path -LiteralPath (Join-Path $directory 'assets') -PathType Container)) {
        Write-Warning "Папка assets отсутствует: не будет звуков и языковых файлов."
    }
}

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$OutputDir = (Get-Item -LiteralPath $OutputDir).FullName

Write-Host '=== Сборка релизных архивов ==='

if (-not $SkipJre) {
    $resolvedJre = Resolve-ExistingDirectory $JreDir 'Java (pack/jre)'
    Assert-JavaRuntime $resolvedJre

    Write-Host '[1/2] jre.zip'
    $jreArchive = Join-Path $OutputDir 'jre.zip'
    New-ZipFromDirectory $resolvedJre $jreArchive
    Write-ArchiveInfo $jreArchive
}

if (-not $SkipClient) {
    $resolvedClient = Resolve-ExistingDirectory $ClientDir 'Клиент (pack/client)'
    Assert-Client $resolvedClient

    Write-Host '[2/2] client.zip'
    $clientArchive = Join-Path $OutputDir 'client.zip'
    New-ZipFromDirectory $resolvedClient $clientArchive
    Write-ArchiveInfo $clientArchive
}

if ($Owner) {
    $baseUrl = "https://github.com/$Owner/$Repo/releases/download/$Tag"
    $manifest = [ordered]@{
        client_version = $Tag
        client_url     = "$baseUrl/client.zip"
        jre_url        = "$baseUrl/jre.zip"
        server_ip      = $ServerIp
        server_port    = $ServerPort
    }

    $manifestPath = Join-Path $OutputDir 'manifest.json'
    $json = $manifest | ConvertTo-Json
    [System.IO.File]::WriteAllText($manifestPath, $json, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host "manifest.json: $manifestPath"
}

Write-Host 'Готово. Архивы лежат в:' $OutputDir
Write-Host 'Загрузка в релиз:'
Write-Host ("  gh release create {0} `"{1}\client.zip`" `"{1}\jre.zip`" `"{1}\manifest.json`" --title `"{0}`"" -f $Tag, $OutputDir)
