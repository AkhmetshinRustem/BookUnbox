param([string]$Output = (Join-Path $PSScriptRoot '../build/BookUnbox.exe'))
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319'
$Output = [IO.Path]::GetFullPath($Output)
New-Item -ItemType Directory -Force ([IO.Path]::GetDirectoryName($Output)) | Out-Null
& (Join-Path $framework 'csc.exe') /nologo /target:winexe "/win32icon:$(Join-Path $PSScriptRoot BookUnbox.ico)" "/win32manifest:$(Join-Path $PSScriptRoot app.manifest)" /optimize+ /platform:anycpu "/out:$Output" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll (Join-Path $PSScriptRoot Catalog.cs) (Join-Path $PSScriptRoot LibraryWindow.cs) (Join-Path $PSScriptRoot AssemblyInfo.cs) (Join-Path $PSScriptRoot UiText.cs)
if ($LASTEXITCODE -ne 0) { throw "Ошибка компиляции: $LASTEXITCODE" }


