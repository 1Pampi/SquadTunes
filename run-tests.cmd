@echo off
rem Builds and runs every test. The device tests run side by side. "run-tests.cmd cable" also needs VB-CABLE.
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set ENGINE=src\Interop.cs src\Dsp.cs src\Programs.cs src\DefaultDevice.cs src\DeviceGuard.cs src\Settings.cs src\AppRoute.cs src\Routes.cs src\Games.cs src\MicLink.cs src\Clips.cs src\Engine.cs
if not exist build mkdir build
"%CSC%" /nologo /platform:x64 /out:build\probe.exe src\Interop.cs tests\Probe.cs || exit /b 1
"%CSC%" /nologo /platform:x64 /codepage:65001 /out:build\tests.exe src\Dsp.cs src\Settings.cs src\Shortcuts.cs src\DeviceGuard.cs src\Games.cs tests\Tests.cs || exit /b 1
"%CSC%" /nologo /platform:x64 /codepage:65001 /out:build\chain.exe %ENGINE% tests\ChainTest.cs || exit /b 1
"%CSC%" /nologo /platform:x64 /codepage:65001 /out:build\route.exe %ENGINE% tests\RouteTest.cs || exit /b 1
"%CSC%" /nologo /platform:x64 /codepage:65001 /out:build\move.exe %ENGINE% tests\MoveTest.cs || exit /b 1
"%CSC%" /nologo /platform:x64 /codepage:65001 /out:build\mictest.exe %ENGINE% tests\MicTest.cs || exit /b 1
for %%n in (levels recovery pair pair2 mic) do copy /y build\probe.exe build\tone-%%n.exe >nul
"%CSC%" /nologo /platform:x64 /codepage:65001 /out:build\remote.exe src\Remote.cs src\Qr.cs tests\RemoteTest.cs || exit /b 1
"%CSC%" /nologo /platform:x64 /codepage:65001 /r:System.Drawing.dll /out:build\cliptest.exe src\Dsp.cs src\Clips.cs src\MediaFile.cs tests\ClipTest.cs || exit /b 1
"%CSC%" /nologo /platform:x64 /out:build\update.exe src\Updater.cs tests\UpdateTest.cs || exit /b 1
"%CSC%" /nologo /out:build\setup-test.exe src\MicSetup.cs tests\SetupTest.cs || exit /b 1
build\tests.exe || exit /b 1
build\setup-test.exe || exit /b 1
build\update.exe || exit /b 1
build\cliptest.exe tests\clip.mp4 || exit /b 1
build\remote.exe || exit /b 1
set FAILED=0
del build\levels.code build\pair.code build\route.code build\move.code 2>nul
start "" /b cmd /v:on /c "build\chain.exe levels > build\levels.log & echo !errorlevel!> build\levels.code"
start "" /b cmd /v:on /c "build\chain.exe pair > build\pair.log & echo !errorlevel!> build\pair.code"
if "%1"=="cable" (start "" /b cmd /v:on /c "build\route.exe > build\route.log & echo !errorlevel!> build\route.code") else (>build\route.code echo 0& echo SKIP per-program microphone, needs VB-CABLE> build\route.log)
if "%1"=="cable" (start "" /b cmd /v:on /c "build\move.exe > build\move.log & echo !errorlevel!> build\move.code") else (>build\move.code echo 0& echo SKIP moving an open program, needs VB-CABLE> build\move.log)
build\chain.exe recovery || set FAILED=1
build\mictest.exe || set FAILED=1
:wait
for %%n in (levels pair route move) do if not exist build\%%n.code (ping -n 2 127.0.0.1 >nul & goto wait)
for %%n in (levels pair route move) do (type build\%%n.log & findstr /x "0" build\%%n.code >nul || set FAILED=1)
exit /b %FAILED%
