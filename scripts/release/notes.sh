#!/usr/bin/env bash
# Release notes live in CHANGELOG.md, one section per version. This drafts a section from the
# conventional commits since the previous v* tag, adds it for editing, and prints it back.
#
#   scripts/release/notes.sh draft 0.2.0   # print a section drafted from the commits
#   scripts/release/notes.sh add 0.2.0     # add that draft to the top of CHANGELOG.md, to edit
#   scripts/release/notes.sh show 0.2.0    # print CHANGELOG.md's section, as the release uses it
#
# The version may be given with or without the leading v. In a draft, feat, fix and perf
# commits become Features, Fixes and Performance, grouped into areas by their scope, and a `!`
# after the type also lists the commit under Breaking changes. Commits that do not follow the
# convention are listed under Other changes; chore, docs, ci, build, test, refactor, style and
# revert commits are left out, since they do not change what users get. Parchment's
# tool/release_notes.sh works the same way with its own areas.
set -euo pipefail

cd "$(dirname "$0")/../.."

changelog=CHANGELOG.md

usage() {
  echo "Usage: scripts/release/notes.sh draft|add|show <version>" >&2
  exit 1
}

if (( $# != 2 )); then
  usage
fi
command="$1"
version="${2#v}"
tag="v$version"

# Scopes are many and small, so they are gathered into a few areas. A scope missing here gets
# its own heading rather than being dropped. Layer scopes such as frontend and backend say
# nothing about what changed for users, so they count as unscoped. Scopes for the development
# setup are left out, like chore commits.
area_order=("Music and media" "Files and documents" "Notes" "Home, settings and admin" "Background work" "Installer")
area_of() {
  case "$1" in
    player | queue | playback | lyrics | playlist | playlists | media | media-metadata | transpilation | \
      essentia | audio-analysis | autotagging | streaming | preview | previews | gallery | stats | on-repeat-section)
      echo "Music and media" ;;
    files | uploads | storage | directories | documents | document-text | tags | tagging | policies | \
      share-link | "shared link" | search | frontend-search | encryption | copy | content | mime)
      echo "Files and documents" ;;
    notes | links) echo "Notes" ;;
    home | admin | admin-monitoring | monitoring | onboarding | onboaring | onbarding | settings | auth | theme)
      echo "Home, settings and admin" ;;
    jobs | messaging | outbox | backfill) echo "Background work" ;;
    builder | compose | nginx) echo "Installer" ;;
    dev | local | tests | home-tests | skills | scripts) echo "" ;;
    "" | frontend | backend | api) echo "General" ;;
    *) echo "${1^}" ;;
  esac
}

draft() {
  local to=HEAD
  if git rev-parse -q --verify "refs/tags/$tag" > /dev/null; then
    to="$tag"
  fi
  local previous
  previous="$(git describe --tags --abbrev=0 --match 'v*' "$to^" 2> /dev/null || true)"

  local repo="${GITHUB_REPOSITORY:-}"
  if [[ -z "$repo" ]]; then
    repo="$(git remote get-url origin | sed -E 's#^(git@github\.com:|https://github\.com/)##; s#\.git$##')"
  fi

  # Without an earlier release the whole history would be listed, thousands of commits.
  if [[ -z "$previous" ]]; then
    printf '_No earlier release to draft from. Write this section by hand._\n\n'
    printf '**Full Changelog**: https://github.com/%s/commits/%s\n' "$repo" "$tag"
    return
  fi

  local -A entries=()
  local -A seen_areas=()
  local breaking="" other=""
  local pattern='^([a-z]+)(\(([^)]+)\))?(!)?: (.+)$'
  local subject type scope bang summary section area

  while IFS= read -r subject; do
    if [[ ! "$subject" =~ $pattern ]]; then
      other+="- ${subject^}"$'\n'
      continue
    fi

    type="${BASH_REMATCH[1]}"
    scope="${BASH_REMATCH[3]}"
    bang="${BASH_REMATCH[4]}"
    summary="${BASH_REMATCH[5]^}"

    case "$type" in
      feat) section="Features" ;;
      fix) section="Fixes" ;;
      perf) section="Performance" ;;
      *) continue ;;
    esac

    area="$(area_of "$scope")"
    if [[ -z "$area" ]]; then
      continue
    fi
    entries["$section|$area"]+="- $summary"$'\n'
    seen_areas["$area"]=1
    if [[ -n "$bang" ]]; then
      breaking+="- **$area:** $summary"$'\n'
    fi
  done < <(git log --reverse --no-merges --format=%s "$previous..$to")

  # The fixed areas first, then any others alphabetically, with unscoped commits last.
  local areas=()
  for area in "${area_order[@]}"; do
    if [[ -n "${seen_areas[$area]:-}" ]]; then
      areas+=("$area")
    fi
  done
  while IFS= read -r area; do
    if [[ -n "$area" ]]; then
      areas+=("$area")
    fi
  done < <(
    for area in "${!seen_areas[@]}"; do
      local known=false listed
      for listed in "${area_order[@]}" General; do
        if [[ "$area" == "$listed" ]]; then
          known=true
        fi
      done
      if [[ "$known" == false ]]; then
        echo "$area"
      fi
    done | sort
  )
  if [[ -n "${seen_areas[General]:-}" ]]; then
    areas+=("General")
  fi

  if [[ -n "$breaking" ]]; then
    printf '### Breaking changes\n\n%s\n' "$breaking"
  fi

  local printed list
  for section in Features Fixes Performance; do
    printed=false
    for area in "${areas[@]}"; do
      list="${entries["$section|$area"]:-}"
      if [[ -z "$list" ]]; then
        continue
      fi
      if [[ "$printed" == false ]]; then
        printf '### %s\n\n' "$section"
        printed=true
      fi
      printf '#### %s\n\n%s\n' "$area" "$list"
    done
  done

  if [[ -n "$other" ]]; then
    printf '### Other changes\n\n%s\n' "$other"
  fi

  printf '**Full Changelog**: https://github.com/%s/compare/%s...%s\n' "$repo" "$previous" "$tag"
}

# Prints the body under "## <version>", without its heading, up to the next version.
show() {
  awk -v version="$version" '
    /^## / {
      if (inside) exit
      split($0, words, " ")
      inside = (words[2] == version)
      next
    }
    inside { lines[++count] = $0 }
    END {
      first = 1
      while (first <= count && lines[first] ~ /^[[:space:]]*$/) first++
      last = count
      while (last >= first && lines[last] ~ /^[[:space:]]*$/) last--
      for (i = first; i <= last; i++) print lines[i]
      if (last < first) exit 1
    }
  ' "$changelog"
}

add() {
  if show > /dev/null 2>&1; then
    echo "$changelog already has a section for $version; edit it there" >&2
    exit 1
  fi

  local section
  section="$(printf '## %s - %s\n\n' "$version" "$(date +%Y-%m-%d)"; draft)"

  # The new section goes above the newest one, below the file's title and any introduction.
  # It reaches awk through the environment, since -v would turn backslashes into escapes.
  local updated
  updated="$(SECTION="$section" awk '
    !added && /^## / { print ENVIRON["SECTION"]; print ""; added = 1 }
    { print }
    END { if (!added) { print ""; print ENVIRON["SECTION"] } }
  ' "$changelog")"
  printf '%s\n' "$updated" > "$changelog"
  echo "Added $version to $changelog; edit it, then commit it before releasing"
}

case "$command" in
  draft) draft ;;
  add) add ;;
  show)
    if ! show; then
      echo "$changelog has no section for $version; run: scripts/release/notes.sh add $version" >&2
      exit 1
    fi
    ;;
  *) usage ;;
esac
