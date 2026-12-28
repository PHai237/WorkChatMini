@echo off
setlocal EnableExtensions
cd /d "%~dp0"
title WorkChat Mini - Tests
set "TARGET="
set "MODE=Full"
set "NOPAUSE=0"
set "CASE="
set "ROUNDS=3"
set "SHUFFLE=0"
:parse
if "%~1"=="" goto :parsed
if /I "%~1"=="--built" goto :opt_built
if /I "%~1"=="--installed" goto :opt_installed
if /I "%~1"=="--nopause" goto :opt_nopause
if /I "%~1"=="--quick" goto :opt_quick
if /I "%~1"=="--full" goto :opt_full
if /I "%~1"=="--benchmark" goto :opt_benchmark
if /I "%~1"=="--release" goto :opt_release
if /I "%~1"=="--capture" goto :opt_capture
if /I "%~1"=="--lifecycle" goto :opt_lifecycle
if /I "%~1"=="--case" goto :opt_case
if /I "%~1"=="--rounds" goto :opt_rounds
if /I "%~1"=="--shuffle" goto :opt_shuffle
echo Unknown option: %~1
echo Options: --quick --full --benchmark --release --capture --lifecycle --built --installed --case "id,id" --rounds N --shuffle SEED --nopause
exit /b 1
:opt_built
set "TARGET=built"
goto :next
:opt_installed
set "TARGET=installed"
goto :next
:opt_nopause
set "NOPAUSE=1"
goto :next
:opt_quick
set "MODE=Quick"
goto :next
:opt_full
set "MODE=Full"
goto :next
:opt_benchmark
set "MODE=Benchmark"
goto :next
:opt_release
set "MODE=Release"
goto :next
:opt_capture
set "MODE=Capture"
goto :next
:opt_lifecycle
set "MODE=Lifecycle"
goto :next
:opt_case
set "CASE=%~2"
shift
goto :next
:opt_rounds
set "ROUNDS=%~2"
shift
goto :next
:opt_shuffle
set "SHUFFLE=%~2"
shift
:next
shift
goto :parse

:parsed
if "%MODE%"=="Release" goto :release
set "INSTALLED=%LOCALAPPDATA%\Programs\WorkChatMini\WorkChatMini.exe"
set "BUILT=%CD%\_Internal\Build\WorkChatMini.exe"
if not defined TARGET if exist "%INSTALLED%" set "TARGET=installed"
if not defined TARGET set "TARGET=built"
set "APP=%BUILT%"
set "REPORTS=%CD%\_Internal\Reports"
if "%TARGET%"=="installed" set "APP=%INSTALLED%"
if "%TARGET%"=="installed" set "REPORTS=%LOCALAPPDATA%\WorkChatMini-SelfTest\Reports"
echo Mode: %MODE%   EXE: %APP%
set "ARGS=-Mode %MODE% -Rounds %ROUNDS% -Shuffle %SHUFFLE%"
if defined CASE set ARGS=%ARGS% -Case "%CASE%"
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "%CD%\_Internal\Updater\Run-WorkChatSelfTest.ps1" -Executable "%APP%" -ReportDirectory "%REPORTS%" %ARGS%
set "CODE=%ERRORLEVEL%"
goto :finish

:release
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "%CD%\_Internal\Tools\Test-Release.ps1"
set "CODE=%ERRORLEVEL%"

:finish
if "%NOPAUSE%"=="0" pause
exit /b %CODE%
