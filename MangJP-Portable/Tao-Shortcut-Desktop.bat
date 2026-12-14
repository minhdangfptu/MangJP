@echo off
powershell -NoProfile -ExecutionPolicy Bypass -Command "=(New-Object -COM WScript.Shell).CreateShortcut([Environment]::GetFolderPath('Desktop')+'\MangJP.lnk');.TargetPath='%~dp0MangJP.exe';.WorkingDirectory='%~dp0';.IconLocation='%~dp0MangJP.exe,0';.Save()"
echo Da tao shortcut MangJP ngoai Desktop!
pause
