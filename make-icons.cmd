@echo off
setlocal
cd /d "%~dp0"
if not exist build mkdir build
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /out:build\make-icons.exe tools\MakeIcons.cs || exit /b 1
build\make-icons.exe
