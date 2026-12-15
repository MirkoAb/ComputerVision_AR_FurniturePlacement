#!/bin/bash
# AR Interior Design (iOS, primary platform): validate + build the Xcode project in batch mode. Logs in this folder.
# Run the Android pipeline (run_pipeline.command) first: it runs setup, validator and all tests.
# Then open Builds/iOS/Xcode/Unity-iPhone.xcodeproj in Xcode, select your team, connect the iPhone, press Run.
CI="$(cd "$(dirname "$0")" && pwd)"; P="$(cd "$CI/../.." && pwd)"
U=/Applications/Unity/Hub/Editor/6000.6.5f1/Unity.app/Contents/MacOS/Unity
S="$CI/status_ios.txt"; : > "$S"
log(){ echo "$(date '+%H:%M:%S') $*" | tee -a "$S"; }
log "project=$P"
[ -x "$U" ] || { log "FATAL unity not found at $U"; log DONE; exit 1; }
[ -d "/Applications/Unity/Hub/Editor/6000.6.5f1/PlaybackEngines/iOSSupport" ] || { log "FATAL iOS Build Support module not installed (Unity Hub > Installs > Add modules)"; log DONE; exit 1; }
[ -e "$P/Temp/UnityLockfile" ] && { log "FATAL project is open in Unity Editor - close it and re-run"; log DONE; exit 1; }
command -v xcodebuild >/dev/null && log "xcode=$(xcodebuild -version 2>/dev/null | head -1)" || log "WARN Xcode not found (needed to install on the iPhone; ARKit plugin 6.6 needs Xcode 26+)"
log "START build_ios"
"$U" -batchmode -projectPath "$P" -buildTarget iOS -executeMethod ARInterior.EditorTools.Setup.IOSBuilder.BuildXcodeBatch -logFile "$CI/build_ios.log"
rc=$?; log "END build_ios exit=$rc"
[ -d "$P/Builds/iOS/Xcode/Unity-iPhone.xcodeproj" ] && log "XCODE PROJECT: $P/Builds/iOS/Xcode/Unity-iPhone.xcodeproj"
log DONE
