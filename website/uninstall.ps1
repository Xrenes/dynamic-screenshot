# QShot uninstaller for Windows. Paste one of these:
#   Run box (Win+R):   powershell -c "irm https://<this site>/uninstall.ps1|iex"
#   PowerShell:        irm https://<this site>/uninstall.ps1 | iex
#
# Closes QShot and removes it with Windows Installer, for your user. Removing it gives the PrtSc key back to the
# Windows Snipping Tool and stops it starting with Windows. Your saved screenshots are not touched.
# (Versions before 1.2.0 are called "Dynamic Screenshot" in Windows' list of apps; both are found.)

& {
    $ErrorActionPreference = 'Stop'
    $fromRunBox = [Environment]::CommandLine -match 'uninstall\.ps1'   # started as powershell -c "...": its window closes at the end
    function Step([string]$text) { Write-Host ('{0,-37}' -f $text) -NoNewline -ForegroundColor DarkGray }
    function Ok([string]$text = 'done') { Write-Host $text -ForegroundColor Green }

    try {
        $entries = @(Get-ChildItem 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall' -ErrorAction SilentlyContinue |
            ForEach-Object { Get-ItemProperty $_.PSPath } |
            Where-Object { $_.DisplayName -in 'QShot', 'Dynamic Screenshot' -and $_.PSChildName -match '^\{[0-9A-Fa-f-]{36}\}$' })
        if ($entries.Count -eq 0) {
            Write-Host 'QShot is not installed for this user. Nothing to remove.' -ForegroundColor Yellow
            return
        }

        Step 'Closing QShot...'
        Get-Process DynamicScreenshot -ErrorAction SilentlyContinue |
            Where-Object { $_.Path -like "$env:LOCALAPPDATA\Programs\QShot\*" -or $_.Path -like "$env:LOCALAPPDATA\Programs\Dynamic Screenshot\*" } |
            Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 600
        Ok

        Step 'Removing it...'
        $log = Join-Path $env:TEMP 'QShot-uninstall.log'
        foreach ($entry in $entries) {
            $process = Start-Process msiexec.exe -ArgumentList @('/x', $entry.PSChildName, '/qn', '/norestart', '/l*', "`"$log`"") -Wait -PassThru
            if ($process.ExitCode -notin 0, 3010, 1605) {
                throw "Windows Installer stopped with code $($process.ExitCode). Details: $log"
            }
        }
        Ok

        Write-Host "$([char]0x2713) QShot is removed." -ForegroundColor Green
        Write-Host '  PrtSc opens the Windows Snipping Tool again.' -ForegroundColor White
    }
    catch {
        Write-Host ''
        Write-Host "$([char]0x2717) $($_.Exception.Message)" -ForegroundColor Red
        Write-Host '  You can also remove it in Settings > Apps > Installed apps > QShot > Uninstall.' -ForegroundColor DarkGray
    }
    finally {
        if ($fromRunBox) {
            Write-Host ''
            Write-Host 'Press any key to close this window.' -ForegroundColor DarkGray
            try { [void]$Host.UI.RawUI.ReadKey('NoEcho,IncludeKeyDown') } catch { try { [void](Read-Host) } catch { } }
        }
    }
}
