@echo off
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /out:"%~dp0DropReminder.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll "%~dp0src\DropReminder.cs"
if errorlevel 1 (echo Build failed.) else (echo Built DropReminder.exe)
if "%1"=="" pause
