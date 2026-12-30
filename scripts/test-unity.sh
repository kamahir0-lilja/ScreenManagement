#!/bin/bash
# パッケージのテストを Unity で動かす。
#   scripts/test-unity.sh                      PlayMode を全部
#   scripts/test-unity.sh PlayMode <テスト名>   1件だけ
set -uo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
project="${UNITY_PROJECT:-$root/TestProject}"
platforms="${1:-PlayMode}"
filter="${2:-}"
status=0
for platform in $platforms; do
  results="$project/Logs/test-results-$platform.xml"
  rm -f "$results"
  arguments=(-runTests -testPlatform "$platform" -testResults "$results")
  if [ -n "$filter" ]; then arguments+=(-testFilter "$filter"); fi
  # テストが落ちると Unity は 0 以外で終わる。何が落ちたかは、結果のファイルから出す。
  UNITY_LOG="$project/Logs/unity-test-$platform.log" "$root/scripts/unity.sh" "${arguments[@]}" 2>/dev/null
  node "$root/scripts/unity-test-summary.mjs" "$results" "$platform" || status=1
done
exit "$status"
