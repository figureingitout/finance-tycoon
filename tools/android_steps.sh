# What the trial does in the app. See android_trial.sh.
set +eo pipefail
grep -iE "gpu|vulkan|render|gles" emulator.log | head -30
adb logcat -d -v brief | grep "($(printf '%5s' "$(adb shell pidof "$id")"))" | grep -iE "vulkan|EGL|GLES|gralloc|gfxstream|renderer|driver" | sort | uniq -c | sort -rn | head -40
adb shell dumpsys SurfaceFlinger | grep -iE "GLES:" | head -3
for api in gles vulkan; do
  adb shell am force-stop "$id"
  adb logcat -c
  adb shell am start -W -n "$id/com.unity3d.player.UnityPlayerActivity" -e unity "-force-$api" > /dev/null
  sleep 35
  echo "== $api"
  adb logcat -d -v brief | grep "($(printf '%5s' "$(adb shell pidof "$id")"))" | grep -iE "vulkan|EGL|GLES|gralloc|gfxstream|renderer|driver" | sort | uniq -c | sort -rn | head -20
  lives "with $api"
  shot "$api"
done
set -eo pipefail
