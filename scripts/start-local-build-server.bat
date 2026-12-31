@echo off
setlocal
title BuildServer 5088 (D:\BuildServerData\local-dev)
set ASPNETCORE_URLS=http://127.0.0.1:5088
set BUILD_SERVER_DATA_ROOT=D:\BuildServerData\local-dev
set BUILD_SERVER_ALLOWED_WORKSPACE_ROOTS=D:\UnityProject\wkspaces,C:\Users\caaf2\UnityBuildWorkspace
cd /d "%~dp0.."
set "DOTNET_EXE=dotnet"
if exist "%ProgramFiles%\dotnet\dotnet.exe" set "DOTNET_EXE=%ProgramFiles%\dotnet\dotnet.exe"
"%DOTNET_EXE%" run --no-launch-profile --project BuildServer\BuildServer.csproj
if errorlevel 1 (
  echo.
  echo BuildServer exited with error code %errorlevel%.
  pause
)
