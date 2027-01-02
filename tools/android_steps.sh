# What the trial does in the app. See android_trial.sh.
press "Player" 3
for i in 1 2 3 4 5 6; do adb shell input keyevent DEL; done
adb shell input text Alex
sleep 3
shot typing
adb shell input keyevent BACK
sleep 4
see "Alex"
press_below "Start playing" 15
see "Net worth"

press "Market"
press_below "Sit at your desk" 8
shot desk
adb shell input keyevent BACK
sleep 3
see "All companies together" 8
press "Property"
press "All cities" 6
shot cities
press_below "Philadelphia" 8
shot city
press_below "neighborhood" 10
shot neighborhood
press "News"
see "What is going on"

# The back button leaves the app where there is nothing to go back to. The game is still there afterwards.
adb shell input keyevent BACK
sleep 4
if adb shell dumpsys window | grep mCurrentFocus | grep -q "$id"; then miss "The back button did not leave the app."; fi
open_app 10
press "Profile"
press_below "Settings"
see "Blue and orange"
shot settings
press_below "Notifications"
shot notifications
press "will ask you once" 6
shot ask
press_if "Allow"
see "Tell me about"
press_if "Let time pass" 4
shot allowed
adb shell input keyevent BACK
sleep 3
press_below "Save a copy" 6
shot saved
adb shell 'ls -lR /sdcard/Download' | tee downloads.txt
grep -q Alex downloads.txt || miss "The copy is not in Downloads."
press_below "Check this" 20
shot self-test
see "Self-test passed"

# Closed and opened again, the run is still there.
adb shell input keyevent HOME
sleep 6
adb shell dumpsys alarm | grep -A2 "$id" | head -12
adb shell am force-stop "$id"
open_app 40
see "Your runs"
press_below "Copies"
shot copies
press "Pick a file" 8
shot picker
press_if "Alex"
sleep 4
shot picked
