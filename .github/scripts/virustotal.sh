#!/usr/bin/env bash
# Scans a GlassDesk release's files on VirusTotal and writes a result table into the release notes.
# Made for a free VirusTotal key: at most 4 requests a minute, so it waits between every request,
# reuses results VirusTotal already has, and never fails the run just because a scan was slow.
set -u

api() {   # api METHOD URL [extra curl args...]: one VirusTotal request, spaced out and retried when rate-limited
  local method=$1 url=$2; shift 2
  local out
  for attempt in 1 2 3 4; do
    sleep 16                                                       # 4 requests a minute at most
    out=$(curl -s -X "$method" "$url" -H "x-apikey: $VT_API_KEY" "$@")
    if echo "$out" | jq -e '.error.code == "QuotaExceededError"' >/dev/null 2>&1; then
      echo "  VirusTotal asks us to slow down, waiting a minute..." >&2
      sleep 60
      continue
    fi
    echo "$out"
    return 0
  done
  echo "$out"
}

if [ -z "${VT_API_KEY:-}" ]; then
  echo "::warning::No VT_API_KEY secret yet, so nothing was scanned."
  exit 0
fi

# find the release by its id (still right if the tag was renamed after publishing), or by tag
if [ -n "${RELEASE_ID:-}" ]; then
  found=$(gh api "repos/$REPO/releases/$RELEASE_ID" --jq .tag_name 2>/dev/null || true)
  [ -n "$found" ] && TAG=$found
fi
if [ -z "${TAG:-}" ] || ! gh release view "$TAG" -R "$REPO" >/dev/null 2>&1; then
  echo "::warning::The release ${TAG:-} isn't there any more (deleted or renamed?). Nothing to scan. To scan another release: Actions > VirusTotal check > Run workflow."
  exit 0
fi
echo "Scanning release $TAG"

mkdir -p files && cd files
gh release download "$TAG" -R "$REPO" -p '*.msi' -p '*.exe' -p '*.apk' -p '*.AppImage' -p '*.deb' --clobber || true

report="### 🛡️ VirusTotal"$'\n\n'"| File | Result |"$'\n'"|---|---|"
flagged=0
for f in *.msi *.exe *.apk *.AppImage *.deb; do
  [ -f "$f" ] || continue
  sha=$(sha256sum "$f" | cut -d' ' -f1)
  link="https://www.virustotal.com/gui/file/$sha"
  echo "$f ($sha)"

  # 1. maybe VirusTotal already knows this exact file
  stats=$(api GET "https://www.virustotal.com/api/v3/files/$sha" | jq -c '.data.attributes.last_analysis_stats // empty' 2>/dev/null)
  names=""
  if [ -z "$stats" ]; then
    # 2. upload it and wait for the scanners (up to about 15 minutes)
    id=$(api POST "https://www.virustotal.com/api/v3/files" --form "file=@$f" | jq -r '.data.id // empty' 2>/dev/null)
    if [ -z "$id" ]; then
      echo "  upload failed"
      report="$report"$'\n'"| [$f]($link) | ❔ couldn't upload, check by hand |"
      continue
    fi
    for i in $(seq 1 30); do
      sleep 14
      r=$(api GET "https://www.virustotal.com/api/v3/analyses/$id")
      [ "$(echo "$r" | jq -r '.data.attributes.status // empty' 2>/dev/null)" = "completed" ] && break
    done
    if [ "$(echo "$r" | jq -r '.data.attributes.status // empty' 2>/dev/null)" != "completed" ]; then
      echo "  still scanning"
      report="$report"$'\n'"| [$f]($link) | ⏳ still being scanned, open the link |"
      continue
    fi
    stats=$(echo "$r" | jq -c '.data.attributes.stats')
    names=$(echo "$r" | jq -r '[(.data.attributes.results // {})[] | select(.category=="malicious") | .engine_name] | join(", ")' 2>/dev/null)
  fi

  bad=$(echo "$stats" | jq '.malicious // 0')
  total=$(echo "$stats" | jq '[.malicious, .undetected, .harmless, .suspicious] | map(. // 0) | add')
  if [ "$bad" -eq 0 ]; then
    mark="✅ 0 / $total"
  else
    mark="⚠️ $bad / $total${names:+ ($names)}"
    flagged=1
  fi
  echo "  $mark"
  report="$report"$'\n'"| [$f]($link) | $mark |"
done

if [ "$flagged" -eq 1 ]; then
  report="$report"$'\n\n'"_Detections by a few scanners on new, unsigned apps are usually false alarms from machine-learning guesses. GlassDesk is open source: every line is in this repository._"
fi
old=$(gh release view "$TAG" -R "$REPO" --json body -q .body | sed '/^### 🛡️ VirusTotal/,$d')
printf '%s\n\n%s\n' "$old" "$report" > notes.md
gh release edit "$TAG" -R "$REPO" --notes-file notes.md || echo "::warning::Couldn't update the release notes."
echo "$report" >> "$GITHUB_STEP_SUMMARY"
if [ "$flagged" -eq 1 ]; then echo "::warning::Some scanners flagged a file. See the summary."; fi
exit 0
