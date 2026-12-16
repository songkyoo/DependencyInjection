[CmdletBinding()]
param(
    [switch] $Verify
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$package = Join-Path $root 'Unity/Packages/com.macaron-games.dependency-injection'
$manifestPath = Join-Path $package 'package.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding utf8
$version = ([xml](Get-Content -LiteralPath "$root/Directory.Build.props" -Raw)).Project.PropertyGroup.Version
$nuget = Join-Path $root 'nupkg'
# 체크아웃 경로와 커밋이 달라도 같은 소스와 도구로 빌드한 DLL을 비교할 수 있게 한다.
$properties = @(
    "-p:PathMap=$root=/_"
    '-p:IncludeSourceRevisionInInformationalVersion=false'
    '-p:DebugType=none'
)

function Invoke-PackageBuild {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet failed ($LASTEXITCODE)"
    }
}

function Assert-PackageFile([string] $RelativePath) {
    $path = Join-Path $package $RelativePath
    if (!(Test-Path -LiteralPath $path -PathType Leaf) -or (Get-Item -LiteralPath $path).Length -eq 0) {
        throw "Missing or empty Unity package file $RelativePath"
    }
}

function Test-RoslynAnalyzerLabel([string] $Path) {
    # Unity가 기록하는 최상위 labels 목록만 검사한다. 다른 필드의 같은 문자열은 무시한다.
    $inLabels = $false
    foreach ($line in Get-Content -LiteralPath $Path -Encoding utf8) {
        if ($line -cmatch '^labels:\s*$') {
            $inLabels = $true
            continue
        }
        if (!$inLabels -or $line -match '^\s*(#|$)') {
            continue
        }
        if ($line -notmatch '^\s*-\s+') {
            break
        }
        if ($line -cmatch '^\s*-\s+RoslynAnalyzer\s*$') {
            return $true
        }
    }
    return $false
}

$files = @{
    'Runtime/Macaron.DependencyInjection.dll' = 'DependencyInjection/bin/Release/netstandard2.1'
    'Analyzers/Macaron.DependencyInjection.Unity.Analyzers.dll' = 'DependencyInjection.Unity.Analyzers/bin/Release/netstandard2.0'
    'Analyzers/Macaron.DependencyInjection.Unity.Generator.dll' = 'DependencyInjection.Unity.Generator/bin/Release/netstandard2.0'
}

foreach ($file in $files.Keys) {
    Assert-PackageFile "$file.meta"
    if ($file -like 'Analyzers/*' -and !(Test-RoslynAnalyzerLabel "$package/$file.meta")) {
        throw "Missing RoslynAnalyzer label in $file.meta"
    }
}

foreach ($project in 'DependencyInjection', 'DependencyInjection.Unity.Analyzers', 'DependencyInjection.Unity.Generator') {
    Invoke-PackageBuild build "$root/src/$project/$project.csproj" -c Release --no-incremental --disable-build-servers '-m:1' @properties
}
Invoke-PackageBuild pack "$root/src/DependencyInjection/DependencyInjection.csproj" -c Release --no-build --disable-build-servers '-m:1' -o $nuget @properties

if (!$Verify) {
    $updated = $manifest -replace '("version"\s*:\s*")[^"]+', ('${1}' + $version)
    [IO.File]::WriteAllText($manifestPath, $updated, [Text.UTF8Encoding]::new($false))
}
if ((Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json).version -cne $version) {
    throw "UPM version does not match $version"
}

foreach ($file in $files.Keys) {
    $source = Join-Path "$root/src/$($files[$file])" (Split-Path $file -Leaf)
    $destination = Join-Path $package $file
    if (!$Verify) {
        Copy-Item -LiteralPath $source -Destination $destination
    }
    if ((Get-FileHash $source).Hash -ne (Get-FileHash $destination).Hash) {
        throw "Stale Unity package file $file"
    }
    $assemblyVersion = [Reflection.AssemblyName]::GetAssemblyName($destination).Version
    if ($assemblyVersion.ToString(3) -ne ($version -split '[-+]')[0]) {
        throw "Unexpected assembly version $assemblyVersion in $file"
    }
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead("$nuget/Macaron.DependencyInjection.$version.nupkg")
try {
    foreach ($name in 'Analyzers', 'Generator') {
        $tool = "analyzers/dotnet/cs/Macaron.DependencyInjection.$name.dll"
        if (!$archive.GetEntry($tool)) {
            throw "Missing $tool"
        }
    }
    if ($archive.Entries.FullName -match 'DependencyInjection\.Unity') {
        throw 'The NuGet package contains Unity files.'
    }

    $stream = $archive.GetEntry('lib/netstandard2.1/Macaron.DependencyInjection.dll').Open()
    try {
        $hash = (Get-FileHash -InputStream $stream).Hash
        if ($hash -ne (Get-FileHash "$package/Runtime/Macaron.DependencyInjection.dll").Hash) {
            throw 'The NuGet and UPM runtimes differ.'
        }
    }
    finally {
        $stream.Dispose()
    }
}
finally {
    $archive.Dispose()
}
Write-Output "Verified NuGet and UPM packages $version"
