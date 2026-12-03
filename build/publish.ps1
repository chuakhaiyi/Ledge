param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [string]$OutputDir = "artifacts\app",
    # Local test builds only: without a product ID, any Lemon Squeezy key would unlock Pro.
    [switch]$AllowUnconfiguredPro,
    # Every Pro feature on, no licence key needed (for your own use; not the version to sell).
    [switch]$ProUnlocked
)

$ErrorActionPreference = 'Stop'

$projectPath = Join-Path $PSScriptRoot "..\src\Ledge.App\Ledge.App.csproj"
$outputPath = Join-Path $PSScriptRoot "..\$OutputDir"
$repoPath = Split-Path $PSScriptRoot -Parent
$outputPath = [IO.Path]::GetFullPath($outputPath)
$artifactRoot = [IO.Path]::GetFullPath((Join-Path $repoPath 'artifacts'))
if ($outputPath -ne $artifactRoot -and !$outputPath.StartsWith($artifactRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Publish output must be inside the artifacts folder.' }

$licenseSource = Get-Content -LiteralPath (Join-Path $repoPath 'src\Ledge.Core\Services\ProLicense.cs') -Raw
if ($licenseSource -match 'long ProductId = 0;' -and !$ProUnlocked) {
    if (!$AllowUnconfiguredPro) { throw 'Set ProductId and CheckoutUrl in src/Ledge.Core/Services/ProLicense.cs from your Lemon Squeezy dashboard, or pass -AllowUnconfiguredPro for a local test build.' }
    Write-Warning 'Ledge Pro product ID is not set: this build accepts any Lemon Squeezy key. Do not distribute it.'
}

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
    -p:LedgeProUnlocked=$($ProUnlocked.IsPresent.ToString().ToLower()) `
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
        $release = New-Item -ItemType Directory -Force -Path "$repoPath\artifacts\installer"
        Get-ChildItem -LiteralPath $outputPath -File | Where-Object { $_.Extension -in @('.pdb', '.lib') } | ForEach-Object { Remove-Item -LiteralPath $_.FullName }
        $portable = Join-Path $release.FullName 'Ledge-Portable-win-x64.zip'
        # Explicit contents: never include PDBs or alternate runtime architectures.
        Compress-Archive -Path "$outputPath\Ledge.exe" -DestinationPath $portable -Force
        (Get-FileHash -LiteralPath $portable -Algorithm SHA256).Hash | Set-Content -LiteralPath "$portable.sha256"
    }
} else {
    Write-Host "Build failed!" -ForegroundColor Red
    throw "Publish failed with exit code $LASTEXITCODE"
}
