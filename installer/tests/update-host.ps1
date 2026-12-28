<#
    A small update address for update-smoke.ps1 (pwsh, its own process): serves the files of -Root at
    http://localhost:<Port>/updates/<name>, with ranges. While <Root>\cut.txt holds "<bytes> <times>", a setup's download
    is cut after that many bytes, that many times. Every request goes to -LogFile. Ends when <Root>\stop exists.
#>
param([string]$Root, [int]$Port, [string]$LogFile)

$ErrorActionPreference = 'Stop'
$listener = [System.Net.HttpListener]::new()
$listener.Prefixes.Add("http://localhost:$Port/")
$listener.Start()
$next = $listener.GetContextAsync()
$buffer = [byte[]]::new(1MB)
while (-not (Test-Path (Join-Path $Root 'stop'))) {
    if (-not $next.Wait(500)) { continue }
    $context = $next.Result
    $next = $listener.GetContextAsync()
    $response = $context.Response
    $name = [System.IO.Path]::GetFileName($context.Request.Url.AbsolutePath)
    $range = $context.Request.Headers['Range']
    Add-Content -LiteralPath $LogFile -Value "$name $range" -Encoding ascii
    $file = Join-Path $Root $name
    try {
        if (-not (Test-Path -LiteralPath $file -PathType Leaf)) {
            $response.StatusCode = 404
            $response.Close()
            continue
        }
        $stream = [System.IO.File]::OpenRead($file)
        try {
            $from = 0L
            if ($range -match '^bytes=(\d+)-$') {
                $from = [long]$Matches[1]
                $response.StatusCode = 206
                $response.Headers['Content-Range'] = "bytes $from-$($stream.Length - 1)/$($stream.Length)"
            }
            $response.ContentLength64 = $stream.Length - $from
            $left = $stream.Length - $from
            $cut = $false
            $cutFile = Join-Path $Root 'cut.txt'
            if ($name -like '*.exe' -and (Test-Path $cutFile)) {
                $bytes, $times = (Get-Content -Raw $cutFile).Trim().Split(' ')
                $left = [Math]::Min($left, [long]$bytes)
                $cut = $true
                if ([int]$times -le 1) { Remove-Item $cutFile } else { Set-Content $cutFile "$bytes $([int]$times - 1)" }
            }
            [void]$stream.Seek($from, 'Begin')
            while ($left -gt 0) {
                $read = $stream.Read($buffer, 0, [int][Math]::Min($left, $buffer.Length))
                if ($read -le 0) { break }
                $response.OutputStream.Write($buffer, 0, $read)
                $left -= $read
            }
            if ($cut) { $response.OutputStream.Flush(); Start-Sleep -Seconds 2; $response.Abort() } else { $response.Close() }
        } finally {
            $stream.Dispose()
        }
    } catch {
        Add-Content -LiteralPath $LogFile -Value "PROBLEM $name $($_.Exception.Message)" -Encoding ascii
        try { $response.Abort() } catch { }
    }
}
$listener.Stop()
