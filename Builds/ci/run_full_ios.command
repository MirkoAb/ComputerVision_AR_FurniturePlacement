#!/bin/bash
# AR Interior Design (iOS only): setup -> validate -> EditMode -> PlayMode -> Xcode project (batch mode, no APK).
# Logs in this folder; summary in status_ios.txt. Then open Builds/iOS/Xcode/Unity-iPhone.xcodeproj in Xcode.
CI="$(cd "$(dirname "$0")" && pwd)"; P="$(cd "$CI/../.." && pwd)"
U=/Applications/Unity/Hub/Editor/6000.6.5f1/Unity.app/Contents/MacOS/Unity
S="$CI/status_ios.txt"; : > "$S"
log(){ echo "$(date '+%H:%M:%S') $*" | tee -a "$S"; }
log "project=$P"
[ -x "$U" ] || { log "FATAL unity not found at $U"; log DONE; exit 1; }
[ -d "/Applications/Unity/Hub/Editor/6000.6.5f1/PlaybackEngines/iOSSupport" ] || { log "FATAL iOS Build Support module not installed (Unity Hub > Installs > Add modules)"; log DONE; exit 1; }
[ -e "$P/Temp/UnityLockfile" ] && { log "FATAL project is open in Unity Editor - close it and re-run"; log DONE; exit 1; }
command -v xcodebuild >/dev/null && log "xcode=$(xcodebuild -version 2>/dev/null | head -1)" || log "WARN Xcode not found"
run(){ name=$1; shift; log "START $name"; "$U" -batchmode -projectPath "$P" -buildTarget iOS "$@" -logFile "$CI/$name.log"; rc=$?; log "END $name exit=$rc"; return $rc; }
run setup -executeMethod ARInterior.EditorTools.Setup.ProjectSetupWizard.RunFullSetupBatch || { log "STOP setup failed"; log DONE; exit 1; }
run validate -executeMethod ARInterior.EditorTools.Setup.ProjectValidator.ValidateBatch; V=$?
run editmode -runTests -testPlatform EditMode -assemblyNames ARInterior.Tests.EditMode -testResults "$CI/editmode.xml"; E=$?
run playmode -runTests -testPlatform PlayMode -assemblyNames ARInterior.Tests.PlayMode -testResults "$CI/playmode.xml"; M=$?
if [ $V -eq 0 ] && [ $E -eq 0 ] && [ $M -eq 0 ]; then
  run build_ios -executeMethod ARInterior.EditorTools.Setup.IOSBuilder.BuildXcodeBatch
  [ -d "$P/Builds/iOS/Xcode/Unity-iPhone.xcodeproj" ] && log "XCODE PROJECT: $P/Builds/iOS/Xcode/Unity-iPhone.xcodeproj"
else log "SKIP build_ios: checks failed (validate=$V editmode=$E playmode=$M)"; fi
log DONE
