#!/usr/bin/env bash
# Windows版をビルドし、自動プレイで動作確認する（Git Bash 用）。結果は Logs/shots/result.txt と画像。
set -u; cd "$(dirname "$0")/.."; ROOT="$(pwd -W)"; mkdir -p Logs
U="${UNITY:-/c/Program Files/Unity/Hub/Editor/6000.6.3f1/Editor/Unity.exe}"
"$U" -batchmode -quit -projectPath "$ROOT" -logFile "$ROOT/Logs/build.log" -executeMethod PacketAdventure.EditorTools.ProjectSetup.BuildWindows >/dev/null 2>&1; code=$?
grep -E "error CS|Shader error|^\[PA\]" Logs/build.log | sort -u; echo "build exit $code"; [ $code = 0 ] || exit $code
rm -rf Logs/shots
timeout 240 Builds/Windows/PacketAdventure.exe -logFile "$ROOT/Logs/play.log" -pa-autoshot "$ROOT/Logs/shots" >/dev/null 2>&1; echo "play exit $?"; cat Logs/shots/result.txt
