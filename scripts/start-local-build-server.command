#!/bin/bash
# BuildServer 本地启动器（macOS，可双击或在终端执行）
# 可用环境变量覆盖：ASPNETCORE_URLS / BUILD_SERVER_DATA_ROOT / BUILD_SERVER_ALLOWED_WORKSPACE_ROOTS
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"

export ASPNETCORE_URLS="${ASPNETCORE_URLS:-http://127.0.0.1:5088}"
export BUILD_SERVER_DATA_ROOT="${BUILD_SERVER_DATA_ROOT:-$HOME/BuildServerData/local-dev}"
export BUILD_SERVER_ALLOWED_WORKSPACE_ROOTS="${BUILD_SERVER_ALLOWED_WORKSPACE_ROOTS:-$HOME/UnityBuildWorkspace}"

# Finder 双击时 PATH 很精简，补上常见 dotnet 安装位置
if ! command -v dotnet >/dev/null 2>&1; then
  for candidate in "/usr/local/share/dotnet" "/opt/homebrew/share/dotnet" "$HOME/.dotnet"; do
    if [ -x "$candidate/dotnet" ]; then
      export PATH="$candidate:$PATH"
      break
    fi
  done
fi

if ! command -v dotnet >/dev/null 2>&1; then
  echo "找不到 dotnet，请先安装 .NET 8 SDK：https://dotnet.microsoft.com/download"
  read -r -p "按回车关闭..." _
  exit 1
fi

cd "$REPO_ROOT"
echo "BuildServer: $ASPNETCORE_URLS"
echo "DataRoot:   $BUILD_SERVER_DATA_ROOT"
echo "Workspace:  $BUILD_SERVER_ALLOWED_WORKSPACE_ROOTS"
exec dotnet run --no-launch-profile --project BuildServer/BuildServer.csproj
