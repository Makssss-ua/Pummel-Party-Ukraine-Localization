@echo off
chcp 65001 >nul
setlocal

set "ROOT=%~dp0"
set "TOOL_PROJ=%ROOT%tools\PummelPartyLocTool\PummelPartyLocTool.csproj"
set "TOOL_EXE=%ROOT%tools\PummelPartyLocTool\bin\Release\net8.0\PummelPartyLocTool.exe"

echo ========================================================
echo   Pummel Party - Ukrainian Localization Builder
echo ========================================================
echo.

if not exist "%TOOL_EXE%" (
    echo [INFO] Building localization tool...
    dotnet build -c Release "%TOOL_PROJ%"
    if errorlevel 1 (
        echo.
        echo [ERROR] Failed to build PummelPartyLocTool. Make sure .NET 8 SDK is installed.
        goto :done
    )
    echo.
)

"%TOOL_EXE%" build "%ROOT%."
set "EXIT_CODE=%ERRORLEVEL%"

echo.
if "%EXIT_CODE%"=="0" (
    echo [SUCCESS] Localization built into: "%ROOT%build\Pummel Party UKR"
) else (
    echo [FAILED] Build exited with code %EXIT_CODE%.
)

:done
if /I not "%~1"=="--no-pause" pause
exit /b %EXIT_CODE%
