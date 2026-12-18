@echo off
setlocal EnableExtensions EnableDelayedExpansion
chcp 65001 >nul

set "TARGET_APPDATA=%APPDATA%"
set "SILENT=0"

:parse_args
if "%~1"=="" goto args_done
if /I "%~1"=="/silent" ( set "SILENT=1" & shift & goto parse_args )
if /I "%~1"=="/test-appdata" ( set "TARGET_APPDATA=%~2" & shift & shift & goto parse_args )
shift
goto parse_args
:args_done

set "REMOVED=0"
for %%V in (2024 2025 2026 2027) do (
  set "ADDIN_BASE=%TARGET_APPDATA%\Autodesk\Revit\Addins\%%V"
  if exist "!ADDIN_BASE!\StairDetailStudio.addin" ( del /F /Q "!ADDIN_BASE!\StairDetailStudio.addin" & set /a REMOVED+=1 )
  if exist "!ADDIN_BASE!\StairDetailStudio" ( rmdir /S /Q "!ADDIN_BASE!\StairDetailStudio" & set /a REMOVED+=1 )
)
echo 已移除 StairDetailStudio 項目數：%REMOVED%
if "%SILENT%"=="0" pause
exit /b 0
