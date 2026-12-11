#!/usr/bin/env bash
# Runs Less Rebuff's in-game tests: builds the mod and the test harness, installs both in RimWorld's Mods folder, starts
# RimWorld once per scenario and reports each check. macOS only. See Tests/InGame/README.md.
#   Tests/InGame/run.sh [--headless]
set -euo pipefail

ROOT=$(cd "$(dirname "$0")/../.." && pwd)
RIMWORLD_DIR=${RIMWORLD_DIR:-"$HOME/Library/Application Support/Steam/steamapps/common/RimWorld"}
LOG_DIR=${LOG_DIR:-"$HOME/Library/Application Support/Ludeon Studios/RimWorld by Ludeon Studios/Logs"}
WORK=${LR_TEST_DIR:-"${TMPDIR:-/tmp}/lessrebuff-ingame-tests"}
TIMEOUT=${LR_TEST_TIMEOUT:-300}

# The game's executable, and the DLLs the mod and the harness are built against, which must be that game's.
MANAGED_DIR="$RIMWORLD_DIR/RimWorld.app/Contents/MacOS"
GAME="$MANAGED_DIR/RimWorld"
MODS="$RIMWORLD_DIR/Mods"
MOD_COPY="$MODS/LRTest_LessRebuff"
HARNESS_COPY="$MODS/LRTest_Harness"
BACKUP="$WORK/log-backup"
PARKED="$WORK/parked-mods"
RESULTS="$WORK/results"
# reload and language check the settings file that main leaves, so main runs first.
SCENARIOS=(main reload language)

die() {
  echo "run.sh: $*" >&2
  exit 2
}

# --headless: start the game with no window (-Headless). It draws no UI then, so the settings window checks are skipped.
window_arg=()
for arg in "$@"; do
  case "$arg" in
    --headless) window_arg=(-Headless) ;;
    *) die "unknown option $arg (usage: Tests/InGame/run.sh [--headless])" ;;
  esac
done

[ -x "$GAME" ] || die "RimWorld 1.7 was not found at $GAME; set RIMWORLD_DIR."
[ -d "$MODS" ] || die "RimWorld's Mods folder was not found at $MODS."
[ -d "$LOG_DIR" ] || die "RimWorld's log folder was not found at $LOG_DIR; set LOG_DIR."
# Recent macOS has its own timeout. GNU's, from coreutils, also works; some installs name it gtimeout, as MacPorts does.
TIMEOUT_BIN=$(command -v timeout || command -v gtimeout) ||
  die "timeout was not found. Recent macOS has its own; on older versions, install GNU's: brew install coreutils"
if pgrep -x RimWorld >/dev/null; then
  die "RimWorld is running; quit it first."
fi
for f in "$MOD_COPY" "$HARNESS_COPY"; do
  [ ! -e "$f" ] || die "$f is left from a run that didn't finish. Make sure no run is going, then delete it."
done
[ ! -e "$BACKUP" ] || die "$BACKUP holds RimWorld's logs from a run that didn't finish. Copy them back to $LOG_DIR, then delete it."
[ ! -e "$PARKED" ] || die "$PARKED holds mods moved out of $MODS by a run that didn't finish. Move them back to $MODS, then delete it."

# Any other copy of the mod in Mods, such as the one the build's DeployToRimWorld option makes, has the test copy's
# packageId: the game would load only one of the two and log an error. Those are moved aside for the run.
# A Workshop copy can stay: the game adds _steam to its packageId, finds the local copy first for -mod=, and loads only
# the mods -mod= lists.
to_park=()
for about in "$MODS"/*/About/About.xml; do
  [ -f "$about" ] || continue
  dir=${about%/About/About.xml}
  if LC_ALL=C grep -q -i -E '<packageId>[[:space:]]*githubcreaker\.LessRebuff[[:space:]]*</packageId>' "$about"; then
    to_park+=("${dir##*/}")
  fi
done

echo "Building the mod and the harness"
# The harness references the mod's project, so this builds both, and the property reaches both.
dotnet build "$ROOT/Tests/InGame/Harness" -c Release --disable-build-servers -nologo -v quiet "-p:RimWorldManagedDir=$MANAGED_DIR/"

# Every launch of the game rotates Player.log into Player-prev.log: keep both, and put them back at the end.
mkdir -p "$BACKUP" "$RESULTS"
rm -f "$RESULTS/settings-window.png" "$RESULTS/settings-window-long-texts.png"
for f in Player.log Player-prev.log; do
  if [ -e "$LOG_DIR/$f" ]; then
    cp -p "$LOG_DIR/$f" "$BACKUP/$f"
  fi
done

# Invoked by the EXIT trap below, which shellcheck doesn't see.
# shellcheck disable=SC2329
cleanup() {
  local status=$? restored=1 parked_back=1 f
  rm -rf "$MOD_COPY" "$HARNESS_COPY"
  if [ -d "$PARKED" ]; then
    for f in "$PARKED"/*; do
      [ -e "$f" ] || continue
      if [ -e "$MODS/${f##*/}" ] || ! mv "$f" "$MODS/"; then
        parked_back=0
      fi
    done
    if [ "$parked_back" = 1 ]; then
      rm -f "$PARKED/.DS_Store"
      rmdir "$PARKED" || echo "run.sh: $PARKED isn't empty; check it, then delete it" >&2
    else
      echo "run.sh: couldn't move every mod back to $MODS; the rest are in $PARKED" >&2
      status=1
    fi
  fi
  for f in Player.log Player-prev.log; do
    if [ -e "$BACKUP/$f" ]; then
      cp -p "$BACKUP/$f" "$LOG_DIR/$f" || restored=0
    else
      rm -f "$LOG_DIR/$f"
    fi
  done
  if [ "$restored" = 1 ]; then
    rm -rf "$BACKUP"
  else
    echo "run.sh: couldn't put RimWorld's logs back; they are in $BACKUP" >&2
    status=1
  fi
  exit "$status"
}
trap cleanup EXIT
trap 'exit 130' INT TERM

if [ ${#to_park[@]} -gt 0 ]; then
  mkdir -p "$PARKED"
  for f in "${to_park[@]}"; do
    echo "Moving Mods/$f aside for the run; it goes back afterwards"
    mv "$MODS/$f" "$PARKED/"
  done
fi

# -mod= loads only mods in the Mods folder (and every installed DLC), so both go there.
rsync -a --exclude .DS_Store "$ROOT/Less Rebuff/" "$MOD_COPY/"
mkdir -p "$HARNESS_COPY/Assemblies"
rsync -a --exclude .DS_Store "$ROOT/Tests/InGame/Harness/About/" "$HARNESS_COPY/About/"
cp "$ROOT/Tests/InGame/Harness/bin/LRTestHarness.dll" "$HARNESS_COPY/Assemblies/"

# A throwaway save-data folder: the game's own settings, mod list and saves aren't touched, and main starts with no
# settings file for the mod.
rm -rf "$WORK/savedata"

# Before each launch: a 1280 x 800 window rather than the game's default of full screen, muted, and still running when
# it isn't the front window (without it, a game that loses focus stops loading). No log window on the tests' warnings.
# Dev mode, because otherwise the game logs an error that the window is too small at a Retina display's UI scale.
write_prefs() {
  mkdir -p "$WORK/savedata/Config"
  cat >"$WORK/savedata/Config/Prefs.xml" <<'EOF'
<?xml version="1.0" encoding="utf-8"?>
<PrefsData>
  <volumeMaster>0</volumeMaster>
  <screenWidth>1280</screenWidth>
  <screenHeight>800</screenHeight>
  <fullscreen>False</fullscreen>
  <runInBackground>True</runInBackground>
  <pauseOnLoad>False</pauseOnLoad>
  <automaticPauseMode>Never</automaticPauseMode>
  <pauseOnError>False</pauseOnError>
  <openLogOnWarnings>False</openLogOnWarnings>
  <devMode>True</devMode>
  <langFolderName>English</langFolderName>
  <disableQuickStartCryptoSickness>True</disableQuickStartCryptoSickness>
</PrefsData>
EOF
}

failed=0
for scenario in "${SCENARIOS[@]}"; do
  run_id="$scenario-$$-$RANDOM"
  log_copy="$RESULTS/player-$scenario.log"
  echo
  echo "== $scenario"
  write_prefs
  # -quicktest starts a game as soon as the game has loaded. language starts without it, at the main menu, where the
  # harness changes the language before it starts the game.
  start_arg=(-quicktest)
  if [ "$scenario" = language ]; then
    start_arg=()
  fi
  set +e
  # -NoCrashDialog: a crash ends the game instead of waiting for someone to close a dialog.
  "$TIMEOUT_BIN" -k 10 "$TIMEOUT" "$GAME" ${start_arg[@]+"${start_arg[@]}"} -NoCrashDialog ${window_arg[@]+"${window_arg[@]}"} -savedatafolder="$WORK/savedata" \
    -mod="githubcreaker.LessRebuff,lrtest.harness" -lrtest="$scenario" -lrtestrun="$run_id" -lrtestshots="$RESULTS" \
    >"$RESULTS/stdout-$scenario.txt" 2>&1
  game_status=$?
  set -e
  cp "$LOG_DIR/Player.log" "$log_copy" 2>/dev/null || : >"$log_copy"

  LC_ALL=C grep -a -E '\[LRTEST\] (PASS|FAIL|SKIP) ' "$log_copy" | sed -E 's/^.*\[LRTEST\] //' || true
  # Error records, each starting with a line like "2026-12-11 02:15:14.231 ERROR [Verse] ...". The engine sometimes
  # logs a NullReferenceException from Prefs.UIScale in its first GUI frame, before the game logs its command line and
  # loads any mod: errors before that line are reported but don't fail the run.
  read -r errors early_errors < <(LC_ALL=C awk '
    /^[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9] [0-9:.]+ +INFO \[Verse\] Command line arguments:/ { started = 1 }
    /^[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9] [0-9:.]+ +(ERROR|FATAL|CRITICAL) \[/ { if (started) after++; else before++ }
    END { print after + 0, before + 0 }' "$log_copy")
  result=$(LC_ALL=C grep -a -o -E '\[LRTEST\] RESULT .*' "$log_copy" | tail -n 1 || true)

  problems=()
  if ! LC_ALL=C grep -a -q -F "[LRTEST] start scenario=$scenario run=$run_id" "$log_copy"; then
    problems+=("the log isn't from this launch")
  fi
  if [ "$game_status" = 124 ] || [ "$game_status" = 137 ]; then
    problems+=("the game was stopped after ${TIMEOUT}s")
  elif [ "$game_status" != 0 ]; then
    problems+=("the game exited with status $game_status")
  fi
  case "$result" in
    "[LRTEST] RESULT PASS "*) ;;
    "") problems+=("no RESULT line") ;;
    *) problems+=("${result#\[LRTEST\] }") ;;
  esac
  if [ "$errors" != 0 ]; then
    problems+=("$errors error record(s) in the log")
  fi
  if [ "$early_errors" != 0 ]; then
    echo "note: $early_errors error record(s) from the engine before the game started, not counted"
  fi

  if [ ${#problems[@]} -eq 0 ]; then
    echo "PASSED $scenario: ${result#\[LRTEST\] RESULT PASS }"
  else
    failed=1
    echo "FAILED $scenario: $(IFS=';'; echo "${problems[*]}")"
  fi
done

echo
echo "Logs: $RESULTS"
# main saves two with a window, for a person to look at: as it is, and with texts too long for their space.
if [ -f "$RESULTS/settings-window.png" ]; then
  echo "Screenshots of the settings window: $RESULTS/settings-window.png"
  echo "  and with texts too long for their space: $RESULTS/settings-window-long-texts.png"
fi
exit "$failed"
