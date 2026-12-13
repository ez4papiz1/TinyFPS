@echo off
setlocal
cd /d "%~dp0"

rem Uses the C# compiler that ships with Windows (.NET Framework 4.x). Nothing to install.
rem On GitHub Actions (CI is set) it skips the "press any key" pauses.
set "CSC="
for %%D in (FrameworkArm64 Framework64 Framework) do (
    if not defined CSC if exist "%WINDIR%\Microsoft.NET\%%D\v4.0.30319\csc.exe" set "CSC=%WINDIR%\Microsoft.NET\%%D\v4.0.30319\csc.exe"
)
if not defined CSC (
    echo Could not find csc.exe from the .NET Framework.
    echo Turn on .NET Framework 4.8 in "Windows Features", then run this again.
    if not defined CI pause
    exit /b 1
)

echo Compiling TinyFPS.exe with %CSC%
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /out:TinyFPS.exe /win32manifest:app.manifest /win32icon:TinyFPS.ico /resource:TinyFPS.ico,TinyFPS.ico /reference:System.Windows.Forms.dll /reference:System.Drawing.dll TinyFPS.cs
if errorlevel 1 goto failed

rem The installer carries TinyFPS.exe inside it, and doubles as the uninstaller once installed.
echo Compiling TinyFPS-Setup.exe
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /out:TinyFPS-Setup.exe /win32manifest:setup.manifest /win32icon:TinyFPS.ico /resource:TinyFPS.exe,TinyFPS.exe /resource:TinyFPS.ico,TinyFPS.ico /resource:README.txt,README.txt /resource:LICENSE.txt,LICENSE.txt /reference:System.Windows.Forms.dll /reference:System.Drawing.dll Setup.cs
if errorlevel 1 goto failed

echo.
echo Built TinyFPS.exe and TinyFPS-Setup.exe
echo Run TinyFPS-Setup.exe to install.
if not defined CI pause
exit /b 0

:failed
echo.
echo Build failed.
if not defined CI pause
exit /b 1
