param([string]$Python = 'python')
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
Push-Location $repo
try {
    & $Python evaluation/search/evaluate.py --prepare
    if ($LASTEXITCODE -ne 0) { throw 'Pinned search model export failed.' }
} finally { Pop-Location }
