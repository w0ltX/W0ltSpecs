@echo off
chcp 65001 >nul
echo W0ltSpecs.exe derleniyor...
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"

"%CSC%" /nologo /target:winexe /utf8output /win32icon:"%~dp0W0ltSpecs.ico" /r:System.Management.dll /out:"%~dp0W0ltSpecs.exe" "%~dp0Program.cs" "%~dp0MainForm.cs" "%~dp0MainForm.Designer.cs" "%~dp0SettingsForm.cs" "%~dp0SmartDetailsForm.cs" "%~dp0AppSettings.cs" "%~dp0BrandLogoGenerator.cs" "%~dp0SmartHealthReader.cs"

if exist "%~dp0W0ltSpecs.exe" (
    echo [BASARILI] W0ltSpecs.exe olusturuldu!
) else (
    echo [HATA] Derleme basarisiz oldu.
)
pause
