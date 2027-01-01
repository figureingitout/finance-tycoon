# What the trial does in the app. See android_trial.sh.
press "Player" 3
for i in 1 2 3 4 5 6; do adb shell input keyevent DEL; done
adb shell input text Alex
sleep 3
shot typing
adb shell input keyevent BACK
sleep 4
shot typed
see "Alex"
for i in 1 2 3 4; do adb shell input swipe 500 1700 500 500 300; sleep 2; done; tap 500 782; sleep 15
shot run
for tab in Market Property Companies News Profile; do press "$tab" 8; shot "$tab"; done
adb shell input keyevent BACK
sleep 4
shot tab-back
press "Profile"
press_below "Settings"
shot settings
press_below "Save a copy"
shot saved
adb shell 'find /sdcard/Download -type f | head'
press_below "Check this" 20
shot self-test

# Closed and opened again, the run is still there.
adb shell am force-stop "$id"
adb shell am start -W -n "$id/com.unity3d.player.UnityPlayerActivity"
sleep 40
lives "after it was opened again"
shot again
