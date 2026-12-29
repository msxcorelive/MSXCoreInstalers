#!/usr/bin/env bash
# Publishes the consolidated MSXCore Installers release.
#
# Policy:
# - All current WinStaller + LinuxStaller assets live in one release tagged
#   installers-YYYYMMDD-HHMMSS. Only the installers and their .sha256 sidecars
#   are published as release assets; the source image tag map is kept in a
#   hidden metadata block in the release body.
# - A new release is created only when the latest official image releases of
#   MSXCore (amd64), MSXCore_x86 (x86) and MSXCore_Modern (modern-amd64) are
#   all less than 24 hours apart and the complete set of six installers is
#   available for those image tags.
# - Otherwise the latest installers-* release is updated in place: changed
#   assets are replaced and missing current assets are added.
# - Release notes are one short bilingual paragraph with the source image tags.

set -euo pipefail

TOOL="${TOOL:?TOOL is required (winstaller or linuxstaller)}"
REPO="${GITHUB_REPOSITORY:?GITHUB_REPOSITORY is required}"
DIST="${DIST:-dist}"
case "$TOOL" in
  winstaller|linuxstaller) ;;
  *) echo "ERROR: unknown TOOL=$TOOL" >&2; exit 1 ;;
esac

VARIANTS=(amd64 x86 modern-amd64)
declare -A REPO_FOR=(
  [amd64]="msxcorelive/MSXCore"
  [x86]="msxcorelive/MSXCore_x86"
  [modern-amd64]="msxcorelive/MSXCore_Modern"
)
declare -A IMG_TAG=() IMG_TS=()
declare -A REL_ASSETS_CACHE=()
declare -A REL_BODY_CACHE=()
declare -A FRESH=() FRESH_INFO_TAG=()
declare -A SRC_REL=()
declare -A FINAL_TAG=()

main_asset() {
  if [ "$1" = "winstaller" ]; then
    printf 'MSXCore-WinStaller-%s.exe' "$2"
  else
    printf 'MSXCore-LinuxStaller-%s.AppImage' "$2"
  fi
}

info_asset() {
  if [ "$1" = "winstaller" ]; then
    printf 'BUILD-INFO-%s.txt' "$2"
  else
    printf 'BUILD-INFO-linuxstaller-%s.txt' "$2"
  fi
}

info_tag_from_file() {
  awk -F ':' '/^image tag[[:space:]]*:/{v=$2; gsub(/^[[:space:]]+|[[:space:]]+$/,"",v); print v; exit}' "$1"
}

release_assets() {
  local rel="$1"
  if [ -z "${REL_ASSETS_CACHE[$rel]+x}" ]; then
    REL_ASSETS_CACHE["$rel"]=$(gh release view "$rel" --repo "$REPO" --json assets --jq '.assets[].name' 2>/dev/null || true)
  fi
  printf '%s\n' "${REL_ASSETS_CACHE[$rel]}"
}

release_has_asset() {
  local rel="$1" needle="$2" names
  names=$(release_assets "$rel")
  printf '%s\n' "$names" | grep -Fxq -- "$needle"
}

release_body() {
  local rel="$1"
  if [ -z "${REL_BODY_CACHE[$rel]+x}" ]; then
    REL_BODY_CACHE["$rel"]=$(gh release view "$rel" --repo "$REPO" --json body --jq '.body // ""' 2>/dev/null || true)
  fi
  printf '%s\n' "${REL_BODY_CACHE[$rel]}"
}

release_meta_lines() {
  local rel="$1"
  release_body "$rel" | awk '
    /^<!-- msxcore-installers$/ { inmeta=1; next }
    inmeta && /^-->$/ { inmeta=0; next }
    inmeta && NF >= 3 { print }
  '
}

release_tag_for() {
  local rel="$1" tool="$2" variant="$3"
  release_meta_lines "$rel" | awk -v t="$tool" -v v="$variant" '$1 == t && $2 == v { print $3; exit }'
}

download_assets() {
  local rel="$1" dir="$2" main="$3"
  mkdir -p "$dir"
  gh release download "$rel" --repo "$REPO" --dir "$dir" --clobber \
    --pattern "$main" --pattern "$main.sha256"
}

display_tag() {
  local variant="$1" desired t1 t2
  desired="${IMG_TAG[$variant]}"
  t1="${FINAL_TAG[winstaller|$variant]:-}"
  t2="${FINAL_TAG[linuxstaller|$variant]:-}"
  if [ "$t1" = "$desired" ]; then
    printf '%s' "$t1"
  elif [ "$t2" = "$desired" ]; then
    printf '%s' "$t2"
  else
    printf '%s' "${t1:-$t2}"
  fi
}

write_notes() {
  local out="$1" day t64 t86 tmod variant tool
  day=$(date -u +%Y-%m-%d)
  t64="$(display_tag amd64)"; t64="${t64:-n/a}"
  t86="$(display_tag x86)"; t86="${t86:-n/a}"
  tmod="$(display_tag modern-amd64)"; tmod="${tmod:-n/a}"
  {
    cat <<EOF
Actualizado $day: WinStaller y LinuxStaller para MSXCore \`$t64\`, MSXCore_x86 \`$t86\` y MSXCore Modern \`$tmod\`. Comprueba cada descarga con su archivo \`.sha256\`. / Updated $day: WinStaller and LinuxStaller for MSXCore \`$t64\`, MSXCore_x86 \`$t86\` and MSXCore Modern \`$tmod\`; verify downloads with the \`.sha256\` sidecars.
EOF
    echo '<!-- msxcore-installers'
    for variant in "${VARIANTS[@]}"; do
      for tool in winstaller linuxstaller; do
        printf '%s %s %s\n' "$tool" "$variant" "${FINAL_TAG[$tool|$variant]:-}"
      done
    done
    echo '-->'
  } > "$out"
}

# Resolve latest official image release and timestamp from each project.
min_ts=""
max_ts=""
for variant in "${VARIANTS[@]}"; do
  repo="${REPO_FOR[$variant]}"
  data=$(gh api "repos/$repo/releases/latest" --jq '[.tag_name, (.published_at // .created_at)] | @tsv')
  IFS=$'\t' read -r tag ts <<<"$data"
  if [ -z "$tag" ] || [ -z "$ts" ]; then
    echo "ERROR: could not resolve the latest image release of $repo" >&2
    exit 1
  fi
  IMG_TAG["$variant"]="$tag"
  epoch=$(date -u -d "$ts" +%s)
  IMG_TS["$variant"]="$epoch"
  if [ -z "$min_ts" ] || [ "$epoch" -lt "$min_ts" ]; then min_ts="$epoch"; fi
  if [ -z "$max_ts" ] || [ "$epoch" -gt "$max_ts" ]; then max_ts="$epoch"; fi
done

coherent=false
if [ $((max_ts - min_ts)) -lt 86400 ]; then
  coherent=true
fi

# List published releases newest first and locate the latest consolidated one.
releases_tsv=$(gh api --paginate "repos/$REPO/releases?per_page=100" \
  --jq '.[] | select(.draft|not) | [.created_at, .tag_name] | @tsv' | sort -r)
all_releases=()
while IFS=$'\t' read -r _created rel; do
  [ -n "$rel" ] && all_releases+=("$rel")
done <<<"$releases_tsv"
latest_release=""
for rel in "${all_releases[@]:-}"; do
  case "$rel" in
    installers-*) latest_release="$rel"; break ;;
  esac
done

# Identify fresh artifacts from this build (BUILD-INFO stays local to CI and
# is never uploaded to the release).
for variant in "${VARIANTS[@]}"; do
  for tool in winstaller linuxstaller; do
    key="$tool|$variant"
    main=$(main_asset "$tool" "$variant")
    info=$(info_asset "$tool" "$variant")
    if [ -f "$DIST/$main" ] && [ -f "$DIST/$main.sha256" ] && [ -f "$DIST/$info" ]; then
      FRESH["$key"]=1
      FRESH_INFO_TAG["$key"]=$(info_tag_from_file "$DIST/$info")
    fi
  done
done
if [ "${#FRESH[@]}" -eq 0 ]; then
  echo "ERROR: no built artifacts found in $DIST" >&2
  exit 1
fi

# For each tool+variant, find an asset set matching the latest image tag:
# prefer the fresh build from this run, otherwise search existing releases.
for variant in "${VARIANTS[@]}"; do
  desired="${IMG_TAG[$variant]}"
  for tool in winstaller linuxstaller; do
    key="$tool|$variant"
    main=$(main_asset "$tool" "$variant")
    SRC_REL["$key"]=""
    if [ "${FRESH[$key]:-0}" = "1" ] && [ "${FRESH_INFO_TAG[$key]:-}" = "$desired" ]; then
      SRC_REL["$key"]="fresh"
      continue
    fi
    for rel in "${all_releases[@]:-}"; do
      [ -n "$rel" ] || continue
      if release_has_asset "$rel" "$main" && release_has_asset "$rel" "$main.sha256"; then
        if [ "$(release_tag_for "$rel" "$tool" "$variant")" = "$desired" ]; then
          SRC_REL["$key"]="$rel"
          break
        fi
      fi
    done
  done
done

all_available=true
for variant in "${VARIANTS[@]}"; do
  for tool in winstaller linuxstaller; do
    key="$tool|$variant"
    if [ -z "${SRC_REL[$key]:-}" ]; then
      all_available=false
    fi
  done
done

latest_complete=false
if [ -n "$latest_release" ]; then
  latest_complete=true
  for variant in "${VARIANTS[@]}"; do
    desired="${IMG_TAG[$variant]}"
    for tool in winstaller linuxstaller; do
      if [ "$(release_tag_for "$latest_release" "$tool" "$variant")" != "$desired" ]; then
        latest_complete=false
      fi
    done
  done
fi

WORK_DIR=$(mktemp -d)
trap 'rm -rf "$WORK_DIR"' EXIT
NOTES="$WORK_DIR/notes.md"

echo "Images: amd64=${IMG_TAG[amd64]} x86=${IMG_TAG[x86]} modern=${IMG_TAG[modern-amd64]}"
echo "Coherent (<24h): $coherent | Latest release: ${latest_release:-none} | Latest complete: $latest_complete | All current available: $all_available"

create_new=false
if [ -z "$latest_release" ]; then
  create_new=true
elif [ "$coherent" = true ] && [ "$latest_complete" = false ] && [ "$all_available" = true ]; then
  create_new=true
fi

if [ "$create_new" = true ]; then
  new_tag="installers-$(date -u +%Y%m%d-%H%M%S)"
  files=()
  for variant in "${VARIANTS[@]}"; do
    for tool in winstaller linuxstaller; do
      key="$tool|$variant"
      main=$(main_asset "$tool" "$variant")
      src="${SRC_REL[$key]:-}"
      if [ "$src" = "fresh" ]; then
        files+=("$DIST/$main" "$DIST/$main.sha256")
        FINAL_TAG["$key"]="${FRESH_INFO_TAG[$key]:-}"
      elif [ -n "$src" ]; then
        d="$WORK_DIR/$src"
        download_assets "$src" "$d" "$main"
        files+=("$d/$main" "$d/$main.sha256")
        FINAL_TAG["$key"]=$(release_tag_for "$src" "$tool" "$variant")
      elif [ -z "$latest_release" ] && [ "${FRESH[$key]:-0}" = "1" ]; then
        files+=("$DIST/$main" "$DIST/$main.sha256")
        FINAL_TAG["$key"]="${FRESH_INFO_TAG[$key]:-}"
      fi
    done
  done
  if [ "${#files[@]}" -eq 0 ]; then
    echo "ERROR: no assets available to create $new_tag" >&2
    exit 1
  fi
  write_notes "$NOTES"
  echo "Creating release $new_tag with ${#files[@]} asset files"
  cat "$NOTES"
  gh release create "$new_tag" "${files[@]}" \
    --repo "$REPO" --title "MSXCore Installers $new_tag" --notes-file "$NOTES"
else
  uploads=()
  for variant in "${VARIANTS[@]}"; do
    for tool in winstaller linuxstaller; do
      key="$tool|$variant"
      main=$(main_asset "$tool" "$variant")
      cur=$(release_tag_for "$latest_release" "$tool" "$variant")
      if [ "${FRESH[$key]:-0}" = "1" ]; then
        uploads+=("$DIST/$main" "$DIST/$main.sha256")
        FINAL_TAG["$key"]="${FRESH_INFO_TAG[$key]:-}"
      else
        src="${SRC_REL[$key]:-}"
        if [ -n "$src" ] && [ "$src" != "fresh" ] && [ "$cur" != "${IMG_TAG[$variant]}" ]; then
          d="$WORK_DIR/$src"
          download_assets "$src" "$d" "$main"
          uploads+=("$d/$main" "$d/$main.sha256")
          FINAL_TAG["$key"]="${IMG_TAG[$variant]}"
        else
          FINAL_TAG["$key"]="$cur"
        fi
      fi
    done
  done
  if [ "${#uploads[@]}" -gt 0 ]; then
    echo "Updating release $latest_release with ${#uploads[@]} asset files"
    gh release upload "$latest_release" "${uploads[@]}" --repo "$REPO" --clobber
  else
    echo "No changed assets to upload to $latest_release"
  fi
  write_notes "$NOTES"
  echo "Refreshing notes of $latest_release"
  cat "$NOTES"
  gh release edit "$latest_release" --repo "$REPO" --notes-file "$NOTES"
fi
