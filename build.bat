@echo off
setlocal
set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo [ERROR] Could not find .NET Framework 4.x compiler: %CSC%
    exit /b 1
)

echo Building NvReplayGuard.exe ...
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /warn:4 /codepage:65001 ^
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll ^
    /out:"%~dp0NvReplayGuard.exe" "%~dp0NvReplayGuard.cs"

if errorlevel 1 (
    echo [ERROR] Build failed.
    exit /b 1
)

echo [OK] Built "%~dp0NvReplayGuard.exe" successfully.
endlocal
