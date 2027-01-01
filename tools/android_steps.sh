# What the trial does in the app. See android_trial.sh.
grep -E "GL_|Vulkan|OpenGL|Renderer:|Graphics" <(adb logcat -d -v time) | head -20
adb logcat -d -v time | grep -E " [A-Z]/Unity" | head -60
for api in gles30 vulkan; do
  adb shell am force-stop "$id"
  adb logcat -c
  adb shell am start -W -n "$id/com.unity3d.player.UnityPlayerActivity" -e unity "-force-$api" > /dev/null
  sleep 30
  echo "== $api"
  adb logcat -d -v time | grep -E " [A-Z]/Unity" | head -40
  lives "with $api"
  shot "$api"
done
adb shell dumpsys window | grep -iE "mCurrentFocus|InsetsSource.*(status|navigation)" | head
adb shell dumpsys SurfaceFlinger | grep -iE "GLES:" | head -3
