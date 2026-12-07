param(
    [string]$Configuration = 'Release',
    [switch]$SkipPublish
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$publishDir = Join-Path $root 'publish'
$distDir = Join-Path $root 'dist'

function Find-Iscc {
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe')
    )

    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate)) {
            return $candidate
        }
    }

    return $null
}

Push-Location $root
try {
    if (-not $SkipPublish) {
        if (Test-Path -LiteralPath $publishDir) {
            Remove-Item -LiteralPath $publishDir -Recurse -Force
        }

        Write-Host 'Публикация Contamination.exe…'
        & dotnet publish 'MyLauncher.csproj' `
            -c $Configuration `
            -r win-x64 `
            --self-contained true `
            -p:PublishSingleFile=true `
            -p:IncludeNativeLibrariesForSelfExtract=true `
            -p:EnableCompressionInSingleFile=true `
            -o $publishDir

        if ($LASTEXITCODE -ne 0) {
            throw "dotnet publish завершился с кодом $LASTEXITCODE."
        }
    }

    $exe = Join-Path $publishDir 'Contamination.exe'
    if (-not (Test-Path -LiteralPath $exe)) {
        throw "Не найден $exe. Сначала выполните публикацию."
    }

    $iscc = Find-Iscc
    if (-not $iscc) {
        throw 'Не найден ISCC.exe. Установите Inno Setup 6.'
    }

    Write-Host 'Сборка установщика…'
    & $iscc (Join-Path $root 'installer\contamination.iss')
    if ($LASTEXITCODE -ne 0) {
        throw "ISCC завершился с кодом $LASTEXITCODE."
    }

    New-Item -ItemType Directory -Force -Path $distDir | Out-Null
    Copy-Item -LiteralPath $exe -Destination (Join-Path $distDir 'Contamination.exe') -Force

    Write-Host ''
    Write-Host 'Готово:'
    Get-ChildItem -LiteralPath $distDir |
        Select-Object Name, @{ Name = 'Size, MB'; Expression = { [math]::Round($_.Length / 1MB, 1) } }
}
finally {
    Pop-Location
}
