# What the trial does in the app. See android_trial.sh.
adb shell input keyevent BACK
sleep 3
lives "after the back button"
shot back
