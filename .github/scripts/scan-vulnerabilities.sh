#!/usr/bin/env bash
# 掃描套件弱點，有弱點或掃描沒有完成時以結束碼 1 結束（vulnerability-scan.yml 使用，本機也能執行）。
#
#   bash .github/scripts/scan-vulnerabilities.sh nuget <專案>...   任何等級都算失敗
#   bash .github/scripts/scan-vulnerabilities.sh npm <資料夾>      High 以上才算失敗
#
# 明確看到「沒有弱點」的字句才算通過：指令失敗、輸出格式改變時寧可失敗，不要誤判成安全。
# Summary 的表格與 ::error 的套件名稱只是方便閱讀，解析不到時照樣判斷，改看原始輸出。
set -euo pipefail

# 判斷靠比對英文字句，dotnet 的訊息會跟著系統語系變
export DOTNET_CLI_UI_LANGUAGE=en

SUMMARY="${GITHUB_STEP_SUMMARY:-/dev/null}"
failed=0

# 原始輸出放進可收合的區塊，表格不夠時才展開
details() {
  printf '<details><summary>%s</summary>\n\n```\n%s\n```\n\n</details>\n\n' "$1" "$2" >> "$SUMMARY"
}

# 終端機的全文收進可展開的群組（GitHub Actions 的 log）
log_group() {
  echo "::group::$1"
  printf '%s\n' "$2"
  echo "::endgroup::"
}

# 從 dotnet list 的表格取出「套件 版本 等級 參考方式 公告」，以 tab 分隔，一個公告一行。
# 每一列以「> 套件」開頭；同一個套件有多個公告時，續行只有等級與網址
parse_nuget() {
  awk '
    /Top-level Package/  { kind = "直接"; next }
    /Transitive Package/ { kind = "間接"; next }
    /^ *> / { name = $2; ver = $(NF - 2); print name "\t" ver "\t" $(NF - 1) "\t" kind "\t" $NF; next }
    name != "" && NF == 2 && $2 ~ /^https?:/ { print name "\t" ver "\t" $1 "\t" kind "\t" $2; next }
    NF == 0 { name = "" }
  '
}

# 每個套件一項、取最高等級，例：Microsoft.Bcl.Cryptography 10.0.2（High，間接）
nuget_brief() {
  awk -F '\t' '
    BEGIN { r["Low"] = 1; r["Moderate"] = 2; r["High"] = 3; r["Critical"] = 4 }
    {
      key = $1 " " $2
      if (!(key in sev)) { order[++n] = key; kind[key] = $4 }
      if (r[$3] > r[sev[key]]) sev[key] = $3
    }
    END { for (i = 1; i <= n; i++) printf "%s%s（%s，%s）", (i > 1 ? "、" : ""), order[i], sev[order[i]], kind[order[i]] }
  '
}

# 和弱點無關的行：還原進度、套件來源、與表格重複的 NU1901–NU1904 警告
strip_nuget_noise() {
  awk '
    /^The following sources were used:/ { skip = 1; next }
    skip && /^ +[^ ]/ { next }
    { skip = 0 }
    /Determining projects to restore|All projects are up-to-date for restore|^ *Restored |: warning NU190[1-4]:/ { next }
    # 去掉開頭的空行，連續的空行只留一行
    NF == 0 { if (printed) blank = 1; next }
    { if (blank) print ""; blank = 0; printed = 1; print }
  '
}

# dotnet list 有沒有弱點都回 0，只有指令失敗才不是 0，所以還要比對輸出
scan_nuget() {
  local output code name rows brief
  code=0
  output=$(dotnet list "$1" package --vulnerable --include-transitive 2>&1) || code=$?
  output=${output//$'\r'/}
  name="NuGet 套件弱點（$(basename "$1")）"
  log_group "$name：原始輸出" "$output"

  if [ "$code" -ne 0 ] || ! grep -qE "has (the following|no) vulnerable packages" <<< "$output"; then
    echo "::error title=$name::掃描沒有完成，不代表沒有弱點，原因見 Summary"
    printf '## %s：掃描沒有完成 ⚠️\n\n```\n%s\n```\n\n' "$name" "$output" >> "$SUMMARY"
    failed=1
  elif grep -q "has the following vulnerable packages" <<< "$output"; then
    rows=$(parse_nuget <<< "$output")
    brief=$(nuget_brief <<< "$rows")
    echo "::error title=$name::${brief:-發現有已知弱點的套件，明細見 Summary}"
    {
      printf '## %s：有弱點 ❌\n\n' "$name"
      if [ -n "$rows" ]; then
        printf '| 套件 | 版本 | 等級 | 參考方式 | 公告 |\n|---|---|---|---|---|\n'
        awk -F '\t' '{ n = split($5, p, "/"); printf "| %s | %s | %s | %s | [%s](%s) |\n", $1, $2, $3, $4, p[n], $5 }' <<< "$rows"
        echo
      else
        printf '表格解析不到，請看下方的原始輸出。\n\n'
      fi
    } >> "$SUMMARY"
    details "原始輸出" "$(strip_nuget_noise <<< "$output")"
    failed=1
  else
    printf '## %s：通過 ✅\n\n' "$name" >> "$SUMMARY"
  fi
}

# npm audit 有弱點和指令失敗都回 1，看有沒有印出報告來分辨；
# 只有 High 以下的弱點時回 0，報告照樣寫進 Summary。只讀 package-lock.json，不需要先 npm ci
scan_npm() {
  local output code name report total packages
  code=0
  output=$(cd "$1" && npm audit --audit-level=high 2>&1) || code=$?
  output=${output//$'\r'/}
  name="npm 套件弱點（High 以上）"
  log_group "$name：原始輸出" "$output"

  if ! grep -qE "^(# npm audit report|found 0 vulnerabilities)" <<< "$output"; then
    echo "::error title=$name::掃描沒有完成，不代表沒有弱點，原因見 Summary"
    printf '## %s：掃描沒有完成 ⚠️\n\n```\n%s\n```\n\n' "$name" "$output" >> "$SUMMARY"
    failed=1
    return
  fi
  if grep -q "^found 0 vulnerabilities" <<< "$output"; then
    printf '## %s：通過 ✅\n\n' "$name" >> "$SUMMARY"
    return
  fi

  # 報告最後的「To address …」是修正指令的建議，不放進 Summary
  report=$(sed '/^To address/,$d' <<< "$output")
  # 例：3 vulnerabilities (1 high, 2 critical)
  total=$(grep -E '^[0-9]+ .*vulnerabilit(y|ies)' <<< "$report" | tail -n 1 || true)
  # 每個套件一段，第一行是「套件名稱  受影響的版本」（中間兩個空白），下一行通常是「Severity: high」
  packages=$(awk '
    function flush() { if (pkg != "") printf "%s%s%s", (n++ ? "、" : ""), pkg, (sev != "" ? "（" sev "）" : ""); pkg = ""; sev = "" }
    /^[^ #][^ ]*  / { flush(); pkg = $1; next }
    /^Severity: / { sev = $2 }
    END { flush() }
  ' <<< "$report")
  if [ "$code" -ne 0 ]; then
    echo "::error title=$name::${total:-發現有已知弱點的套件}${packages:+：$packages}"
    printf '## %s：有弱點 ❌\n\n' "$name" >> "$SUMMARY"
    failed=1
  else
    printf '## %s：通過 ✅（有低於 High 的弱點，交給 Dependabot）\n\n' "$name" >> "$SUMMARY"
  fi
  printf '**%s**%s\n\n' "${total:-有弱點}" "${packages:+：$packages}" >> "$SUMMARY"
  details "npm audit 報告" "$report"
}

usage() {
  echo "用法：$0 nuget <專案>... | npm <資料夾>" >&2
  exit 2
}

[ "$#" -ge 2 ] || usage
kind="$1"
shift
case "$kind" in
  nuget) for project in "$@"; do scan_nuget "$project"; done ;;
  npm) scan_npm "$1" ;;
  *) usage ;;
esac

exit "$failed"
