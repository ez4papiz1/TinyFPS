@echo off
setlocal
cd /d "%~dp0"

rem Builds and runs the unit tests with the C# compiler that ships with Windows. Nothing to install.
rem   test.bat            runs every test
rem   test.bat Overlay    runs only tests whose Class.Method name contains "Overlay"
rem SystemTests (real install/uninstall, real DirectX frames) need admin rights: run test.bat as
rem administrator to include them, after build.bat. Otherwise they report SKIP.
rem On GitHub Actions (CI is set) it skips the "press any key" pause.
set "CSC="
for %%D in (FrameworkArm64 Framework64 Framework) do (
    if not defined CSC if exist "%WINDIR%\Microsoft.NET\%%D\v4.0.30319\csc.exe" set "CSC=%WINDIR%\Microsoft.NET\%%D\v4.0.30319\csc.exe"
)
if not defined CSC (
    echo Could not find csc.exe from the .NET Framework.
    if not defined CI pause
    exit /b 1
)

set "OUT=tests\bin"
if not exist "%OUT%" mkdir "%OUT%"
set "REFS=/reference:System.Windows.Forms.dll /reference:System.Drawing.dll"
set FAILED=0

echo Building tests...
"%CSC%" /nologo /target:exe /platform:anycpu /out:%OUT%\AppTests.exe /main:TestKit.Runner %REFS% TinyFPS.cs tests\TestKit.cs tests\AppTests.cs
if errorlevel 1 goto buildfailed

rem The installer tests need a TinyFPS.exe to embed, like the real setup.
"%CSC%" /nologo /target:winexe /platform:anycpu /out:%OUT%\TinyFPS.exe %REFS% TinyFPS.cs
if errorlevel 1 goto buildfailed
"%CSC%" /nologo /target:exe /platform:anycpu /out:%OUT%\SetupTests.exe /main:TestKit.Runner /resource:%OUT%\TinyFPS.exe,TinyFPS.exe /resource:TinyFPS.ico,TinyFPS.ico /resource:README.txt,README.txt /resource:LICENSE.txt,LICENSE.txt %REFS% Setup.cs tests\TestKit.cs tests\SetupTests.cs
if errorlevel 1 goto buildfailed

"%CSC%" /nologo /target:exe /platform:anycpu /out:%OUT%\SystemTests.exe /main:TestKit.Runner %REFS% TinyFPS.cs tests\TestKit.cs tests\SystemTests.cs
if errorlevel 1 goto buildfailed

echo.
echo Running AppTests
%OUT%\AppTests.exe %1
if errorlevel 1 set FAILED=1
echo.
echo Running SetupTests
%OUT%\SetupTests.exe %1
if errorlevel 1 set FAILED=1
echo.
echo Running SystemTests
%OUT%\SystemTests.exe %1
if errorlevel 1 set FAILED=1

echo.
if %FAILED%==1 (echo Some tests FAILED.) else (echo All tests passed.)
if not defined CI pause
exit /b %FAILED%

:buildfailed
echo.
echo Building the tests failed.
if not defined CI pause
exit /b 1
