param([string]$Bridge = (Join-Path $PSScriptRoot '..\release\1.6.0\CodexBridge.exe'))
$ErrorActionPreference = 'Stop'
function Assert-Bridge([bool]$Condition, [string]$Label) {
    if (-not $Condition) { throw "FAILED $Label" }
    Write-Host "OK $Label"
}
$frames=@(
    '{"jsonrpc":"2.0","id":0,"method":"tools/list"}',
    '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-11-25","capabilities":{},"clientInfo":{"name":"offline-test","version":"1"}}}',
    '{"jsonrpc":"2.0","method":"notifications/initialized"}',
    '{"jsonrpc":"2.0","id":2,"method":"tools/list","params":{}}',
    '{"jsonrpc":"2.0","id":"quota","method":"tools/call","params":{"name":"codex_quota","arguments":{}}}',
    '{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"codex_interrupted_tasks"}}',
    '{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"codex_resume","arguments":{}}}',
    '{"jsonrpc":"2.0","id":6,"method":"tools/call","params":{"name":"codex_quota","arguments":{"command":"unexpected"}}}',
    '{"jsonrpc":"2.0","id":7,"method":"turn/start"}',
    '{not-json',
    '{"jsonrpc":"2.0","id":8,"method":"ping"}'
)
$out = @($frames | & $Bridge --mcp --demo)
Assert-Bridge ($LASTEXITCODE -eq 0 -and $out.Count -eq 10) 'stdio lifecycle, clean stdout'
$replies = @($out | ForEach-Object { $_ | ConvertFrom-Json })
Assert-Bridge ($replies[0].error.code -eq -32002) 'handshake required'
Assert-Bridge ($replies[1].result.protocolVersion -eq '2025-11-25') 'protocol negotiation'
$info = $replies[1].result.serverInfo
$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\plugin\manifest.json') -Raw -Encoding utf8 | ConvertFrom-Json
Assert-Bridge ($info.name -eq 'codex-autopilot' -and $info.title -eq $manifest.display_name -and $info.version -eq $manifest.version) 'English display name, stable server id and release version'
Assert-Bridge ($info.title -ceq 'Make Five Hours Great Again') 'English MCP server identity'
$catalog = Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\locales\en.json') -Raw -Encoding UTF8 | ConvertFrom-Json
Assert-Bridge ($replies[2].result.tools.Count -eq 2 -and $replies[2].result.tools[0].annotations.readOnlyHint) 'two read-only tools'
$q=$replies[3].result.content[0].text | ConvertFrom-Json
Assert-Bridge ($replies[3].id -eq 'quota' -and $q.fiveHour.remainingPercent -eq 7 -and $q.weekly.remainingPercent -eq 64) 'typed quota data and string IDs'
$r=$replies[4].result.content[0].text | ConvertFrom-Json
Assert-Bridge ($r.interrupted -eq 1 -and $r.failed -eq 1 -and -not $r.titlesIncluded -and -not $r.tasks[0].title -and -not $r.tasks[0].id) 'private metadata default'
Assert-Bridge ($replies[5].error.code -eq -32602 -and $replies[7].error.code -eq -32601) 'no resume or turn submission'
Assert-Bridge ($replies[6].error.code -eq -32602) 'no command arguments'
Assert-Bridge ($replies[8].error.code -eq -32700 -and $replies[9].id -eq 8) 'invalid JSON recovery'
$named=& $Bridge --demo --tasks --with-titles | ConvertFrom-Json
Assert-Bridge ($named.titlesIncluded -and [bool]$named.tasks[0].title) 'title opt-in only from host'
$basic=& $Bridge --demo --quota | ConvertFrom-Json
Assert-Bridge ($basic.demo -and $basic.plan -eq 'Plus' -and $basic.plusWindowAvailable) 'CLI single JSON output'
Assert-Bridge ($r.usageLimitFailures -eq 1 -and $r.tasks[1].usageLimitExceeded) 'limit reason distinguished from manual interrupt'
$added=@($frames[1],$frames[2],$frames[3],
    '{"jsonrpc":"2.0","id":90,"method":"tools/call","params":{"name":"codex_open_autopilot","arguments":{}}}',
    '{"jsonrpc":"2.0","id":91,"method":"tools/call","params":{"name":"codex_open_autopilot","arguments":{"resume":true}}}')
$plugins=@($added | & $Bridge --mcp --plugin --demo | ForEach-Object {$_ | ConvertFrom-Json})
Assert-Bridge ($plugins[1].result.tools.Count -eq 3 -and $plugins[1].result.tools[2].name -eq 'codex_open_autopilot') 'packaged tool discovery'
$tools=$plugins[1].result.tools
Assert-Bridge ($tools[0].description -ceq $catalog.bridgeQuota -and $tools[1].description -ceq $catalog.bridgeTasks -and $tools[2].description -ceq $catalog.bridgeOpen) 'English tool descriptions, independent of Windows language'
Assert-Bridge ($plugins[2].result.isError -eq $false -and $plugins[3].error.code -eq -32602) 'panel accepts no commands and cannot arm recovery'
