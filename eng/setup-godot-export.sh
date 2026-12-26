#!/usr/bin/env bash
# Prepares tests/Tests.Godot's GodotExportTests: packs SkiaGameRendering.Godot and its Core packages, and
# installs this OS's official Godot .NET release template where the editor looks for it.
# Usage: eng/setup-godot-export.sh <godot version, e.g. 4.7.2-stable>
# Sets SKIAGAMERENDERING_GODOT_PACKAGES through GITHUB_ENV; outside CI, export the path it prints.
set -euo pipefail

version=$1
root=$(cd "$(dirname "$0")/.." && pwd)

case "$(uname -s)" in
  Linux)  data="$HOME/.local/share/godot"; templates=(linux_release.x86_64) ;;
  Darwin) data="$HOME/Library/Application Support/Godot"; templates=(macos.zip) ;;
  *)      data="$(cygpath -m "$APPDATA")/Godot"; root=$(cygpath -m "$root")
          templates=(windows_release_x86_64.exe windows_release_x86_64_console.exe) ;;
esac

# The template archive holds every platform (1.2 GB); CI caches the folder with just the extracted ones.
dir="$data/export_templates/${version/-/.}.mono"
if [[ ! -f "$dir/${templates[0]}" ]]; then
  tpz=$(mktemp)
  curl -sSfL --retry 3 -o "$tpz" "https://github.com/godotengine/godot/releases/download/$version/Godot_v${version}_mono_export_templates.tpz"
  mkdir -p "$dir"
  # 7z because Git Bash on Windows has no unzip; GitHub's runners all have 7z.
  7z e -y -o"$dir" "$tpz" "${templates[@]/#/templates/}" > /dev/null
  rm "$tpz"
fi
ls -l "$dir"

# A new version each time, so NuGet's global cache can't serve an earlier pack.
packages="$root/.artifacts/godot-packages"
rm -rf "$packages"
stamp=$(date +%s)
for project in Core.OGL Core.VK Core.D3D12 Core.Metal Godot; do
  dotnet pack "$root/src/SkiaGameRendering.$project/SkiaGameRendering.$project.csproj" -c Release -p:LibraryVersion="0.0.1-ci.$stamp" -o "$packages"
done
echo "SKIAGAMERENDERING_GODOT_PACKAGES=$packages" | tee -a "${GITHUB_ENV:-/dev/null}"
