#!/usr/bin/env bash
# Wrapper build pour le hook Forge post-edit.
# Permet de lancer `dotnet build -warnaserror` sans spécifier le .sln,
# peu importe le répertoire de travail courant.
set -euo pipefail
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec dotnet build "$SCRIPT_DIR/Forge.sln" -warnaserror "$@"
