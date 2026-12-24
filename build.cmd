@echo off
rem Builds TidyUp.exe with the C# compiler that ships with Windows. "build.cmd test" also builds and runs the tests.
setlocal
cd /d "%~dp0"
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set REFS=/r:"%FW%\WPF\PresentationFramework.dll" /r:"%FW%\WPF\PresentationCore.dll" /r:"%FW%\WPF\WindowsBase.dll" /r:System.Xaml.dll /r:System.Windows.Forms.dll
set OPTS=/nologo /codepage:65001 /platform:x64 /optimize+ /warn:3 /res:src\MainWindow.xaml,MainWindow.xaml
"%FW%\csc.exe" %OPTS% /target:winexe /main:TidyUp.Program /win32manifest:src\app.manifest %REFS% /out:TidyUp.exe src\*.cs || exit /b 1
echo Built TidyUp.exe
if /i not "%1"=="test" exit /b 0
if not exist tests\bin mkdir tests\bin
"%FW%\csc.exe" %OPTS% /target:exe /main:TidyUp.Tests %REFS% /out:tests\bin\Tests.exe src\*.cs tests\Tests.cs || exit /b 1
tests\bin\Tests.exe %2 %3
