#!/bin/bash
# AR Interior Design: setup -> validate -> EditMode -> PlayMode -> APK (batch mode). Logs in this folder.
CI="$(cd "$(dirname "$0")" && pwd)"; P="$(cd "$CI/../.." && pwd)"
U=/Applications/Unity/Hub/Editor/6000.6.5f1/Unity.app/Contents/MacOS/Unity
S="$CI/status.txt"; : > "$S"
log(){ echo "$(date '+%H:%M:%S') $*" | tee -a "$S"; }
log "project=$P"
[ -x "$U" ] || { log "FATAL unity not found at $U"; ls /Applications/Unity/Hub/Editor >> "$S" 2>&1; log DONE; exit 1; }
[ -e "$P/Temp/UnityLockfile" ] && { log "FATAL project is open in Unity Editor - close it and re-run"; log DONE; exit 1; }
run(){ name=$1; shift; log "START $name"; "$U" -batchmode -projectPath "$P" -buildTarget Android "$@" -logFile "$CI/$name.log"; rc=$?; log "END $name exit=$rc"; return $rc; }
run setup -executeMethod ARInterior.EditorTools.Setup.ProjectSetupWizard.RunFullSetupBatch || { log "STOP setup failed"; log DONE; exit 1; }
run validate -executeMethod ARInterior.EditorTools.Setup.ProjectValidator.ValidateBatch; V=$?
run editmode -runTests -testPlatform EditMode -assemblyNames ARInterior.Tests.EditMode -testResults "$CI/editmode.xml"; E=$?
run playmode -runTests -testPlatform PlayMode -assemblyNames ARInterior.Tests.PlayMode -testResults "$CI/playmode.xml"; M=$?
if [ $V -eq 0 ] && [ $E -eq 0 ] && [ $M -eq 0 ]; then
  run build -executeMethod ARInterior.EditorTools.Setup.AndroidBuilder.BuildApkBatch
  ls -l "$P/Builds/Android/" >> "$S" 2>&1; shasum -a 256 "$P/Builds/Android/ARInteriorDesign.apk" >> "$S" 2>&1
else log "SKIP build: checks failed (validate=$V editmode=$E playmode=$M)"; fi
log DONE
