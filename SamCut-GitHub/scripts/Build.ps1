$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$build = Join-Path $root 'build'
New-Item -ItemType Directory -Path $build -Force | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The 64-bit .NET Framework C# compiler was not found.' }
$icon = Join-Path $root 'assets\SamCut.ico'
$logo = Join-Path $root 'assets\SamCutLogo.png'
$appSource = Join-Path $root 'src\app\SamVideoDesktop.cs'
$setupSource = Join-Path $root 'src\installer\SamSetup.cs'
$app = Join-Path $build 'SamCut.exe'
$setup = Join-Path $build 'Setup.exe'
& $compiler /nologo /target:winexe /optimize+ "/win32icon:$icon" "/resource:$logo,SamCutLogo.png" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll "/out:$app" $appSource
if ($LASTEXITCODE -ne 0) { throw 'Application compilation failed.' }
& $compiler /nologo /target:winexe /optimize+ "/win32icon:$icon" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:Microsoft.CSharp.dll "/out:$setup" $setupSource
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Setup.exe.config') -Destination $build -Force
Write-Output "Build complete: $build"
