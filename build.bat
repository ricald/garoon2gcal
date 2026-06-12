@echo off
setlocal
cd /d "%~dp0"

rem ============================================================
rem  garoon2gcal build script
rem  Uses csc.exe bundled with Windows (.NET Framework 4.x).
rem  No additional tools required.
rem ============================================================

set CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo [ERROR] csc.exe not found. Please make sure .NET Framework 4.x is installed.
    exit /b 1
)

if not exist bin mkdir bin

"%CSC%" /nologo /target:exe /out:bin\garoon2gcal.exe /codepage:65001 ^
    /reference:System.dll ^
    /reference:System.Core.dll ^
    /reference:System.Web.Extensions.dll ^
    /recurse:src\*.cs

if errorlevel 1 (
    echo [ERROR] Build failed.
    exit /b 1
)

if not exist bin\config.json (
    if exist config.json (
        copy config.json bin\config.json >nul
    ) else (
        copy config.sample.json bin\config.json >nul
    )
)

echo [OK] Build succeeded: bin\garoon2gcal.exe
echo      Edit bin\config.json before running.
exit /b 0
