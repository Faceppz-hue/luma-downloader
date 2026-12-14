$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$framework='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$compiler=Join-Path $framework 'csc.exe'
$refs=@('System.dll','System.Core.dll','System.Runtime.Serialization.dll','System.Web.dll','System.Windows.Forms.dll','System.Drawing.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','System.Xaml.dll')
$argsList=@('/nologo','/target:winexe','/platform:x64','/optimize+','/utf8output',('/out:'+(Join-Path $root 'Luma.exe')),('/win32icon:'+(Join-Path $root 'assets\luma.ico')),('/win32manifest:'+(Join-Path $PSScriptRoot 'app.manifest')),('/resource:'+(Join-Path $PSScriptRoot 'MainWindow.xaml')+',MainWindow.xaml'))
foreach($ref in $refs){$argsList+=('/reference:'+(Join-Path $framework $ref))}
$argsList+=@((Join-Path $PSScriptRoot 'AssemblyInfo.cs'),(Join-Path $PSScriptRoot 'Engine.cs'),(Join-Path $PSScriptRoot 'App.cs'))
& $compiler @argsList
if($LASTEXITCODE -ne 0){throw 'Luma build failed'}
Write-Output ('Built '+(Join-Path $root 'Luma.exe'))
