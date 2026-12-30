// Unity のテスト結果（NUnit の XML）を読み、件数と、落ちたテストを出す。
//   node scripts/unity-test-summary.mjs <結果の XML> <表示する名前>
// 落ちたテストがある、1件も動いていない、結果がない、のどれかなら、終了コードを 1 にする。
import { existsSync, readFileSync } from "node:fs";

const [path, label] = process.argv.slice(2);
const decode = (text) =>
  text.replace(/&lt;/g, "<").replace(/&gt;/g, ">").replace(/&quot;/g, '"').replace(/&apos;/g, "'").replace(/&amp;/g, "&");

if (!path || !existsSync(path)) {
  console.error(`✗ ${label}: 結果のファイルがない（Unity が途中で止まった）`);
  process.exit(1);
}
const xml = readFileSync(path, "utf8");
const run = xml.match(/<test-run\b[^>]*>/)?.[0] ?? "";
const count = (name) => Number(run.match(new RegExp(`\\b${name}="(\\d+)"`))?.[1] ?? 0);
const [total, passed, failed] = [count("total"), count("passed"), count("failed")];

for (const [, attributes, body] of xml.matchAll(/<test-case\b([^>]*)>([\s\S]*?)<\/test-case>/g)) {
  if (!/\bresult="Failed"/.test(attributes)) continue;
  const name = attributes.match(/\bname="([^"]*)"/)?.[1] ?? "?";
  const message = body.match(/<message><!\[CDATA\[([\s\S]*?)\]\]><\/message>/)?.[1] ?? "";
  console.error(`FAIL ${decode(name)}`);
  if (message.trim()) console.error(decode(message).trim().replace(/^/gm, "    "));
}

if (failed > 0 || total === 0 || passed !== total) {
  console.error(`✗ ${label}: ${total} 件中 ${passed} 件が通った（失敗 ${failed}）${total === 0 ? "。1件も動いていない" : ""}`);
  process.exit(1);
}
console.log(`✓ ${label}: ${total} 件`);
