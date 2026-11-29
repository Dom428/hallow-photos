# Hallow Photos uninstaller (run from Windows Settings > Apps, or directly). Your photo library (Pictures\Hallow Photos, or the folder you
# picked) and your NAS copy are NEVER touched - only the app, its shortcuts and its own settings / index / thumbnails go.
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Hallow Photos'
Add-Type -AssemblyName System.Windows.Forms
if ([System.Windows.Forms.MessageBox]::Show("Uninstall Hallow Photos?`n`nYour photos and videos stay where they are (your library folder and your NAS). Phones stop backing up until it's installed again.", 'Uninstall Hallow Photos', 'YesNo', 'Question') -ne 'Yes') { return }
Get-Process HallowPhotos -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$dest*" } | Stop-Process -Force
Start-Sleep -Milliseconds 600
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'HallowPhotos' -ErrorAction SilentlyContinue
foreach ($dir in [Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop')) { Remove-Item (Join-Path $dir 'Hallow Photos.lnk') -ErrorAction SilentlyContinue }
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\HallowPhotos' -Recurse -ErrorAction SilentlyContinue
# the app's own data only: settings, the index and thumbnails (receive.json goes too, so Hallow Remote stops taking photos)
Remove-Item (Join-Path $env:APPDATA 'HallowPhotos') -Recurse -Force -ErrorAction SilentlyContinue
Start-Process cmd.exe -ArgumentList "/c timeout /t 2 /nobreak >nul & rmdir /s /q `"$dest`"" -WindowStyle Hidden
[System.Windows.Forms.MessageBox]::Show('Hallow Photos is uninstalled. Your photos are still in your library folder.', 'Hallow Photos') | Out-Null
