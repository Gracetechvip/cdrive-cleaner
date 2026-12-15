@echo off
setlocal
set "PS=powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Clean-CDrive.ps1""

:menu
cls
echo ============================================================
echo                C Drive Cleaner  (low risk)
echo ============================================================
echo  [1] Preview only (scan, no changes)
echo  [2] Clean: Temp + Update caches + Dev caches + Browser caches
echo  [3] Clean + empty Recycle Bin
echo  [4] Clean Temp only (most conservative)
echo  [0] Exit
echo ============================================================
echo  Only regenerable caches are removed.
echo  Never touches docs / apps / system files.
echo ============================================================
set /p choice=Enter number:
if "%choice%"=="1" goto preview
if "%choice%"=="2" goto clean
if "%choice%"=="3" goto cleanbin
if "%choice%"=="4" goto cleantemp
if "%choice%"=="0" goto end
goto menu

:preview
%PS% -Categories Temp,UpdateCaches,DevCaches,BrowserCaches
echo.
pause
goto menu

:clean
%PS% -Categories Temp,UpdateCaches,DevCaches,BrowserCaches -Execute
echo.
pause
goto menu

:cleanbin
%PS% -Categories All -Execute
echo.
pause
goto menu

:cleantemp
%PS% -Categories Temp -Execute
echo.
pause
goto menu

:end
endlocal
