[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string]$OutputPath
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path

$tags = @(git -C $repo tag --points-at HEAD 'v*' |
    Where-Object { $_ -match '^v[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$' } |
    Sort-Object -Unique)

if ($tags.Count -eq 0) {
    [Console]::Error.WriteLine('HEAD must be on a vX.Y.Z release tag to build the Windows portable zip.')
    [Console]::Error.WriteLine('Check out a release tag (for example: git checkout v1.4.0) or tag HEAD first.')
    exit 1
}

if ($tags.Count -gt 1) {
    [Console]::Error.WriteLine("HEAD has multiple release tags ($($tags -join ' ')); keep only one release tag on HEAD.")
    exit 1
}

$tag = $tags[0]
$version = $tag.Substring(1)

if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $OutputPath = Join-Path (Get-Location).Path "TSDM-$version-win-x64.zip"
} elseif ([System.IO.Path]::IsPathRooted($OutputPath)) {
    $OutputPath = [System.IO.Path]::GetFullPath($OutputPath)
} else {
    $OutputPath = [System.IO.Path]::GetFullPath((Join-Path (Get-Location).Path $OutputPath))
}

$commitEpoch = [long](git -C $repo show -s --format=%ct HEAD).Trim()
if ($commitEpoch -lt 315532800) {
    $commitEpoch = 315532800
}
$zipTimestamp = [DateTimeOffset]::FromUnixTimeSeconds($commitEpoch).UtcDateTime

$staging = Join-Path ([System.IO.Path]::GetTempPath()) ("tsdm-win-portable-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $staging | Out-Null

try {
    $publishDir = Join-Path $staging 'publish'
    $bundleRoot = Join-Path $staging 'bundle'
    $bundleDir = Join-Path $bundleRoot 'TSDM'
    $stagedZip = Join-Path $staging "TSDM-$version-win-x64.zip"

    & dotnet publish (Join-Path $repo 'src\Tsdm.App\Tsdm.App.csproj') `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:TsdmWindowsPortable=true `
        -p:PublishReadyToRun=true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -warnaserror `
        -o $publishDir
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }

    $publishedExe = Join-Path $publishDir 'Tsdm.App.exe'
    $publishedThemes = Join-Path $publishDir 'Themes'
    if (-not (Test-Path -LiteralPath $publishedExe -PathType Leaf)) {
        throw 'Publish output is missing Tsdm.App.exe.'
    }
    if (-not (Test-Path -LiteralPath $publishedThemes -PathType Container)) {
        throw 'Publish output is missing Themes/.'
    }

    $unexpected = @(Get-ChildItem -LiteralPath $publishDir -Force | Where-Object {
        $_.Name -ne 'Tsdm.App.exe' -and $_.Name -ne 'Themes' -and $_.Extension -ne '.pdb'
    })
    if ($unexpected.Count -gt 0) {
        $names = ($unexpected | ForEach-Object { $_.FullName }) -join [Environment]::NewLine
        throw "Unexpected files in publish output:`n$names"
    }

    New-Item -ItemType Directory -Path $bundleDir | Out-Null
    Move-Item -LiteralPath $publishedExe -Destination (Join-Path $bundleDir 'TSDM.exe')
    Copy-Item -LiteralPath $publishedThemes -Destination (Join-Path $bundleDir 'Themes') -Recurse

    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem

    $bundlePrefix = $bundleRoot.TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
    $entries = [System.Collections.Generic.List[object]]::new()
    Get-ChildItem -LiteralPath $bundleRoot -Recurse -Force | ForEach-Object {
        $rel = $_.FullName.Substring($bundlePrefix.Length).Replace('\', '/')
        if ($_.PSIsContainer) {
            $entries.Add([pscustomobject]@{ Name = "$rel/"; FullPath = $null })
        } else {
            $entries.Add([pscustomobject]@{ Name = $rel; FullPath = $_.FullName })
        }
    }
    $sorted = $entries | Sort-Object -Property Name

    $archive = [System.IO.Compression.ZipFile]::Open($stagedZip, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($item in $sorted) {
            if ($null -eq $item.FullPath) {
                $entry = $archive.CreateEntry($item.Name)
                $entry.LastWriteTime = $zipTimestamp
            } else {
                $entry = $archive.CreateEntry($item.Name, [System.IO.Compression.CompressionLevel]::Optimal)
                $entry.LastWriteTime = $zipTimestamp
                $inStream = [System.IO.File]::OpenRead($item.FullPath)
                try {
                    $outStream = $entry.Open()
                    try {
                        $inStream.CopyTo($outStream)
                    } finally {
                        $outStream.Dispose()
                    }
                } finally {
                    $inStream.Dispose()
                }
            }
        }
    } finally {
        $archive.Dispose()
    }

    & dotnet run (Join-Path $repo 'packaging\windows\verify-portable.cs') -- $stagedZip $version
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }

    $outputDir = Split-Path -Path $OutputPath -Parent
    if (-not [string]::IsNullOrWhiteSpace($outputDir)) {
        New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
    }
    Move-Item -LiteralPath $stagedZip -Destination $OutputPath -Force
    Write-Output "Created $OutputPath"
} finally {
    if (Test-Path -LiteralPath $staging) {
        Remove-Item -LiteralPath $staging -Recurse -Force
    }
}
