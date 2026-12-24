$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
[System.IO.Directory]::CreateDirectory((Join-Path $root "dist")) | Out-Null
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$zip = Join-Path $root 'payload.zip'
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip }
$archive = [System.IO.Compression.ZipFile]::Open($zip, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    Get-ChildItem -LiteralPath (Join-Path $root 'payload\cfg') -File -Filter '*.cfg' | ForEach-Object {
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $_.FullName, ('cfg/' + $_.Name), [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
} finally { $archive.Dispose() }
$references = @('System.dll','System.Core.dll','Microsoft.CSharp.dll','System.Runtime.Serialization.dll','System.IO.Compression.dll','System.Windows.Forms.dll','System.Xaml.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll') | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
& (Join-Path $framework 'csc.exe') /nologo /target:winexe /platform:anycpu /optimize+ /utf8output ('/out:' + (Join-Path $root 'dist\GameAndFeelCS2Setup.exe')) ('/win32manifest:' + (Join-Path $root 'src\app.manifest')) ('/resource:' + $zip + ',payload.zip') ('/resource:' + (Join-Path $root 'src\Installer.xaml') + ',Installer.xaml') $references (Join-Path $root 'src\FenixSetup.cs') (Join-Path $root 'src\Updates.cs') (Join-Path $root 'src\SelfTest.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed' }
$branded = Join-Path $root 'dist\GameAndFeelCS2Setup.exe'
Get-FileHash -LiteralPath $branded -Algorithm SHA256
