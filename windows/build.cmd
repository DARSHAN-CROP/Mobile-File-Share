@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo .NET Framework C# compiler was not found.
  exit /b 1
)
if not exist build mkdir build
"%CSC%" /nologo /target:winexe /out:build\MobileFileShare.exe /reference:System.Windows.Forms.dll,System.Drawing.dll,System.Web.dll,System.IO.Compression.dll,System.Security.dll Program.cs ShareServer.cs
if errorlevel 1 exit /b 1
"%CSC%" /nologo /target:exe /out:build\ServerTests.exe /reference:System.Web.dll,System.IO.Compression.dll,System.Security.dll ServerTests.cs ShareServer.cs
if errorlevel 1 exit /b 1
build\ServerTests.exe
