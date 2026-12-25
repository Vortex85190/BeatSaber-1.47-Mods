param(
    [string]$BSInstancesRoot = "D:\BSManager\BSInstances",
    [string]$OutDir = ".\dist"
)

$ErrorActionPreference = "Stop"
$csproj = Join-Path $PSScriptRoot "BeatVoiceChat.csproj"
$lic = Join-Path $PSScriptRoot "LICENSE"

if (-not (Test-Path $OutDir)) {
    New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
}

$instances = Get-ChildItem $BSInstancesRoot -Directory | Where-Object {
    (Test-Path (Join-Path $_.FullName "Plugins\MultiplayerCore.dll")) -and
    (Test-Path (Join-Path $_.FullName "Plugins\SiraUtil.dll")) -and
    (Test-Path (Join-Path $_.FullName "Plugins\BSML.dll"))
}

foreach ($inst in $instances) {
    $verName = if ($inst.Name -eq "Beat Saber") { "1.47.0" } else { $inst.Name }
    Write-Host "Building BeatVoiceChat for Beat Saber $verName ($($inst.FullName))..." -ForegroundColor Cyan

    dotnet build $csproj -c Release -p:BeatSaberDir="$($inst.FullName)" | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "Build failed for $verName"
        continue
    }

    $dll = Join-Path $PSScriptRoot "bin\Release\netstandard2.1\BeatVoiceChat.dll"
    $stage = Join-Path $OutDir "_stage_$verName"
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    New-Item -ItemType Directory -Path (Join-Path $stage "Plugins") -Force | Out-Null
    Copy-Item $dll (Join-Path $stage "Plugins\BeatVoiceChat.dll") -Force
    Copy-Item $lic (Join-Path $stage "LICENSE") -Force

    $zipPath = Join-Path $OutDir "BeatVoiceChat-BS$verName.zip"
    Compress-Archive -Path "$stage\*" -DestinationPath $zipPath -Force
    Remove-Item $stage -Recurse -Force
    Write-Host "Created $zipPath" -ForegroundColor Green
}
