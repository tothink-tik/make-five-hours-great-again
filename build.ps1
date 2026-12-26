param([switch]$Test, [switch]$Smoke, [switch]$Package)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$fx = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath "$fx\csc.exe")) { $fx = Join-Path $env:windir 'Microsoft.NET\Framework\v4.0.30319' }
function Invoke-Compilation([string[]]$Parameters) {
    & "$fx\csc.exe" /nologo /codepage:65001 /optimize+ /platform:anycpu /utf8output @Parameters
    if ($LASTEXITCODE -ne 0) { throw "Build error $LASTEXITCODE" }
}
$manifest = Get-Content -LiteralPath '.\plugin\manifest.json' -Encoding UTF8 -Raw | ConvertFrom-Json
$product = $manifest.display_name
$release = "release\$($manifest.version)"
New-Item -ItemType Directory -Force -Path 'build',$release | Out-Null
Invoke-Compilation @('/target:exe','/out:build\MakeIcon.exe','/r:System.Drawing.dll','src\Icon.cs')
& .\build\MakeIcon.exe 'build\AutoPilot.ico'
if ($LASTEXITCODE -ne 0) { throw 'Icon generation failed.' }
$core = @('/resource:LICENSE,license','/resource:NOTICE.md,notice','/r:System.Web.Extensions.dll','/r:System.Security.dll','src\Brand.cs','src\Profile.cs','src\SpeedModels.cs','src\Performance.cs','src\Phone.cs', 'src\Engine.cs', 'src\Codex.cs', 'src\Controller.cs','src\Review.cs','src\Recovery.cs','src\Original.cs')
Invoke-Compilation (@('/target:exe',"/out:$release\CodexBridge.exe",'src\Bridge.cs') + $core)
$ui = @('/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Xaml.dll',
    "/r:$fx\WPF\WindowsBase.dll", "/r:$fx\WPF\PresentationCore.dll", "/r:$fx\WPF\PresentationFramework.dll",
    '/resource:src\Main.xaml,main.xaml','/win32manifest:src\app.manifest','/win32icon:build\AutoPilot.ico', 'src\Dashboard.cs','src\ControlPanel.cs')
Invoke-Compilation (@('/target:winexe', "/out:$release\$product.exe",'src\Program.cs') + $core + $ui)
Invoke-Compilation (@('/target:winexe',"/out:$release\$product-一键安装.exe",'/r:System.Windows.Forms.dll',
    '/resource:plugin\codex-compat.json,plugin','/resource:plugin\marketplace.json,marketplace',
    "/resource:$release\$product.exe,dashboard","/resource:$release\CodexBridge.exe,bridge",
    '/win32manifest:src\app.manifest','/win32icon:build\AutoPilot.ico','src\Installer.cs') + $core)

if ($Test) {
    Invoke-Compilation @('/target:exe','/out:build\codex.exe','/r:System.Web.Extensions.dll','tests\FakeCli.cs')
    Invoke-Compilation (@('/target:exe','/out:build\Tests.exe','tests\Tests.cs','tests\Features.cs') + $core + $ui)
    & .\build\Tests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Test error.' }
    & .\tests\Bridge.ps1 -Bridge (Join-Path $release 'CodexBridge.exe')
}
if ($Smoke) {
    Invoke-Compilation @('/target:exe','/out:build\ReleaseSmoke.exe','/r:System.Xaml.dll',
        "/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll",
        'tests\ReleaseSmoke.cs')
    & .\build\ReleaseSmoke.exe (Join-Path $release "$product.exe")
    if ($LASTEXITCODE -ne 0) { throw 'GUI smoke test error.' }
}
& .\pack.ps1 -Package:$Package
Get-Content -LiteralPath (Join-Path $release 'SHA256SUMS.txt') -Encoding UTF8
