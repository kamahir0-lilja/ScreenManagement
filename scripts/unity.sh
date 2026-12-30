#!/bin/bash
# テスト用のプロジェクト（TestProject）を、バッチモードの Unity で動かす。引数はそのまま Unity に渡す。
# エディタの場所は UNITY_EDITOR、開くプロジェクトは UNITY_PROJECT、ログの場所は UNITY_LOG で変えられる。
# エディタの既定は、Unity Hub が入れた、TestProject の ProjectVersion.txt と同じ版。
set -uo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
project="${UNITY_PROJECT:-$root/TestProject}"
version="$(sed -n 's/^m_EditorVersion: //p' "$project/ProjectSettings/ProjectVersion.txt")"
editor="${UNITY_EDITOR:-/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity}"
if [ ! -x "$editor" ]; then
  echo "Unity $version が見つからない: $editor（UNITY_EDITOR で場所を指定できる）" >&2
  exit 1
fi
log="${UNITY_LOG:-$project/Logs/unity-batch.log}"
mkdir -p "$(dirname "$log")"
"$editor" -batchmode -nographics -projectPath "$project" -logFile "$log" "$@"
status=$?
if [ "$status" -ne 0 ]; then
  # 何が起きたか分かるように、コンパイルエラーと例外だけを出す。
  grep -E "error CS[0-9]+|Exception:|Scripts have compiler errors|another Unity instance" "$log" | sort -u | head -40 >&2
  echo "Unity が失敗した（終了コード $status）。ログ: $log" >&2
fi
exit "$status"
