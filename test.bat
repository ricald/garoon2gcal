@echo off
setlocal
cd /d "%~dp0"

rem ============================================================
rem  garoon2gcal test script
rem  Builds and runs the test suite with the Windows built-in
rem  C# compiler. Exit code 0 = all tests passed.
rem ============================================================

set CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo [ERROR] csc.exe not found. Please make sure .NET Framework 4.x is installed.
    exit /b 1
)

if not exist bin mkdir bin

"%CSC%" /nologo /target:exe /out:bin\garoon2gcal_tests.exe /codepage:65001 ^
    /main:Garoon2GCal.Tests.TestRunner ^
    /reference:System.dll ^
    /reference:System.Core.dll ^
    /reference:System.Web.Extensions.dll ^
    /recurse:src\*.cs ^
    /recurse:tests\*.cs

if errorlevel 1 (
    echo [ERROR] Test build failed.
    exit /b 1
)

bin\garoon2gcal_tests.exe
if errorlevel 1 (
    echo [ERROR] Tests failed.
    exit /b 1
)

echo [OK] All tests passed.
exit /b 0
