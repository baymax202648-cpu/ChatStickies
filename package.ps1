$ErrorActionPreference = "Stop"

$projectDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$distDir = Join-Path $projectDir "dist"
$version = "v1.0"

# 1. Clean build first
& powershell -ExecutionPolicy Bypass -File (Join-Path $projectDir "build.ps1")
if ($LASTEXITCODE -ne 0) { throw "编译失败" }

if (-not (Test-Path $distDir)) { New-Item -ItemType Directory -Path $distDir | Out-Null }

# 2. Build Portable Windows Release ZIP (clean, zero personal data!)
$portableStage = Join-Path $distDir "ChatStickies-$version-Windows-Portable"
$portableZip = Join-Path $distDir "ChatStickies-$version-Windows-Portable.zip"
if (Test-Path $portableStage) { Remove-Item $portableStage -Recurse -Force }
if (Test-Path $portableZip) { Remove-Item $portableZip -Force }
New-Item -ItemType Directory -Path $portableStage | Out-Null

Copy-Item (Join-Path $projectDir "ChatStickies.exe") $portableStage
Copy-Item (Join-Path $projectDir "run.bat") $portableStage
Copy-Item (Join-Path $projectDir "README.md") $portableStage
Copy-Item (Join-Path $projectDir "LICENSE") $portableStage

Compress-Archive -Path "$portableStage\*" -DestinationPath $portableZip -CompressionLevel Optimal
Remove-Item $portableStage -Recurse -Force

# 3. Build Clean GitHub Source ZIP (src + scripts + docs, strictly excluding data/ and exe)
$sourceStage = Join-Path $distDir "ChatStickies-$version-GitHub-Source"
$sourceZip = Join-Path $distDir "ChatStickies-$version-GitHub-Source.zip"
if (Test-Path $sourceStage) { Remove-Item $sourceStage -Recurse -Force }
if (Test-Path $sourceZip) { Remove-Item $sourceZip -Force }
New-Item -ItemType Directory -Path $sourceStage | Out-Null

Copy-Item (Join-Path $projectDir "src") $sourceStage -Recurse
Copy-Item (Join-Path $projectDir "build.ps1") $sourceStage
Copy-Item (Join-Path $projectDir "package.ps1") $sourceStage
Copy-Item (Join-Path $projectDir "run.bat") $sourceStage
Copy-Item (Join-Path $projectDir "README.md") $sourceStage
Copy-Item (Join-Path $projectDir "LICENSE") $sourceStage
Copy-Item (Join-Path $projectDir ".gitignore") $sourceStage

Compress-Archive -Path "$sourceStage\*" -DestinationPath $sourceZip -CompressionLevel Optimal
Remove-Item $sourceStage -Recurse -Force

Write-Host "打包完成：" -ForegroundColor Green
Get-ChildItem $distDir -Filter "*.zip" | Select-Object Name, @{N="SizeKB";E={[math]::Round($_.Length/1KB,1)}}, FullName | Format-Table -AutoSize
