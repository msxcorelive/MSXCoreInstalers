#!/usr/bin/env bash
# Publishes the consolidated MSXCore Installers release.
#
# Policy:
# - All current WinStaller + LinuxStaller assets live in one release tagged
#   installers-YYYYMMDD-HHMMSS.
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
declare -A INFO_TAG_CACHE=()
declare -A FRESH=() FRESH_INFO_TAG=()
declare -A SRC_REL=()
declare -A TAGS=()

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

release_info_tag() {
  local rel="$1" info="$2" key="$1|$2" id tag
  if [ -z "${INFO_TAG_CACHE[$key]+x}" ]; then
    if release_has_asset "$rel" "$info"; then
      id=$(gh api "repos/$REPO/releases/tags/$rel" \
        --jq ".assets[] | select(.name == \"$info\") | .id" | awk 'NR==1{print; exit}')
      if [ -n "$id" ]; then
        tag=$(gh api -H "Accept: application/octet-stream" \
          "repos/$REPO/releases/assets/$id" \
          | awk -F ':' '/^image tag[[:space:]]*:/{v=$2; gsub(/^[[:space:]]+|[[:space:]]+$/,"",v); print v; exit}')
        INFO_TAG_CACHE["$key"]="$tag"
      else
        INFO_TAG_CACHE["$key"]=""
      fi
    else
      INFO_TAG_CACHE["$key"]=""
    fi
  fi
  printf '%s' "${INFO_TAG_CACHE[$key]}"
}

download_assets() {
  local rel="$1" dir="$2" main="$3" info="$4"
  mkdir -p "$dir"
  gh release download "$rel" --repo "$REPO" --dir "$dir" --clobber \
    --pattern "$main" --pattern "$main.sha256" --pattern "$info"
}

write_notes() {
  local out="$1" day t64 t86 tmod
  day=$(date -u +%Y-%m-%d)
  t64="${TAGS[amd64]:-n/a}"
  t86="${TAGS[x86]:-n/a}"
  tmod="${TAGS[modern-amd64]:-n/a}"
  cat > "$out" <<EOF
Actualizado $day: WinStaller y LinuxStaller para MSXCore \`$t64\`, MSXCore_x86 \`$t86\` y MSXCore Modern \`$tmod\`. Comprueba cada descarga con su archivo \`.sha256\`; los detalles de compilación están en los \`BUILD-INFO-*.txt\`. / Updated $day: WinStaller and LinuxStaller for MSXCore \`$t64\`, MSXCore_x86 \`$t86\` and MSXCore Modern \`$tmod\`; verify downloads with the \`.sha256\` sidecars (build details in \`BUILD-INFO-*.txt\`).
EOF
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

# Identify fresh artifacts from this build.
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
    info=$(info_asset "$tool" "$variant")
    SRC_REL["$key"]=""
    if [ "${FRESH[$key]:-0}" = "1" ] && [ "${FRESH_INFO_TAG[$key]:-}" = "$desired" ]; then
      SRC_REL["$key"]="fresh"
      continue
    fi
    for rel in "${all_releases[@]:-}"; do
      [ -n "$rel" ] || continue
      if release_has_asset "$rel" "$main" && release_has_asset "$rel" "$main.sha256" && release_has_asset "$rel" "$info"; then
        if [ "$(release_info_tag "$rel" "$info")" = "$desired" ]; then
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
      info=$(info_asset "$tool" "$variant")
      if [ "$(release_info_tag "$latest_release" "$info")" != "$desired" ]; then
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
      info=$(info_asset "$tool" "$variant")
      src="${SRC_REL[$key]:-}"
      if [ "$src" = "fresh" ]; then
        files+=("$DIST/$main" "$DIST/$main.sha256" "$DIST/$info")
        TAGS["$variant"]=$(info_tag_from_file "$DIST/$info")
      elif [ -n "$src" ]; then
        d="$WORK_DIR/$src"
        download_assets "$src" "$d" "$main" "$info"
        files+=("$d/$main" "$d/$main.sha256" "$d/$info")
        TAGS["$variant"]=$(info_tag_from_file "$d/$info")
      elif [ -z "$latest_release" ] && [ "${FRESH[$key]:-0}" = "1" ]; then
        files+=("$DIST/$main" "$DIST/$main.sha256" "$DIST/$info")
        TAGS["$variant"]="${FRESH_INFO_TAG[$key]:-n/a}"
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
      info=$(info_asset "$tool" "$variant")
      if [ "${FRESH[$key]:-0}" = "1" ]; then
        uploads+=("$DIST/$main" "$DIST/$main.sha256" "$DIST/$info")
      else
        src="${SRC_REL[$key]:-}"
        if [ -n "$src" ] && [ "$src" != "fresh" ]; then
          cur=$(release_info_tag "$latest_release" "$info")
          if [ "$cur" != "${IMG_TAG[$variant]}" ]; then
            d="$WORK_DIR/$src"
            download_assets "$src" "$d" "$main" "$info"
            uploads+=("$d/$main" "$d/$main.sha256" "$d/$info")
          fi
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
  for k in "${!INFO_TAG_CACHE[@]}"; do
    case "$k" in
      "$latest_release|"*) unset "INFO_TAG_CACHE[$k]" ;;
    esac
  done
  for variant in "${VARIANTS[@]}"; do
    t1=$(release_info_tag "$latest_release" "$(info_asset winstaller "$variant")" || true)
    t2=$(release_info_tag "$latest_release" "$(info_asset linuxstaller "$variant")" || true)
    if [ "$t1" = "${IMG_TAG[$variant]}" ]; then
      TAGS["$variant"]="$t1"
    elif [ "$t2" = "${IMG_TAG[$variant]}" ]; then
      TAGS["$variant"]="$t2"
    else
      TAGS["$variant"]="${t1:-$t2}"
    fi
  done
  write_notes "$NOTES"
  echo "Refreshing notes of $latest_release"
  cat "$NOTES"
  gh release edit "$latest_release" --repo "$REPO" --notes-file "$NOTES"
fi
