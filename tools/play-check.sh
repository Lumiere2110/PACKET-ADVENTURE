#!/usr/bin/env bash
# Windows版をビルドし、自動プレイで動作確認する（Git Bash 用）。結果は Logs/shots/result.txt と画像。 ビルドもゲームも見えないデスクトップで動く（run-hidden.ps1）ので、画面もマウスも奪わない。--skip-build で確認だけ。
set -u; cd "$(dirname "$0")/.."; ROOT="$(pwd -W)"; mkdir -p Logs
U="${UNITY:-/c/Program Files/Unity/Hub/Editor/6000.6.3f1/Editor/Unity.exe}"
if [ "${1:-}" != "--skip-build" ]; then
  powershell -NoProfile -ExecutionPolicy Bypass -File tools/run-hidden.ps1 1800 "$U" -batchmode -quit -projectPath "$ROOT" -logFile "$ROOT/Logs/build.log" -executeMethod PacketAdventure.EditorTools.ProjectSetup.BuildWindows >/dev/null; code=$?
  grep -E "error CS|Shader error|^\[PA\]" Logs/build.log | sort -u; echo "build exit $code"; [ $code = 0 ] || exit $code
fi
rm -rf Logs/shots
powershell -NoProfile -ExecutionPolicy Bypass -File tools/run-hidden.ps1 240 Builds/Windows/PacketAdventure.exe -logFile "$ROOT/Logs/play.log" -pa-autoshot "$ROOT/Logs/shots" >/dev/null; echo "play exit $?"; cat Logs/shots/result.txt
