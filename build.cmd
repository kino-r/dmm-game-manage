@echo off
setlocal
cd /d "%~dp0"
if not exist bin mkdir bin
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "FLAGS=/nologo /codepage:65001 /warnaserror+ /r:System.IO.Compression.dll /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll"
"%CSC%" %FLAGS% /target:winexe /out:bin\GameShelf.exe src\*.cs
if errorlevel 1 exit /b 1
if /i not "%~1"=="test" exit /b 0
"%CSC%" %FLAGS% /main:Tests /out:bin\Tests.exe src\*.cs tests\*.cs
if errorlevel 1 exit /b 1
bin\Tests.exe
exit /b %errorlevel%
