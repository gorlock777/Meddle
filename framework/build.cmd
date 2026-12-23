@echo off
REM Builds Meddle.exe (.NET Framework 4.8, in-box on Windows 10/11 - no runtime install)
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
"%CSC%" /target:winexe /platform:x64 /optimize+ /out:Meddle.exe ^
  /win32manifest:app.manifest /win32icon:Meddle.ico ^
  /resource:Assets\logo.png,logo.png ^
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll ^
  Program48.cs Core.cs
if exist Meddle.exe copy /Y Meddle.exe ..\Meddle.exe >nul
