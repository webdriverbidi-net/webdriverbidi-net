#!/bin/bash
# Parses one or more LCOV .info files and fails if aggregate line, branch, or
# method coverage drops below the configured thresholds.
#
# Usage:
#   check-lcov-thresholds.sh [--min-line N] [--min-branch N] [--min-method N] [--require-source TEXT]... <lcov-file>...
#
# Defaults:
#   --min-line   100   (line coverage percentage; integer or decimal)
#   --min-branch 100
#   --min-method 100
#
# --require-source fails the check unless a covered source file's path contains TEXT.
#
# Exit codes:
#   0 — all thresholds met
#   1 — at least one threshold not met
#   2 — configuration or input error

set -euo pipefail

MIN_LINE=100
MIN_BRANCH=100
MIN_METHOD=100
REQUIRED_SOURCES=()
FILES=()

# A threshold flag without a number after it is a configuration error, not a threshold of zero.
require_number() {
  if ! [[ "${2:-}" =~ ^[0-9]+(\.[0-9]+)?$ ]]; then
    echo "❌ ERROR: $1 requires a number." >&2
    exit 2
  fi
}

while [ $# -gt 0 ]; do
  case "$1" in
    --min-line)   require_number "$@"; MIN_LINE="$2";   shift 2 ;;
    --min-branch) require_number "$@"; MIN_BRANCH="$2"; shift 2 ;;
    --min-method) require_number "$@"; MIN_METHOD="$2"; shift 2 ;;
    --require-source)
      if [ -z "${2:-}" ]; then
        echo "❌ ERROR: $1 requires a text." >&2
        exit 2
      fi
      REQUIRED_SOURCES+=("$2")
      shift 2
      ;;
    -h|--help)
      awk 'NR > 1 { if (!/^#/) exit; sub(/^# ?/, ""); print }' "$0"
      exit 0
      ;;
    --*)
      echo "❌ ERROR: Unknown flag: $1" >&2
      exit 2
      ;;
    *)
      FILES+=("$1")
      shift
      ;;
  esac
done

if [ ${#FILES[@]} -eq 0 ]; then
  echo "❌ ERROR: No LCOV input files supplied." >&2
  echo "Usage: $0 [--min-line N] [--min-branch N] [--min-method N] [--require-source TEXT]... <lcov-file>..." >&2
  exit 2
fi

for f in "${FILES[@]}"; do
  if [ ! -f "$f" ]; then
    echo "❌ ERROR: LCOV file not found: $f" >&2
    exit 2
  fi
done

# Aggregate LF/LH/BRF/BRH/FNF/FNH across every end_of_record section in every
# file. awk handles the arithmetic in a single pass to avoid bash integer
# quirks and to keep the script fast on large LCOV files.
#
# Output format: a single line of six numbers — total_lf, total_lh, total_brf,
# total_brh, total_fnf, total_fnh — separated by spaces.
read -r LF LH BRF BRH FNF FNH < <(awk '
  /^LF:/  { split($0, a, ":"); lf  += a[2] }
  /^LH:/  { split($0, a, ":"); lh  += a[2] }
  /^BRF:/ { split($0, a, ":"); brf += a[2] }
  /^BRH:/ { split($0, a, ":"); brh += a[2] }
  /^FNF:/ { split($0, a, ":"); fnf += a[2] }
  /^FNH:/ { split($0, a, ":"); fnh += a[2] }
  END     { printf "%d %d %d %d %d %d\n", lf, lh, brf, brh, fnf, fnh }
' "${FILES[@]}")

# Percent helper: awk for decimal arithmetic. Treats 0/0 as "not applicable"
# ("n/a"), which the caller excludes from gating.
calc_percent() {
  local hit="$1" found="$2"
  if [ "$found" -eq 0 ]; then
    echo "n/a"
  else
    awk -v h="$hit" -v f="$found" 'BEGIN { printf "%.2f%%\n", (h * 100.0) / f }'
  fi
}

LINE_PCT=$(calc_percent "$LH" "$LF")
BRANCH_PCT=$(calc_percent "$BRH" "$BRF")
METHOD_PCT=$(calc_percent "$FNH" "$FNF")

echo "=== Coverage Summary ==="
printf "Lines:    %s / %s  (%s)  — threshold %s%%\n"    "$LH"  "$LF"  "$LINE_PCT"   "$MIN_LINE"
printf "Branches: %s / %s  (%s)  — threshold %s%%\n"    "$BRH" "$BRF" "$BRANCH_PCT" "$MIN_BRANCH"
printf "Methods:  %s / %s  (%s)  — threshold %s%%\n"    "$FNH" "$FNF" "$METHOD_PCT" "$MIN_METHOD"
echo ""

# A report with no instrumented lines is not fully covered; it is a broken input. An include filter
# that matched nothing, a project that failed to produce a report, or a truncated file all land here,
# and every one of them used to print PASS and exit 0 — so the CI gate could be satisfied by
# measuring nothing at all. This is an input error, not a coverage failure, and gets its own exit
# code so a caller can tell the two apart.
if [ "$LF" -eq 0 ]; then
  echo "❌ ERROR: the coverage report contains no instrumented lines."
  echo "   An include/exclude filter that matched nothing, or an empty or truncated report, produces"
  echo "   this. Nothing was measured, so no threshold can be met."
  exit 2
fi

# A report that should cover several assemblies meets every threshold when one of them is missing from it.
for required in ${REQUIRED_SOURCES[@]+"${REQUIRED_SOURCES[@]}"}; do
  if ! cat "${FILES[@]}" | tr '\\' '/' | grep '^SF:' | grep -F -- "$required" > /dev/null; then
    echo "❌ ERROR: the coverage report has no source file whose path contains $required"
    exit 2
  fi
done

# Compare exact coverage (hit/found) to a threshold. found==0 is ignored (nothing
# to gate). The comparison uses the unrounded ratio, not the 2-decimal display
# percentage, so a value like 94.995% does not pass a 95% threshold. Returns 0 if
# the ratio meets the threshold or is not applicable, 1 otherwise.
meets_threshold() {
  local label="$1" hit="$2" found="$3" threshold="$4"
  if [ "$found" -eq 0 ]; then
    echo "ℹ️  $label: not applicable (no instrumented items), skipping"
    return 0
  fi
  local pct
  pct=$(calc_percent "$hit" "$found")
  if awk -v h="$hit" -v f="$found" -v t="$threshold" 'BEGIN { exit !((h * 100.0) / f >= t) }'; then
    echo "✅ $label: $pct >= $threshold%"
    return 0
  else
    echo "❌ $label: $pct < $threshold%"
    return 1
  fi
}

FAIL=0
meets_threshold "Lines"    "$LH"  "$LF"  "$MIN_LINE"   || FAIL=1
meets_threshold "Branches" "$BRH" "$BRF" "$MIN_BRANCH" || FAIL=1
meets_threshold "Methods"  "$FNH" "$FNF" "$MIN_METHOD" || FAIL=1

echo ""
if [ "$FAIL" -eq 0 ]; then
  echo "✅ PASS: all coverage thresholds met."
  exit 0
else
  echo "❌ FAIL: one or more coverage thresholds not met."
  exit 1
fi
