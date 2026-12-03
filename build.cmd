@echo off
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (echo csc.exe of .NET Framework 4 not found & exit /b 1)
cd /d "%~dp0"
if not exist dist mkdir dist
"%CSC%" /nologo /codepage:65001 /optimize+ /target:exe /platform:anycpu /define:CN /r:System.Web.Extensions.dll /out:dist\QoderSwitch-CN.exe src\QoderSwitch.cs || exit /b 1
"%CSC%" /nologo /codepage:65001 /optimize+ /target:exe /platform:anycpu /r:System.Web.Extensions.dll /out:dist\QoderSwitch-Intl.exe src\QoderSwitch.cs || exit /b 1
echo Built dist\QoderSwitch-CN.exe and dist\QoderSwitch-Intl.exe
