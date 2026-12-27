param([switch]$Package)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = $PSScriptRoot
$manifest = Get-Content -LiteralPath (Join-Path $root 'plugin\manifest.json') -Encoding UTF8 -Raw | ConvertFrom-Json
$plugin = Get-Content -LiteralPath (Join-Path $root 'plugin\codex-compat.json') -Encoding UTF8 -Raw | ConvertFrom-Json
$product = $manifest.display_name
$version = $manifest.version
if ($version -ne $plugin.version -or $product -ne $plugin.interface.displayName -or $manifest.name -ne $plugin.name) {
    throw 'Inconsistent plugin metadata.'
}
$release = Join-Path $root "release\$version"
$executables = @("$product.exe",'CodexBridge.exe',"$product-一键安装.exe")
foreach ($file in $executables) {
    $item = Get-Item -LiteralPath (Join-Path $release $file)
    if ($item.VersionInfo.FileVersion -ne ($version + '.0') -or $item.VersionInfo.ProductName -ne $product) { throw "Unexpected product name or version for $file" }
}

function Write-PilotArchive([string]$Target, [System.Collections.IDictionary]$Entries) {
    $archive = [System.IO.Compression.ZipArchive]::new([IO.File]::Create($Target),[System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach($name in $Entries.Keys) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$Entries[$name],$name) | Out-Null
        }
    } finally { $archive.Dispose() }
}

$bundle = "$product-$version.mcpb"
$binaryFiles = $executables + @($bundle)
Write-PilotArchive (Join-Path $release $bundle) ([ordered]@{
    'manifest.json' = Join-Path $root 'plugin\manifest.json'
    'LICENSE' = Join-Path $root 'LICENSE'
    'NOTICE.md' = Join-Path $root 'NOTICE.md'
    'server/CodexBridge.exe' = Join-Path $release 'CodexBridge.exe'
    "server/$product.exe" = Join-Path $release "$product.exe"
})
$docs = @('先看这里.txt','Agent 接入.txt','Quick Start.txt') | ForEach-Object {
    Get-Item -LiteralPath (Join-Path $root "docs\$_")
}
foreach ($doc in $docs) {
    $body = [IO.File]::ReadAllText($doc.FullName,[Text.Encoding]::UTF8) -replace "\r?\n","`r`n"
    [IO.File]::WriteAllText((Join-Path $release $doc.Name),$body,[Text.UTF8Encoding]::new($true))
}
$notices = @('LICENSE','NOTICE.md')
foreach ($name in $notices) {
    Copy-Item -LiteralPath (Join-Path $root $name) -Destination (Join-Path $release $name) -Force
}
$hashes = foreach ($file in $binaryFiles) {
    $record = Get-FileHash -LiteralPath (Join-Path $release $file) -Algorithm SHA256
    $record.Hash.ToLowerInvariant() + '  ' + $file
}
[IO.File]::WriteAllLines((Join-Path $release 'SHA256SUMS.txt'), [string[]]$hashes, [Text.UTF8Encoding]::new($false))

if ($Package) {
    $windows = [ordered]@{}
    foreach ($name in ($binaryFiles + @('SHA256SUMS.txt') + $docs.Name + $notices)) {
        $windows[$name] = Join-Path $release $name
    }
    $source = [ordered]@{}
    foreach ($name in @('LICENSE','NOTICE.md','README.md','README.en.md','README.zh-TW.md','CONTRIBUTING.md','docs/Languages.md','.gitattributes','.gitignore',
                       'docs/images/dashboard.png','docs/images/queue.png','docs/images/speed.png','docs/images/en-home.png','docs/images/en-queue.png','docs/images/en-stats.png','docs/images/zh-TW-home.png','docs/images/zh-TW-queue.png','docs/images/zh-TW-stats.png','build.ps1','pack.ps1','plugin/manifest.json','plugin/codex-compat.json','plugin/marketplace.json')) {
        $source[$name] = Join-Path $root $name
    }
    foreach ($doc in $docs) { $source["docs/$($doc.Name)"] = $doc.FullName }
    $source['locales/index.json'] = Join-Path $root 'locales/index.json'
    $locales = Get-Content -Raw -LiteralPath $source['locales/index.json'] -Encoding UTF8 | ConvertFrom-Json
    foreach ($entry in $locales) {
        $locale = $entry[0]
        if ($locale -cnotmatch '^[a-z]{2,3}(-[A-Z]{2}|-419)?$') { throw "Invalid locale $locale" }
        $source["locales/$locale.json"] = Join-Path $root "locales/$locale.json"
    }
    foreach ($name in @('src','tests')) {
        foreach ($file in (Get-ChildItem -LiteralPath (Join-Path $root $name) -File | Sort-Object Name)) {
            if ($file.Extension -in @('.cs','.ps1','.py','.xaml','.manifest')) {
                $source["$name/$($file.Name)"] = $file.FullName
            }
        }
    }
    Write-PilotArchive (Join-Path $root "$product-$version-Windows.zip") $windows
    Write-PilotArchive (Join-Path $root "$product-$version-源码.zip") $source
}
