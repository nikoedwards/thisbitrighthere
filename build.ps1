[CmdletBinding()]
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$project = $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'Windows x64 with .NET Framework 4.8 is required.' }
$dist = Join-Path $project 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
$references = @('System.Net.Http.dll','System.Web.Extensions.dll','System.Security.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll','System.Windows.Forms.dll','System.Drawing.dll','WPF\UIAutomationClient.dll','WPF\UIAutomationTypes.dll','WPF\WindowsBase.dll') | ForEach-Object { '/r:' + (Join-Path $framework $_) }
$sources = @(Get-ChildItem -LiteralPath (Join-Path $project 'src') -Filter '*.cs' | ForEach-Object FullName)
$app = Join-Path $dist 'ThisBit.exe'
$icon = '/win32icon:' + (Join-Path $project 'src\ThisBit.ico')
$appIcon = '/resource:' + (Join-Path $project 'src\ThisBit.ico') + ',OneGo.ico'
$guide = '/resource:' + (Join-Path $project 'docs\example\after.png') + ',OneGo.Example.png'
& $compiler /nologo /utf8output /codepage:65001 /platform:x64 /optimize+ /target:winexe $icon $appIcon $guide "/out:$app" @references @sources
if ($LASTEXITCODE) { throw 'Client build failed' }
$setup = Join-Path $dist 'ThisBit-Setup.exe'
& $compiler /nologo /codepage:65001 /target:winexe /platform:x64 $icon $appIcon /r:Microsoft.CSharp.dll /r:System.Windows.Forms.dll "/resource:$app,ThisBit.exe" "/out:$setup" (Join-Path $project 'installer\Setup.cs') (Join-Path $project 'src\ShellIdentity.cs')
if ($LASTEXITCODE) { throw 'Installer build failed' }
if ($Test) {
    $tests = Join-Path $dist 'Checks.exe'
    & $compiler /nologo /codepage:65001 /target:exe /platform:x64 "/out:$tests" "/r:$app" @references (Join-Path $project 'tests\Checks.cs')
    if ($LASTEXITCODE) { throw 'Test build failed' }
    & $tests
    if ($LASTEXITCODE) { throw 'Tests failed' }
}
Write-Output "Built $setup"
