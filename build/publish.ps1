param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [string]$OutputDir = "artifacts\app",
    [string]$ModelDir = "artifacts\models\bge-small-en-v1.5",
    [string]$VCRuntimeDir = ""
)

$ErrorActionPreference = 'Stop'

$projectPath = Join-Path $PSScriptRoot "..\src\Ledge.App\Ledge.App.csproj"
$outputPath = Join-Path $PSScriptRoot "..\$OutputDir"
$repoPath = Split-Path $PSScriptRoot -Parent
$outputPath = [IO.Path]::GetFullPath($outputPath)
$artifactRoot = [IO.Path]::GetFullPath((Join-Path $repoPath 'artifacts'))
if ($outputPath -ne $artifactRoot -and !$outputPath.StartsWith($artifactRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Publish output must be inside the artifacts folder.' }
$modelPath = Join-Path $repoPath $ModelDir
$modelLock = Get-Content -LiteralPath "$PSScriptRoot\search-model.json" -Raw | ConvertFrom-Json
$manifest = Get-Content -LiteralPath "$modelPath\manifest.json" -Raw | ConvertFrom-Json
if ($manifest.revision -ne $modelLock.revision -or $manifest.threshold -ne $modelLock.threshold) { throw 'Run build/prepare-search.ps1 to export the pinned release model.' }
foreach ($file in @('model.onnx', 'vocab.txt')) {
    if ((Get-FileHash -LiteralPath "$modelPath\$file" -Algorithm SHA256).Hash -ne $manifest.sha256.$file) { throw "Search asset checksum mismatch: $file" }
}
if (!$VCRuntimeDir) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path -LiteralPath $vswhere) {
        $installations = & $vswhere -all -products '*' -property installationPath
        $VCRuntimeDir = @($installations | ForEach-Object { Get-ChildItem -Path "$_\VC\Redist\MSVC\*\x64\Microsoft.VC143.CRT" -Directory -ErrorAction SilentlyContinue }) | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
    }
}
if (!$VCRuntimeDir -or !(Test-Path -LiteralPath "$VCRuntimeDir\msvcp140.dll")) { throw 'Install Visual Studio C++ build tools or pass -VCRuntimeDir pointing to its x64 redistributable CRT folder.' }

Write-Host "Publishing Ledge.App..." -ForegroundColor Cyan
Write-Host "Configuration: $Configuration" -ForegroundColor Gray
Write-Host "Runtime: $Runtime" -ForegroundColor Gray
Write-Host "Output: $outputPath" -ForegroundColor Gray

# WPF doesn't support trimming with single-file publishing
# https://aka.ms/dotnet-illink/wpf
dotnet publish $projectPath `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $outputPath

if ($LASTEXITCODE -eq 0) {
    $exePath = Join-Path $outputPath "Ledge.App.exe"
    $finalPath = Join-Path $outputPath "Ledge.exe"
    if (Test-Path $exePath) {
        Move-Item $exePath $finalPath -Force
        Write-Host "Build successful! Output: $finalPath" -ForegroundColor Green

        # Generate SHA256
        $hash = Get-FileHash $finalPath -Algorithm SHA256
        $hashPath = $finalPath + ".sha256"
        Set-Content -Path $hashPath -Value $hash.Hash
        Write-Host "SHA256: $($hash.Hash)" -ForegroundColor Gray
        $modelOutput = New-Item -ItemType Directory -Force -Path "$outputPath\models\search"
        foreach ($file in @('model.onnx', 'vocab.txt', 'manifest.json')) { Copy-Item -LiteralPath "$modelPath\$file" -Destination $modelOutput.FullName -Force }
        foreach ($file in @('msvcp140.dll', 'msvcp140_1.dll', 'vcruntime140.dll', 'vcruntime140_1.dll')) { Copy-Item -LiteralPath "$VCRuntimeDir\$file" -Destination $outputPath -Force }
        $licenseOutput = New-Item -ItemType Directory -Force -Path "$outputPath\licenses"
        Copy-Item -Path "$repoPath\licenses\*" -Destination $licenseOutput.FullName -Force
        $packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
        Copy-Item -LiteralPath "$packages\microsoft.ml.onnxruntime\1.20.1\LICENSE" -Destination "$licenseOutput\ONNX-Runtime-MIT.txt" -Force
        Copy-Item -LiteralPath "$packages\microsoft.ml.onnxruntime\1.20.1\ThirdPartyNotices.txt" -Destination "$licenseOutput\ONNX-ThirdPartyNotices.txt" -Force
        Copy-Item -LiteralPath "$packages\microsoft.ml.tokenizers\2.0.0\LICENSE" -Destination "$licenseOutput\Tokenizers-MIT.txt" -Force
        Copy-Item -LiteralPath "$packages\microsoft.ml.tokenizers\2.0.0\THIRD-PARTY-NOTICES.TXT" -Destination "$licenseOutput\Tokenizers-ThirdPartyNotices.txt" -Force
        $release = New-Item -ItemType Directory -Force -Path "$repoPath\artifacts\installer"
        Get-ChildItem -LiteralPath $outputPath -File | Where-Object { $_.Extension -in @('.pdb', '.lib') } | ForEach-Object { Remove-Item -LiteralPath $_.FullName }
        $portable = Join-Path $release.FullName 'Ledge-Portable-win-x64.zip'
        # Explicit contents: never include PDBs, alternate runtime architectures or evaluation files.
        Compress-Archive -Path "$outputPath\Ledge.exe", "$outputPath\models", "$outputPath\licenses", "$outputPath\msvcp140*.dll", "$outputPath\vcruntime140*.dll" -DestinationPath $portable -Force
        (Get-FileHash -LiteralPath $portable -Algorithm SHA256).Hash | Set-Content -LiteralPath "$portable.sha256"
    }
} else {
    Write-Host "Build failed!" -ForegroundColor Red
    throw "Publish failed with exit code $LASTEXITCODE"
}
