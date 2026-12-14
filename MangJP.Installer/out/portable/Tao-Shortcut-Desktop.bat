@echo off
powershell -NoProfile -ExecutionPolicy Bypass -Command "$s=(New-Object -COM WScript.Shell).CreateShortcut([Environment]::GetFolderPath('Desktop')+'\MangJP.lnk');$s.TargetPath='%~dp0MangJP.exe';$s.WorkingDirectory='%~dp0';$s.IconLocation='%~dp0MangJP.exe,0';$s.Save()"
echo Da tao shortcut MangJP ngoai Desktop!
pause
