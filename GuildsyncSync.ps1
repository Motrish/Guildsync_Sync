# Windows PowerShell 5.1 / PowerShell 7
param(
    [Parameter(Mandatory=$true)][string]$WowPath,
    [Parameter(Mandatory=$true)][uri]$Server,
    [switch]$Once,
    [int]$IntervalSeconds=10
)
$ErrorActionPreference='Stop'
if ($Server.Scheme -ne 'https' -and $Server.Host -notin @('localhost','127.0.0.1')) { throw 'Use HTTPS for remote servers.' }
if (-not $env:GUILDSYNC_TOKEN) { throw 'Set GUILDSYNC_TOKEN before starting.' }
if ($IntervalSeconds -lt 2) { throw 'IntervalSeconds must be at least 2.' }
$endpoint=$Server.AbsoluteUri.TrimEnd('/') + '/api/v1/sync/calendar'
$hashes=@{}
function Read-Payload([string]$path) {
    $raw=[IO.File]::ReadAllText($path,[Text.Encoding]::UTF8)
    # Decode only a Lua quoted string; never execute Lua.
    $m=[regex]::Match($raw,'\["payload"\]\s*=\s*"((?:\\.|[^"\\])*)"')
    if (-not $m.Success) { throw 'Guildsync payload missing' }
    $s=$m.Groups[1].Value
    $b=New-Object Text.StringBuilder
    for ($i=0;$i -lt $s.Length;$i++) {
        $c=$s[$i]
        if ($c -ne [char]92) { [void]$b.Append($c); continue }
        $i++
        if ($i -ge $s.Length) { throw 'Invalid Lua escape' }
        $c=$s[$i]
        switch ($c) {
            'n' { [void]$b.Append([char]10) }
            'r' { [void]$b.Append([char]13) }
            't' { [void]$b.Append([char]9) }
            '"' { [void]$b.Append([char]34) }
            '\' { [void]$b.Append([char]92) }
            default {
                if ($c -notmatch '[0-9]') { throw 'Unsupported Lua escape' }
                $digits=[string]$c
                while ($digits.Length -lt 3 -and $i+1 -lt $s.Length -and $s[$i+1] -match '[0-9]') { $i++; $digits += $s[$i] }
                [void]$b.Append([char][int]$digits)
            }
        }
    }
    $payload=$b.ToString()
    $obj=$payload | ConvertFrom-Json
    if ($obj.schemaVersion -ne 1 -or -not $obj.guild -or -not $obj.realm) { throw 'Invalid snapshot' }
    return $payload
}
do {
    $failed=$false
    $files=@(Get-ChildItem -LiteralPath $WowPath -Filter Guildsync.lua -Recurse -File | Where-Object { $_.Directory.Name -eq 'SavedVariables' })
    if ($files.Count -eq 0) { Write-Warning 'No SavedVariables found. Run /gs sync in WoW.'; $failed=$true }
    foreach ($file in $files) {
        try {
            $payload=Read-Payload $file.FullName
            $sha=[Security.Cryptography.SHA256]::Create()
            try { $hash=[Convert]::ToBase64String($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($payload))) } finally { $sha.Dispose() }
            if ($hashes[$file.FullName] -eq $hash) { continue }
            Invoke-RestMethod -Uri $endpoint -Method Post -Headers @{Authorization="Bearer $env:GUILDSYNC_TOKEN"} -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($payload)) -TimeoutSec 30 | Out-Null
            $hashes[$file.FullName]=$hash
            Write-Host "[$(Get-Date -Format s)] Uploaded $($file.FullName)" -ForegroundColor Green
        } catch { $failed=$true; Write-Warning $_.Exception.Message }
    }
    if ($Once) { if ($failed) { exit 1 }; exit 0 }
    Start-Sleep -Seconds $IntervalSeconds
} while ($true)
