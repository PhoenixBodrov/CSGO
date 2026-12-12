param([Parameter(Mandatory=$true)][string]$Version, [Parameter(Mandatory=$true)][string]$Tag, [switch]$Publish)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    python verify_modes.py
    if ($LASTEXITCODE -ne 0) { throw 'Config verification failed' }
    & (Join-Path $PSScriptRoot 'build.ps1')
    $testRoot = Join-Path $PSScriptRoot ('verification\ReleaseCheck' + [Guid]::NewGuid().ToString('N'))
    $process = Start-Process -FilePath (Join-Path $PSScriptRoot 'dist\GameAndFeelCS2Setup.exe') -ArgumentList @('--self-test', ('"' + $testRoot + '"')) -WindowStyle Hidden -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw 'Installer verification failed' }
    python release_bundle.py --version $Version --tag $Tag
    if ($LASTEXITCODE -ne 0) { throw 'Release verification failed' }
    $commit = (git rev-parse HEAD).Trim()
    $assets = @('GameAndFeelCS2Setup.exe','GameAndFeelCS2Configs.zip','release.json','SHA256SUMS.txt') | ForEach-Object { Join-Path $PSScriptRoot ('dist\release\' + $_) }
    gh release create $Tag @assets --repo PhoenixBodrov/CSGO --target $commit --title ('CS2 Pack ' + $Version) --notes-file (Join-Path $PSScriptRoot 'RELEASE_NOTES.md') --draft
    if ($LASTEXITCODE -ne 0) { throw 'Release upload failed' }
    if ($Publish) {
        gh release edit $Tag --repo PhoenixBodrov/CSGO --draft=false --latest
        if ($LASTEXITCODE -ne 0) { throw 'Release publication failed' }
    }
} finally { Pop-Location }
