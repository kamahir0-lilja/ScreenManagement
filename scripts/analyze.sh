#!/bin/bash
# パッケージのコードに、IDE が出す種類の指摘（static にできる、using を足せば短く書ける、など）が残っていないかを調べる。
# 1件でもあれば、指摘を表示して 0 以外で終わる。何をエラーにするかは、直下の .editorconfig に書く。
#   scripts/analyze.sh
# Unity 7 が asmdef から作るソリューション（直下の .slnx）を、Unity の外から、解析用の構成（Analysis）で調べる。
# 出力は Library/MSBuild の Analysis のフォルダに分かれるので、Unity のビルド結果には触らない。
# Unity と同時には動かさない（同じ Library を使う）。
set -uo pipefail
# -P は、シンボリックリンクを解いた場所にする。リンクのままだと、.editorconfig の節がコードに当たらない。
root="$(cd "$(dirname "$0")/.." && pwd -P)"
project="${UNITY_PROJECT:-$root}"
package="$root/Packages/com.kamahir0.screen-management"
log="$project/Logs/analyze.log"

# ソリューションとプロジェクトのファイルは Unity が作る。元になる物（asmdef、依存するパッケージ、プロジェクトの設定）が
# 前に作らせたときより新しいか、asmdef の顔ぶれが違うか、ソリューションが無ければ、作らせる。
# Unity は、中身が同じファイルを書き直さないので、作らせた時刻と、そのときの asmdef の一覧を、別に残す。
solution="$project/$(basename "$project").slnx"
stamp="$project/Library/analyze-projects.stamp"
assemblies="$(find "$package" -name '*.asmdef' | sort)"
if [ ! -f "$solution" ] || [ "$assemblies" != "$(cat "$stamp" 2>/dev/null)" ] ||
  [ -n "$(find "$package" "$project/Packages/manifest.json" "$project/ProjectSettings" \
    \( -name '*.asmdef' -o -name '*.json' -o -name ProjectSettings.asset -o -name ProjectVersion.txt \) -newer "$stamp")" ]; then
  echo "Unity を1回動かして、ソリューションのファイルを作る" >&2
  "$root/scripts/unity.sh" -quit || exit 1
  echo "$assemblies" > "$stamp"
fi

mkdir -p "$(dirname "$log")"
: > "$log"
status=0
# ビルドの設定。dotnet format にはプロパティを渡す引数が無いので、どちらにも環境変数で渡す。
export Configuration=Analysis
export CustomBeforeMicrosoftCommonProps="$root/scripts/analysis.props"
# 解析のビルドに、Unity のプロジェクトの場所を教える。SolutionPath は、Unity の SDK の版を書いた
# global.json を探し始める場所にもなる。渡さないと、dotnet format が、まっさらな PC で SDK を見つけられない。
export SolutionDir="$project/"
export SolutionPath="$solution"

# ビルドで出る指摘。コンパイラの警告、.NET の解析（CAxxxx）、書き方の解析（IDExxxx）、Unity の解析。
"$root/scripts/dotnet.sh" build "$SolutionPath" --no-restore -v:m >> "$log" 2>&1 || status=1

# 名前を短く書ける（IDE0001、IDE0002）は、ビルドでは出ないので、dotnet format に調べさせる。直しはしない。
# 引数は、調べる間だけ、全部のファイルに using したことにする名前空間（scripts/analysis.props が読む）。
check_long_names() {
  local output
  output="$(LiljaAssumedUsings="$1" "$root/scripts/dotnet.sh" format style "$SolutionPath" --no-restore \
    --verify-no-changes --diagnostics IDE0001 IDE0002 --severity info 2>&1)" || status=1
  # プロジェクトを読めなかったときも 0 で終わる。指摘が無ければ何も出ないので、何か出ていれば失敗とみなす。
  if [ -n "$output" ]; then
    echo "$output" >> "$log"
    status=1
  fi
}
# 1回目は、今の using のまま（IDE に出る指摘と同じ）。
check_long_names ""
# 2回目は、using を足せば短く書ける名前。コードの中の名前に付いている名前空間を、using したことにする。
# 「A.B.C」とあれば、A と A.B を候補にする。名前空間でない候補は、効かない using になるだけで、結果を変えない。
# using と namespace の行は候補にしない。候補が増えるほど、型の名前がぶつかって、短く書けると分からない名前が増える。
check_long_names "$(grep -rhvE --include='*.cs' '^\s*(using [^(]*;|namespace )' "$package" | grep -oE '[A-Za-z_]\w*(\.[A-Za-z_]\w*)+' |
  awk -F. '{ name = $1; print name; for (i = 2; i < NF; i++) { name = name "." $i; print name } }' | sort -u | paste -sd ';' -)"

# このパッケージの指摘（エラー）だけを、重なりを除いて出す。警告のまま残すと決めた物は、scripts/analysis.props にある。
# ビルドの道具のエラー（プロジェクトのファイルが無い、など）は、コードの指摘ではないので、下の「動かせなかった」に回す。
findings="$(grep -E ': error [A-Z]+[0-9]+' "$log" | grep -vE ': error (MSB|NETSDK|NU)[0-9]+' | grep -F "$package/" | sed -e 's/ \[[^]]*\]$//' -e "s#^$root/##" | sort -u)"
if [ -n "$findings" ]; then
  echo "$findings"
  echo "指摘が $(echo "$findings" | wc -l | tr -d ' ') 件ある。直すか、直さない理由を付けて .editorconfig で外す（IDE0001 と IDE0002 は、using を足せば短く書ける名前にも出る）" >&2
  exit 1
fi
if [ "$status" -ne 0 ]; then
  # 指摘の行が無いのに失敗した（プロジェクトを読めない、など）。次は、ソリューションから作り直させる。
  rm -f "$stamp"
  tail -40 "$log" >&2
  echo "解析を動かせなかった。ログ: $log" >&2
  exit 1
fi
echo "指摘なし"
