# Startet jede übergebene Exe, prüft, ob sie nach einigen Sekunden noch läuft, und beendet sie wieder.
# Bei einem Absturz landen Exit-Code, Windows-Ereignisprotokoll und App-Protokoll als Fehler-Annotation im Lauf.
param(
    [Parameter(Mandatory)] [string[]] $Exe,
    [int] $Seconds = 15
)

function Format-Annotation([string] $text) {
    if ($text.Length -gt 6000) { $text = $text.Substring(0, 6000) + ' …' }
    return $text.Replace('%', '%25').Replace("`r", '%0D').Replace("`n", '%0A')
}

$logFile = Join-Path $env:APPDATA 'SidebarDiagnostics\log.txt'
$failed = @()

foreach ($path in $Exe) {
    $name = Split-Path $path -Leaf
    if (Test-Path $logFile) { Remove-Item $logFile }
    $started = Get-Date

    $app = Start-Process -FilePath $path -PassThru
    $null = $app.Handle  # damit der Exit-Code später lesbar ist
    Start-Sleep -Seconds $Seconds

    if ($app.HasExited) {
        $details = @("$name ist beendet (Exit-Code $($app.ExitCode)).")
        $details += Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $started } -ErrorAction SilentlyContinue |
            Where-Object { $_.ProviderName -in '.NET Runtime', 'Application Error', 'Windows Error Reporting' } |
            Select-Object -First 3 |
            ForEach-Object { "[$($_.ProviderName)] $($_.Message)" }
        if (Test-Path $logFile) { $details += "log.txt:`n" + (Get-Content $logFile -Raw) }

        $text = $details -join "`n`n"
        Write-Host $text
        Write-Host "::error title=Smoke test $name::$(Format-Annotation $text)"
        $failed += $name
    }
    else {
        if (Test-Path $logFile) { Write-Host "::warning title=log.txt von $name::$(Format-Annotation (Get-Content $logFile -Raw))" }
        Stop-Process -Id $app.Id -Force
        $app.WaitForExit(5000) | Out-Null
        Write-Host "$name läuft."
    }
}

if ($failed.Count -gt 0) { exit 1 }
exit 0
