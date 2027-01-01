# What the trial does in the app. See android_trial.sh.
tap 400 575
sleep 3
for i in 1 2 3 4 5 6; do adb shell input keyevent DEL; done
adb shell input text Alex
sleep 3
shot typing
adb shell input keyevent BACK
sleep 4
lives "after typing"
shot typed
for i in 1 2 3; do adb shell input swipe 500 1700 500 500 300; sleep 3; done
shot bottom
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
