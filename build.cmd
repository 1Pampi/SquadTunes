@echo off
setlocal
cd /d "%~dp0"
if not exist build mkdir build
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /target:winexe /platform:x64 /codepage:65001 /win32manifest:src\app.manifest /win32icon:src\app.ico /resource:src\app.ico,app.ico /resource:src\live.ico,live.ico /resource:src\remote.html,remote.html /lib:"%WINDIR%\System32\WinMetadata" @src\refs.rsp /out:build\SquadTunes.exe src\*.cs || exit /b 1
echo Done: build\SquadTunes.exe
