#!/usr/bin/env bash
# Renders src/PackageAssets/icon.png (the NuGet package icon, 128x128) from src/PackageAssets/icon.svg.
# rsvg-convert runs inside a throwaway Alpine container; nothing is installed on the host.
#   bash scripts/render-icon.sh
set -euo pipefail
assets="$(cd "$(dirname "$0")/../src/PackageAssets" && pwd)"
docker run --rm -v "$assets:/assets" alpine:3.21 sh -c \
  'apk add --no-cache -q rsvg-convert && rsvg-convert -w 128 -h 128 -f png -o /assets/icon.png /assets/icon.svg'
