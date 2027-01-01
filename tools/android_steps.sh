# What the trial does in the app. See android_trial.sh.
adb shell input swipe 500 1800 500 600 400
sleep 3
tap 500 729
sleep 12
lives "when a run started"
shot run-1
sleep 10
shot run-2
for x in 100 300 500 700 900; do tap $x 935; sleep 5; shot "tab-$x"; done
adb shell input keyevent BACK
sleep 4
shot tab-back
