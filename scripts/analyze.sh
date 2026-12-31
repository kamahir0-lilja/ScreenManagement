#!/bin/bash
# パッケージのコードに、IDE が出す種類の指摘（static にできる、using を足せば短く書ける、など）が残っていないかを調べる。
# 1件でもあれば、指摘を表示して 0 以外で終わる。何をエラーにするかは、直下の .editorconfig に書く。
#   scripts/analyze.sh
# Unity 7 が asmdef から作るプロジェクト（.gen.csproj）を、Unity の外から、解析用の構成（Analysis）で調べる。
# 出力は TestProject/Library/MSBuild の Analysis のフォルダに分かれるので、Unity のビルド結果には触らない。
# Unity と同時には動かさない（同じ Library を使う）。
set -uo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
project="${UNITY_PROJECT:-$root/TestProject}"
package="$root/Packages/com.kamahir0.screen-management"
log="$project/Logs/analyze.log"
# 前に Unity にプロジェクトのファイルを作らせた時刻。Unity は、中身が同じファイルを書き直さないので、
# プロジェクトのファイル自身の時刻では、古いかどうかが分からない。
stamp="$project/Library/analyze-projects.stamp"

projects=()
while IFS= read -r asmdef; do projects+=("${asmdef%.asmdef}.gen.csproj"); done < <(find "$package" -name '*.asmdef' | sort)

# プロジェクトのファイルは Unity が作る。無いか、元になる物（asmdef、依存するパッケージ、Unity の版）より古ければ、作らせる。
missing() {
  local generated
  for generated in "${projects[@]}"; do [ -f "$generated" ] || echo "$generated"; done
}
sources=("$package" "$project/Packages" "$project/ProjectSettings/ProjectVersion.txt")
if [ ! -f "$stamp" ] || [ -n "$(missing)" ] ||
  [ -n "$(find "${sources[@]}" \( -name '*.asmdef' -o -name '*.json' -o -name ProjectVersion.txt \) -newer "$stamp")" ]; then
  echo "Unity を1回動かして、プロジェクトのファイル（.gen.csproj）を作る" >&2
  "$root/scripts/unity.sh" -quit || exit 1
  if [ -n "$(missing)" ]; then
    echo "Unity を動かしても、プロジェクトのファイルができなかった: $(missing)" >&2
    exit 1
  fi
  touch "$stamp"
fi

mkdir -p "$(dirname "$log")"
: > "$log"
status=0
# ビルドの設定。dotnet format にはプロパティを渡す引数が無いので、どちらにも環境変数で渡す。
export Configuration=Analysis
export CustomBeforeMicrosoftCommonProps="$root/scripts/analysis.props"
# Unity のプロジェクトの場所。パッケージのフォルダから上へたどっても見つからない（パッケージは TestProject の外にある）。
# SolutionPath は、Unity の SDK の版を書いた global.json を探し始める場所になる。渡さないと、まっさらな PC で SDK が見つからない。
export SolutionDir="$project/"
export SolutionPath="$project/$(basename "$project").slnx"

# ビルドで出る指摘。コンパイラの警告、.NET の解析（CAxxxx）、書き方の解析（IDExxxx）、Unity の解析。
for generated in "${projects[@]}"; do
  "$root/scripts/dotnet.sh" build "$generated" --no-restore -v:m >> "$log" 2>&1 || status=1
done

# 名前を短く書ける（IDE0001、IDE0002）は、ビルドでは出ないので、dotnet format に調べさせる。直しはしない。
# この2つは、using がもうある名前にしか出ない。using を足せば短く書ける名前にも出すために、コードの中の名前に付いている
# 名前空間を、調べる間だけ、全部のファイルに using したことにする（scripts/analysis.props が読む）。
# 「A.B.C」とあれば、A と A.B を候補にする。名前空間でない候補は、効かない using になるだけで、結果を変えない。
# using の行にある名前空間は、候補にしない。ほかのファイルの using と型の名前がぶつかって、見逃しが増えるため。
candidates="$(grep -rhvE --include='*.cs' '^\s*using [^(]*;' "$package" | grep -oE '[A-Za-z_]\w*(\.[A-Za-z_]\w*)+' |
  awk -F. '{ name = $1; print name; for (i = 2; i < NF; i++) { name = name "." $i; print name } }' | sort -u | paste -sd ';' -)"
for generated in "${projects[@]}"; do
  output="$(LiljaAssumedUsings="$candidates" "$root/scripts/dotnet.sh" format style "$generated" --no-restore \
    --verify-no-changes --diagnostics IDE0001 IDE0002 --severity info 2>&1)" || status=1
  # プロジェクトを読めなかったときも 0 で終わる。指摘が無ければ何も出ないので、何か出ていれば失敗とみなす。
  if [ -n "$output" ]; then
    echo "$output" >> "$log"
    status=1
  fi
done

# このパッケージの指摘（エラー）だけを、重なりを除いて出す。警告のまま残すと決めた物は、scripts/analysis.props にある。
findings="$(grep -E ': error [A-Z]+[0-9]+' "$log" | grep -F "$package/" | sed -e 's/ \[[^]]*\]$//' -e "s#^$root/##" | sort -u)"
if [ -n "$findings" ]; then
  echo "$findings"
  echo "指摘が $(echo "$findings" | wc -l | tr -d ' ') 件ある。直すか、直さない理由を付けて .editorconfig で外す（IDE0001 と IDE0002 は、using を足せば短く書ける名前にも出る）" >&2
  exit 1
fi
if [ "$status" -ne 0 ]; then
  # 指摘の行が無いのに失敗した（プロジェクトを読めない、など）。
  tail -40 "$log" >&2
  echo "解析を動かせなかった。ログ: $log" >&2
  exit 1
fi
echo "指摘なし（${#projects[@]} プロジェクト）"
