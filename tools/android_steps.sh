# What the trial does in the app. See android_trial.sh.
tap 400 575
sleep 3
adb shell input keyevent --longpress DEL DEL DEL DEL DEL DEL
adb shell input text Alex
sleep 2
shot typing
adb shell input keyevent BACK
sleep 3
lives "after typing"
shot typed
for i in 1 2 3; do
  adb shell input swipe 500 1800 500 600 400
  sleep 3
  shot "down-$i"
done
