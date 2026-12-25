#!/usr/bin/env bash
# Builds/WebGL を gh-pages ブランチへ出す（Git Bash 用）。https://lumiere2110.github.io/PACKET-ADVENTURE/
# ファイル名はハッシュ。古い index.html がブラウザに残っていても起動できるよう、1つ前の版の Build/ も残す。
set -eu; cd "$(dirname "$0")/.."; SRC="$PWD/Builds/WebGL"; [ -f "$SRC/index.html" ]
URL="$(git remote get-url origin)"; NAME="$(git config user.name)"; MAIL="$(git config user.email)"; W="$(mktemp -d)"; trap 'rm -rf "$W"' EXIT
if git ls-remote --exit-code origin gh-pages >/dev/null; then git clone -q --depth 1 -b gh-pages "$URL" "$W/p"; else git init -q -b gh-pages "$W/p"; git -C "$W/p" remote add origin "$URL"; fi
cd "$W/p"
keep="$( { [ -f index.html ] && grep -oE '[0-9a-f]{32}\.[a-z.]+' index.html; ls "$SRC/Build"; } | sort -u || true)"
mkdir -p Build; for f in Build/*; do [ -e "$f" ] && ! grep -qxF "$(basename "$f")" <<<"$keep" && rm "$f"; done
cp -r "$SRC/." .; touch .nojekyll; git add -A
git -c user.name="$NAME" -c user.email="$MAIL" commit -qm "ブラウザ版を更新" && git push -q origin gh-pages; ls -l Build
