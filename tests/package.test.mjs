// パッケージが、Unity パッケージの作法に沿った形をしていることを確かめる。
import assert from "node:assert/strict";
import { existsSync, readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { test } from "node:test";
import { fileURLToPath } from "node:url";

const packageRoot = join(dirname(fileURLToPath(import.meta.url)), "..", "Packages", "com.kamahir0.screen-management");
const readJson = (path) => JSON.parse(readFileSync(join(packageRoot, path), "utf8"));

test("package_follows_unity_conventions", () => {
  // 定義ファイル
  const definition = readJson("package.json");
  assert.match(definition.name, /^com\.[a-z0-9-]+\.[a-z0-9.-]+$/, "名前は、逆順のドメインの形にする");
  assert.match(definition.version, /^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$/, "版は、セマンティックバージョニングの形にする");
  assert.match(definition.unity, /^\d+\.\d+$/, "対応する Unity の版を書く");
  for (const key of ["displayName", "description"]) {
    assert.ok(definition[key], `定義ファイルに ${key} が要る`);
  }

  // 文書
  for (const file of ["README.md", "CHANGELOG.md", "LICENSE"]) {
    assert.ok(existsSync(join(packageRoot, file)), `${file} が要る`);
  }

  // 実行時のコードとテストは、決まったフォルダに、アセンブリの定義つきで置く
  const runtime = readJson("Runtime/Lilja.ScreenManagement.asmdef");
  assert.equal(runtime.name, "Lilja.ScreenManagement");
  const tests = readJson("Tests/Runtime/Lilja.ScreenManagement.Tests.asmdef");
  assert.ok(tests.references.includes(runtime.name), "テストは、実行時のアセンブリを参照する");
  assert.ok(
    tests.defineConstraints.includes("UNITY_INCLUDE_TESTS"),
    "テストは、テストを取り込んだプロジェクトでだけコンパイルされるようにする",
  );
  assert.equal(tests.autoReferenced, false, "テストのアセンブリは、ほかから自動で参照させない");

  // Unity が取り込むファイルには、対になる .meta が要る
  for (const file of ["README.md", "CHANGELOG.md", "LICENSE", "package.json", "Runtime", "Tests"]) {
    assert.ok(existsSync(join(packageRoot, `${file}.meta`)), `${file}.meta が要る`);
  }
});
