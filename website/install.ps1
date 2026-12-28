# QShot installer for Windows. Paste one of these:
#   Run box (Win+R):   powershell -c "irm https://<this site>/install.ps1|iex"
#   PowerShell:        irm https://<this site>/install.ps1 | iex
#
# What it does, and nothing else:
#   1. asks GitHub for the newest QShot release (github.com/Xrenes/qshot),
#   2. downloads its installer (.msi) to your temp folder, with a live progress bar,
#   3. checks the file's SHA-256 fingerprint against the one GitHub publishes for it, and stops if they differ,
#   4. installs it for your Windows user only (no admin rights), which also starts QShot in the notification area,
#   5. deletes the downloaded file.
# QShot then takes over the PrtSc key and starts with Windows. Both can be turned off in its Settings.
# This file is plain ASCII on purpose: Windows PowerShell reads a downloaded script as ANSI text.

& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'   # Windows PowerShell's own progress bar is slow; this script draws its own
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    try { [Net.WebRequest]::DefaultWebProxy.Credentials = [Net.CredentialCache]::DefaultNetworkCredentials } catch { }

    $repo = 'Xrenes/qshot'
    $fromRunBox = [Environment]::CommandLine -match 'install\.ps1'   # started as powershell -c "...": its window closes at the end
    $live = $Host.Name -in 'ConsoleHost', 'Visual Studio Code Host'    # this window can redraw a line in place
    $drawn = @{ Columns = 0 }   # how wide the download line was last time

    function Step([string]$text) { Write-Host ('{0,-37}' -f $text) -NoNewline -ForegroundColor DarkGray }
    function Ok([string]$text = 'done') { Write-Host $text -ForegroundColor Green }
    function Fail([string]$text) { Write-Host ''; Write-Host "$([char]0x2717) $text" -ForegroundColor Red }
    function MB([double]$bytes) { '{0:0.0}' -f ($bytes / 1MB) }
    function Duration([double]$seconds) {
        if ($seconds -lt 60) { return '{0:0} s' -f [Math]::Max(1, [Math]::Ceiling($seconds)) }
        '{0}:{1:00} min' -f [Math]::Floor($seconds / 60), [Math]::Floor($seconds % 60)
    }

    # Draws the download line again in place:   Downloading...   ##########----------  42%  8 s left
    function Show-Bar([string]$label, [double]$fraction, [string]$text, [ConsoleColor]$color = 'White') {
        $width = 120
        try { $width = [Console]::WindowWidth } catch { }
        $lead = 37
        $cells = [Math]::Min(30, $width - 2 - $lead - 1 - $text.Length)
        if ($cells -lt 10) {
            $lead = $label.Length + 1   # a narrow window: drop the column padding before dropping the bar
            $cells = [Math]::Max(10, [Math]::Min(30, $width - 2 - $lead - 1 - $text.Length))
        }

        $filled = [int][Math]::Floor([Math]::Min(1.0, [Math]::Max(0.0, $fraction)) * $cells)
        Write-Host ("`r" + (('{0,-' + $lead + '}') -f $label)) -NoNewline -ForegroundColor DarkGray
        Write-Host (([string][char]0x2588) * $filled) -NoNewline -ForegroundColor Red
        Write-Host (([string][char]0x2591) * ($cells - $filled)) -NoNewline -ForegroundColor DarkGray
        Write-Host " $text" -NoNewline -ForegroundColor $color
        $length = $lead + $cells + 1 + $text.Length
        if ($drawn.Columns -gt $length) { Write-Host (' ' * ($drawn.Columns - $length)) -NoNewline }   # wipe what a longer line left
        $drawn.Columns = $length
    }

    # Streams the file to disk, reporting percent, size, speed (over the last 3 seconds) and time left.
    function Save-Download([string]$url, [string]$path, [long]$size) {
        $request = [Net.HttpWebRequest]::Create($url)
        $request.UserAgent = 'QShot-installer'
        $request.Timeout = 30000
        $request.ReadWriteTimeout = 60000   # a stalled connection fails after a minute instead of hanging
        $response = $request.GetResponse()
        $source = $null
        $target = $null
        try {
            if ($response.ContentLength -gt 0) { $size = $response.ContentLength }
            $source = $response.GetResponseStream()
            $target = [IO.File]::Create($path)
            $buffer = New-Object byte[] (256KB)
            $done = [long]0
            $clock = [Diagnostics.Stopwatch]::StartNew()
            $recent = New-Object 'System.Collections.Generic.Queue[long[]]'
            $recent.Enqueue([long[]]@(0, 0))
            $nextDraw = 0
            while (($read = $source.Read($buffer, 0, $buffer.Length)) -gt 0) {
                $target.Write($buffer, 0, $read)
                $done += $read
                $now = $clock.ElapsedMilliseconds
                if ($live -and $now -ge $nextDraw) {
                    $nextDraw = $now + 150
                    $recent.Enqueue([long[]]@($now, $done))
                    while ($recent.Count -gt 2 -and $now - $recent.Peek()[0] -gt 3000) { [void]$recent.Dequeue() }
                    $oldest = $recent.Peek()
                    $rate = 0.0
                    if ($now - $oldest[0] -ge 300) { $rate = ($done - $oldest[1]) * 1000.0 / ($now - $oldest[0]) }
                    $fraction = 0.0
                    if ($size -gt 0) { $fraction = $done / [double]$size }
                    $text = '{0,4}' -f ('{0}%' -f [Math]::Floor($fraction * 100))
                    if ($rate -gt 0) {
                        if ($size -gt $done) { $text += '  {0} left' -f (Duration (($size - $done) / $rate)) }
                    }
                    Show-Bar 'Downloading...' $fraction $text
                }
            }

            $clock.Stop()
            if ($size -gt 0 -and $done -ne $size) { throw "The download stopped early ($(MB $done) of $(MB $size) MB). Please try again." }
            return [pscustomobject]@{ Bytes = $done; Seconds = [Math]::Max(0.001, $clock.Elapsed.TotalSeconds) }
        }
        finally {
            if ($target) { $target.Dispose() }
            if ($source) { $source.Dispose() }
            $response.Dispose()
        }
    }

    if ([Environment]::OSVersion.Platform -ne 'Win32NT' -or -not [Environment]::Is64BitOperatingSystem) {
        Fail 'QShot needs 64-bit Windows 10 or 11.'
        return
    }

    $file = $null
    try {
        Step 'Finding the latest QShot...'
        $release = Invoke-RestMethod "https://api.github.com/repos/$repo/releases/latest" -Headers @{ 'User-Agent' = 'QShot-installer'; Accept = 'application/vnd.github+json' }
        $asset = @($release.assets | Where-Object { $_.name -like '*.msi' })[0]
        if (-not $asset) { throw 'The newest release has no installer file.' }
        Ok ($release.tag_name -replace '^v', '')

        # Already here? The same or a newer version needs nothing; a copy installed for all users (with admin rights)
        # can't be replaced from here, so say how to remove it instead of failing in Windows Installer.
        $latest = [version](($release.tag_name -replace '^v', '') -replace '[^0-9.].*$', '')
        $installed = @('HKCU:', 'HKLM:') | ForEach-Object {
            Get-ChildItem "$_\Software\Microsoft\Windows\CurrentVersion\Uninstall" -ErrorAction SilentlyContinue |
                ForEach-Object { Get-ItemProperty $_.PSPath } |
                Where-Object { $_.DisplayName -in 'QShot', 'Dynamic Screenshot' -and $_.DisplayVersion } |
                ForEach-Object { [pscustomobject]@{ Version = [version]$_.DisplayVersion; AllUsers = $_.PSPath -like '*HKEY_LOCAL_MACHINE*' } }
        } | Sort-Object Version -Descending | Select-Object -First 1
        if ($installed -and $installed.Version -ge $latest) {
            Write-Host ''
            Write-Host "$([char]0x2713) QShot $($installed.Version.ToString(3)) is already installed. Nothing to do." -ForegroundColor Green
            Write-Host '  Press PrtSc to take a screenshot.' -ForegroundColor White
            return
        }
        if ($installed -and $installed.AllUsers) {
            Write-Host ''
            Write-Host "! QShot $($installed.Version.ToString(3)) is already on this PC, installed for all users." -ForegroundColor Yellow
            Write-Host '  To get the new version, remove it in Settings > Apps > Installed apps, then run this again.' -ForegroundColor White
            return
        }

        $expected = if ($asset.digest -match '^sha256:([0-9a-fA-F]{64})$') { $Matches[1].ToLowerInvariant() } else { $null }
        if (-not $expected) { throw 'GitHub did not publish a fingerprint for this installer, so it cannot be checked.' }

        $file = Join-Path $env:TEMP ('QShot-setup-{0}.msi' -f [guid]::NewGuid().ToString('N'))
        Step 'Downloading...'
        if ($live) { try { [Console]::CursorVisible = $false } catch { } }
        try { $download = Save-Download $asset.browser_download_url $file ([long]$asset.size) }
        finally { if ($live) { try { [Console]::CursorVisible = $true } catch { } } }
        $summary = 'in {0}' -f (Duration $download.Seconds)
        if ($live) {
            Show-Bar 'Downloading...' 1 ('100%  ' + $summary) Green
            Write-Host ''
        }
        else { Ok $summary }

        Step 'Checking the file is genuine...'
        $actual = (Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -ne $expected) { throw "The download doesn't match GitHub's fingerprint (got $actual). Nothing was installed." }
        Ok 'ok, it matches GitHub'

        Step 'Installing for you (no admin)...'
        $log = Join-Path $env:TEMP 'QShot-install.log'
        $process = Start-Process msiexec.exe -ArgumentList @('/i', "`"$file`"", '/qn', '/norestart', '/l*', "`"$log`"") -PassThru
        $null = $process.Handle   # keeps the exit code readable after it ends
        $turn = 0
        while (-not $process.HasExited) {
            if ($live) {
                $back = if ($turn -gt 0) { "`b" } else { '' }   # a spinner where "done" will go
                Write-Host ($back + '|/-\'[$turn % 4]) -NoNewline -ForegroundColor Red
                $turn++
            }
            Start-Sleep -Milliseconds 120
        }
        $process.WaitForExit()
        if ($turn -gt 0) { Write-Host "`b" -NoNewline }   # "done" covers the spinner
        if ($process.ExitCode -notin 0, 3010) { throw "Windows Installer stopped with code $($process.ExitCode). Details: $log" }
        Ok

        Write-Host ''
        Write-Host "$([char]0x2713) QShot is installed and running." -ForegroundColor Green
        Write-Host '  Press PrtSc to take a screenshot.' -ForegroundColor White
        Write-Host '  QShot waits by the clock (under ^) and starts with Windows.' -ForegroundColor DarkGray
    }
    catch {
        Fail $_.Exception.Message
        Write-Host '  You can also download the installer from https://github.com/Xrenes/qshot/releases' -ForegroundColor DarkGray
    }
    finally {
        if ($file -and (Test-Path -LiteralPath $file)) { Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue }
        if ($fromRunBox) {
            Write-Host ''
            Write-Host 'Press any key to close this window.' -ForegroundColor DarkGray
            try { [void]$Host.UI.RawUI.ReadKey('NoEcho,IncludeKeyDown') } catch { try { [void](Read-Host) } catch { } }
        }
    }
}
