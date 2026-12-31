#!/bin/bash
# Unity に付いている dotnet を動かす。引数はそのまま dotnet に渡す。
#   scripts/dotnet.sh tool restore                            道具（CSharpier）を入れる
#   scripts/dotnet.sh csharpier format --no-cache Packages    整形する
# PC に入れた dotnet を使わないのは、Unity 7 がプロジェクトの直下に作る global.json が、Unity に付いている
# 版の SDK を名指しするため。その版が PC に無いと、そのフォルダでは dotnet のコマンドが動かない。
# エディタの場所は UNITY_EDITOR で変えられる。既定は scripts/unity.sh と同じ。
set -uo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
project="${UNITY_PROJECT:-$root/TestProject}"
version="$(sed -n 's/^m_EditorVersion: //p' "$project/ProjectSettings/ProjectVersion.txt")"
editor="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity}"
# macOS では、エディタの実行ファイルの2つ上（Contents）の Resources にある。
dotnet="$(dirname "$(dirname "$editor")")/Resources/Scripting/DotNetSdk/dotnet"
if [ ! -x "$dotnet" ]; then
  echo "Unity $version に付いている dotnet が見つからない: $dotnet（UNITY_EDITOR でエディタの場所を指定できる）" >&2
  exit 1
fi
# 表示は英語にそろえる。解析のスクリプトが、出力から指摘の行を拾うため。
DOTNET_CLI_UI_LANGUAGE=en DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 exec "$dotnet" "$@"
