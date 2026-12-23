@echo off
rem Builds and runs every test. The device tests run side by side.
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist build mkdir build
"%CSC%" /nologo /platform:x64 /out:build\probe.exe src\Interop.cs tests\Probe.cs || exit /b 1
"%CSC%" /nologo /platform:x64 /out:build\tests.exe src\Dsp.cs src\Settings.cs src\DeviceGuard.cs tests\Tests.cs || exit /b 1
"%CSC%" /nologo /platform:x64 /out:build\chain.exe src\Interop.cs src\Dsp.cs src\Programs.cs src\DefaultDevice.cs src\DeviceGuard.cs src\Engine.cs tests\ChainTest.cs || exit /b 1
copy /y build\probe.exe build\tone-levels.exe >nul
copy /y build\probe.exe build\tone-recovery.exe >nul
build\tests.exe || exit /b 1
set FAILED=0
del build\levels.code 2>nul
start "" /b cmd /v:on /c "build\chain.exe levels > build\levels.log & echo !errorlevel!> build\levels.code"
build\chain.exe recovery || set FAILED=1
:wait
if not exist build\levels.code (ping -n 2 127.0.0.1 >nul & goto wait)
type build\levels.log
findstr /x "0" build\levels.code >nul || set FAILED=1
exit /b %FAILED%
