param([switch]$Test, [switch]$Smoke, [switch]$Package)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$fx = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath "$fx\csc.exe")) { $fx = Join-Path $env:windir 'Microsoft.NET\Framework\v4.0.30319' }
function Get-LanguageResources {
    $source = Join-Path $PSScriptRoot 'locales'
    $base = Get-Content -Raw -LiteralPath (Join-Path $source 'en.json') -Encoding UTF8 | ConvertFrom-Json
    $ids = @($base.PSObject.Properties.Name)
    $locales = Get-Content -Raw -LiteralPath (Join-Path $source 'index.json') -Encoding UTF8 | ConvertFrom-Json
    $seen = @{}
    $literals = 'codex.exe','CodexBridge.exe','codex login','usageLimitExceeded','XHigh','Ultra','gpt-6.2-sol','@BotFather','4.8','OpenAI','Telegram'
    $constants = @{}
    foreach ($key in $ids) {
        $original = $base.$key
        $constants[$key] = @($literals | Where-Object { $original.Contains($_) })
    }
    foreach ($row in $locales) {
        $locale = $row[0]
        if ($row.Count -ne 2 -or $locale -cnotmatch '^[a-z]{2,3}(-[A-Z]{2}|-419)?$' -or
            [string]::IsNullOrWhiteSpace($row[1]) -or $seen.ContainsKey($locale)) { throw "Invalid locale $locale" }
        $seen[$locale] = $true
        $file = Get-Item -LiteralPath (Join-Path $source "$locale.json")
        $messages = Get-Content -Raw -LiteralPath $file.FullName -Encoding UTF8 | ConvertFrom-Json
        if (@($messages.PSObject.Properties.Name).Count -ne $ids.Count) {throw "Language keys changed in $file"}
        foreach ($id in $ids) {
            $value = $messages.$id
            if ($value -isnot [string] -or [string]::IsNullOrWhiteSpace($value)) {throw "Missing text for $id in $file"}
            foreach ($literal in $constants[$id]) {
                if (!$value.Contains($literal)) { throw "Missing $literal in $id in $file" }
            }
            if (!$value.Contains('{') -and !$value.Contains('}') -and !$base.$id.Contains('{')) { continue }
            $wanted = ([regex]::Matches($base.$id, '\{\d+\}').Value | Sort-Object) -join ','
            $actual = ([regex]::Matches($value, '\{\d+\}').Value | Sort-Object) -join ','
            if ($actual -ne $wanted -or ($value -replace '\{\d+\}', '') -match '[{}]') {throw "Format mismatch for $id in $file"}
        }
        $output = Join-Path 'build' ($file.BaseName + '.json.gz')
        $stream = [IO.File]::Create((Join-Path $PSScriptRoot $output))
        try {
            $gz = [IO.Compression.GZipStream]::new($stream, [IO.Compression.CompressionMode]::Compress)
            try {
                $bytes = [IO.File]::ReadAllBytes($file.FullName)
                $gz.Write($bytes, 0, $bytes.Length)
            } finally { $gz.Dispose() }
        } finally { $stream.Dispose() }
        "/resource:$output,loc.$($file.BaseName)"
    }
    if (!$seen.ContainsKey("en")) { throw "The English fallback is required." }
    "/resource:locales\index.json,languages"
}
function Invoke-Compilation([string[]]$Parameters) {
    & "$fx\csc.exe" /nologo /codepage:65001 /optimize+ /platform:anycpu /utf8output @Parameters
    if ($LASTEXITCODE -ne 0) { throw "Build error $LASTEXITCODE" }
}
$manifest = Get-Content -LiteralPath '.\plugin\manifest.json' -Encoding UTF8 -Raw | ConvertFrom-Json
$panel = $manifest.display_name.Replace(' ', '') + '.exe'
$release = "release\$($manifest.version)"
New-Item -ItemType Directory -Force -Path 'build',$release | Out-Null
Invoke-Compilation @('/target:exe','/out:build\MakeIcon.exe','/r:System.Drawing.dll','src\Icon.cs')
& .\build\MakeIcon.exe 'build\AutoPilot.ico'
if ($LASTEXITCODE -ne 0) { throw 'Icon generation failed.' }
$core = @(Get-LanguageResources) + @('src\Locale.cs','/resource:LICENSE,license','/resource:NOTICE.md,notice','/r:System.Web.Extensions.dll','/r:System.Security.dll','src\Brand.cs','src\Profile.cs','src\SpeedModels.cs','src\Performance.cs','src\Phone.cs', 'src\Engine.cs', 'src\Codex.cs', 'src\Controller.cs','src\Review.cs','src\Recovery.cs','src\Original.cs')
Invoke-Compilation (@('/target:exe',"/out:$release\CodexBridge.exe",'src\Bridge.cs') + $core)
$ui = @('/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Xaml.dll',
    "/r:$fx\WPF\WindowsBase.dll", "/r:$fx\WPF\PresentationCore.dll", "/r:$fx\WPF\PresentationFramework.dll",
    '/resource:src\Main.xaml,main.xaml','/win32manifest:src\app.manifest','/win32icon:build\AutoPilot.ico', 'src\Dashboard.cs','src\ControlPanel.cs','src\LanguagePanel.cs')
Invoke-Compilation (@('/target:winexe', "/out:$release\$panel",'src\Program.cs') + $core + $ui)
# The optional Codex plugin is a declarative local marketplace in the ZIP.

# Check compiler output before tests and ensure packaging uses the same files.
$products = @("$panel",'CodexBridge.exe')
$compiled = @{}
foreach ($name in $products) {
    $file = Join-Path $release $name
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Compiler output missing: $file" }
    $compiled[$name] = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
    Write-Verbose "Compiled $name $($compiled[$name])"
}

if ($Test) {
    Invoke-Compilation @('/target:exe','/out:build\codex.exe','/r:System.Web.Extensions.dll','tests\FakeCli.cs')
    Invoke-Compilation (@('/target:exe','/out:build\Tests.exe','tests\Tests.cs','tests\Features.cs','tests\Languages.cs') + $core + $ui)
    & .\build\Tests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Test error.' }
    & .\tests\Bridge.ps1 -Bridge (Join-Path $release 'CodexBridge.exe')
}
if ($Smoke) {
    Invoke-Compilation @('/target:exe','/out:build\ReleaseSmoke.exe','/r:System.Xaml.dll',
        "/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll",
        'tests\ReleaseSmoke.cs')
    & .\build\ReleaseSmoke.exe (Join-Path $release "$panel")
    if ($LASTEXITCODE -ne 0) { throw 'GUI smoke test error.' }
}
foreach ($name in $products) {
    $file = Join-Path $release $name
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "File missing after build: $file" }
    if ($compiled[$name] -ne (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash) {
        throw "File changed after build: $file"
    }
}
& .\pack.ps1 -Package:$Package
Get-Content -LiteralPath (Join-Path $release 'SHA256SUMS.txt') -Encoding UTF8
