#!/bin/bash
# Installs the app on a simulated Android phone, plays a little, and fails if it breaks. Runs on GitHub's computers.
# bash tools/android_trial.sh <app file> <app ID> <folder for pictures>
set -euo pipefail
app=$1 id=$2 pictures=$3
system="system-images;android-${API:-35};google_apis;x86_64"
mkdir -p "$pictures"
export PATH="$ANDROID_HOME/cmdline-tools/latest/bin:$ANDROID_HOME/platform-tools:$ANDROID_HOME/emulator:$PATH"

pip install --quiet --break-system-packages pillow
sudo apt-get update -qq
sudo apt-get install -y -qq tesseract-ocr > /dev/null
echo 'KERNEL=="kvm", GROUP="kvm", MODE="0666", OPTIONS+="static_node=kvm"' | sudo tee /etc/udev/rules.d/99-kvm.rules > /dev/null
sudo udevadm control --reload-rules
sudo udevadm trigger --name-match=kvm
set +o pipefail
yes | sdkmanager --install platform-tools emulator "$system" > /dev/null
set -o pipefail
# Both tools must look for the phone in the same folder, which they do not by themselves on GitHub's computers.
export ANDROID_AVD_HOME="$HOME/.android/avd"
mkdir -p "$ANDROID_AVD_HOME"
df -h "$HOME" | tail -1
echo no | avdmanager create avd -n phone -k "$system" -d pixel_6 --force
emulator -accel-check || true
window=-no-window
if [ "${GPU:-}" = host ]; then
  sudo apt-get install -y -qq xvfb mesa-vulkan-drivers libgl1-mesa-dri libegl1 libpulse0 libxcb-cursor0 libxkbcommon-x11-0 libxcb-xinerama0 > /dev/null
  Xvfb :9 -screen 0 1280x1024x24 +extension GLX > /dev/null 2>&1 &
  export DISPLAY=:9 window=-no-skin
  sleep 2
fi
emulator -avd phone $window -no-audio -no-boot-anim -no-snapshot -memory 6144 -cores 4 -gpu "${GPU:-swiftshader_indirect}" > emulator.log 2>&1 &
phone=$!
trap 'adb emu kill > /dev/null 2>&1 || true' EXIT
for i in $(seq 1 200); do
  if [ "$(timeout 20 adb shell getprop sys.boot_completed 2> /dev/null | tr -d '\r')" = 1 ]; then break; fi
  if [ "$i" = 200 ] || ! kill -0 $phone; then echo "::error::The simulated phone did not start."; tail -60 emulator.log; exit 1; fi
  sleep 3
done
adb shell getprop ro.product.cpu.abilist
adb shell settings put secure immersive_mode_confirmations confirmed
adb shell input keyevent 82
# The simulated phone is slow right after it started. Complaints about its own apps would stand in the way.
adb shell settings put global hide_error_dialogs 1
sleep 20
adb shell pm disable-user --user 0 com.google.android.apps.nexuslauncher || true
sleep 5

# Each picture also goes into the log, small, for whoever can read logs but not downloads.
shot() {
  adb exec-out screencap -p > "$pictures/$1.png"
  python3 -c 'import sys; from PIL import Image; Image.open(sys.argv[1]).convert("RGB").resize((540, 1200)).save("small.jpg", quality=70)' "$pictures/$1.png"
  base64 -w 200 small.jpg | sed "s/^/picture $1 /"
}
size() { adb shell wm size | tail -1 | grep -oE '[0-9]+x[0-9]+'; }
fail() {
  echo "::error::$1"
  shot failed || true
  adb logcat -d -v time > "$pictures/log.txt" || true
  grep -E 'Unity|Bricks|AndroidRuntime|DEBUG|libc' "$pictures/log.txt" | tail -150 || true
  exit 1
}
lives() {
  adb shell pidof "$id" > /dev/null || fail "The app closed by itself $1."
  local front; front=$(adb shell dumpsys window | grep mCurrentFocus | head -1)
  if [[ "$front" == *"Not Responding"* ]]; then
    echo "In front of the app: $front"
    if [[ "$front" == *"$id"* ]]; then fail "The app stopped answering $1."; fi
    tap 500 567 # "Wait"
    sleep 3
  fi
}
# In parts of the screen from 0 to 1000, so that it does not matter how large the phone is.
tap() {
  IFS=x read -r width height <<< "$(size)"
  adb shell input tap $((width * $1 / 1000)) $((height * $2 / 1000))
}

# Steps that did not work are counted, so that one trial shows all of them.
wrong=0
miss() { echo "::error::$1"; wrong=$((wrong + 1)); }
where() {
  adb exec-out screencap -p > now.png
  python3 "$(dirname "$0")/find_words.py" now.png "$1" 2> where.txt
}
# Looks for words on the screen, for a while, and taps them.
press() {
  local at
  for i in 1 2 3 4; do
    if at=$(where "$1"); then adb shell input tap $at; sleep "${2:-5}"; lives "after pressing $1"; return; fi
    sleep 2
  done
  miss "Could not press: $(cat where.txt)"
}
# The same, but the words may be further down the page.
press_below() {
  local at
  for i in $(seq 1 25); do
    if at=$(where "$1") && [ "${at#* }" -gt 250 ] && [ "${at#* }" -lt 2200 ]; then
      sleep 2 # While the page still moves, a tap only stops it.
      at=$(where "$1") || continue
      adb shell input tap $at
      sleep "${2:-5}"
      lives "after pressing $1"
      return
    fi
    adb shell input swipe 500 1700 500 900 700
    sleep 1
  done
  miss "Could not find further down: $(cat where.txt)"
}
# A notification or a page with words that only sometimes stand there.
press_if() { local at; if at=$(where "$1"); then adb shell input tap $at; sleep "${2:-5}"; fi; }
open_app() { adb shell am start -W -n "$id/com.unity3d.player.UnityPlayerActivity" > /dev/null; sleep "$1"; lives "after it was opened again"; }
see() { for i in $(seq 1 "${2:-5}"); do if where "$1" > /dev/null; then return; fi; sleep 2; done; miss "Missing: $(cat where.txt)"; }

"$(ls -d "$ANDROID_HOME"/build-tools/* | tail -1)/apksigner" verify --print-certs "$app" | grep -i "SHA-256"
adb logcat -c
adb install "$app"
adb shell am start -W -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -n "$id/com.unity3d.player.UnityPlayerActivity"
for i in 1 2 3 4; do sleep 15; lives "while it started"; shot "start-$i"; done

# The steps of the trial are in a file of their own, so that they can change without the rest.
source "$(dirname "$0")/android_steps.sh"

adb logcat -d -v time > "$pictures/log.txt"
if grep -E "Unity +\( *[0-9]+\): .*(Exception|Self-test FAILED)|E/AndroidRuntime" "$pictures/log.txt" | head -20 | grep .; then fail "Something in the app went wrong."; fi
if [ "$wrong" -gt 0 ]; then fail "$wrong steps did not work."; fi
echo "Nothing went wrong."
