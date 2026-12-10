#!/usr/bin/env bash
# Fetches the pinned Endstone core-header dependencies into a stable tree.
# The generated endstone translation unit includes endstone/core/server.h, which in turn
# needs these headers; none of them are exported by the public API.
# Re-entrant: each dependency carries a marker with its pin and is skipped when present.
set -euo pipefail

destination="${1:-$(cd "$(dirname "$0")/.." && pwd)/artifacts/endstone-deps}"
mkdir -p "$destination"

fetch() {
    name="$1"
    pin="$2"
    url="$3"
    validate="$4"
    marker="$destination/$name/.pin"
    if [ -f "$marker" ] && [ "$(cat "$marker")" = "$pin" ]; then
        echo "  $name $pin cached"
        return
    fi
    root="$destination/$name"
    rm -rf "$root"
    mkdir -p "$root"
    archive="$(mktemp "${TMPDIR:-/tmp}/endstone-dep-$name-XXXXXX")"
    case "$url" in *.tar.gz) tarball=1;; *) tarball=;; esac
    # A runner has handed back cleanly-terminated but truncated archives; list the archive
    # first and re-download whenever it does not read back, which a truncation always makes
    # it fail. --retry-all-errors extends curl's retries to those transfers.
    fetched=
    for attempt in 1 2 3; do
        if curl -fsSL --retry 3 --retry-all-errors --max-time 600 -o "$archive" "$url"; then
            if [ -n "$tarball" ] && tar -tzf "$archive" >/dev/null 2>&1; then fetched=1
            elif [ -z "$tarball" ] && unzip -tq "$archive" >/dev/null 2>&1; then fetched=1
            fi
            if [ -n "$fetched" ]; then break; fi
            echo "  $name archive unreadable (attempt $attempt, $(wc -c <"$archive") bytes)"
        else
            echo "  $name download attempt $attempt failed"
        fi
    done
    if [ -z "$fetched" ]; then
        rm -f "$archive"
        echo "downloading $name from $url failed" >&2
        exit 1
    fi
    if [ -n "$tarball" ]; then tar -xzf "$archive" -C "$root"; else unzip -q "$archive" -d "$root"; fi
    rm -f "$archive"
    eval "$validate"
    printf '%s' "$pin" > "$marker"
    echo "  $name $pin fetched"
}

check() {
    if [ ! -e "$1" ]; then
        echo "extract looks incomplete: missing $1" >&2
        exit 1
    fi
}

# boost archives keep one nested version directory. tar.gz over the equally offered .zip:
# smaller, and the stream's gzip CRC makes a damaged transfer fail the listing check.
fetch boost 1.91.0 "https://archives.boost.io/release/1.91.0/source/boost_1_91_0.tar.gz" \
    'check "$root/boost_1_91_0/boost/version.hpp"'
fetch glm 1.0.3 "https://github.com/g-truc/glm/archive/refs/tags/1.0.3.zip" \
    'check "$root/glm-1.0.3/glm/glm.hpp"'
fetch gsl 4.2.2 "https://github.com/microsoft/GSL/archive/refs/tags/v4.2.2.zip" \
    'check "$root/GSL-4.2.2/include/gsl/gsl"'
# entt 3.16 is the pin; the xmake store often carries 4.0.0, which fails the traits asserts.
fetch entt 3.16.0 "https://github.com/skypjack/entt/archive/refs/tags/v3.16.0.zip" \
    'check "$root/entt-3.16.0/src/entt/config/version.h"; grep -q "ENTT_VERSION_MAJOR 3\b" "$root/entt-3.16.0/src/entt/config/version.h"; grep -q "ENTT_VERSION_MINOR 16\b" "$root/entt-3.16.0/src/entt/config/version.h"'
fetch cpptrace 1.0.4 "https://github.com/jeremy-rifkin/cpptrace/archive/refs/tags/v1.0.4.zip" \
    'check "$root/cpptrace-1.0.4/include/cpptrace/cpptrace.hpp"'
fetch concurrentqueue 1.0.4 "https://github.com/cameron314/concurrentqueue/archive/refs/tags/v1.0.4.zip" \
    'check "$root/concurrentqueue-1.0.4/blockingconcurrentqueue.h"; mkdir -p "$root/concurrentqueue-1.0.4/moodycamel"; mv "$root/concurrentqueue-1.0.4/concurrentqueue.h" "$root/concurrentqueue-1.0.4/blockingconcurrentqueue.h" "$root/concurrentqueue-1.0.4/lightweightsemaphore.h" "$root/concurrentqueue-1.0.4/moodycamel/"'
# RakNet joined upstream as a plain source snapshot (headers only; no conan patching).
fetch raknet 1a169895a900c9fc4841c556e16514182b75faf8 \
    "https://codeload.github.com/facebookarchive/RakNet/zip/1a169895a900c9fc4841c556e16514182b75faf8" \
    'check "$root/RakNet-1a169895a900c9fc4841c556e16514182b75faf8/Source/RakNetTypes.h"'

echo "endstone deps are ready in $destination"
