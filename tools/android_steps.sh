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

# Closed and opened again, the run is still there.
adb shell input keyevent HOME
sleep 6
# A day later, the phone must have shown a notification. The simulated phone is slow, so it may take a while until they are planned.
for i in $(seq 1 30); do
  adb shell dumpsys alarm > alarms.txt || true
  if grep -q "Alarm{.*$id" alarms.txt; then break; fi
  sleep 4
done
echo "Looked $i times."
grep -A3 "Alarm{.*$id" alarms.txt | head -12 || miss "No notification is planned."
adb shell dumpsys activity processes | grep -iE "$id.*(frozen|cch|prev)|isFrozen=true" | head -4 || true
adb root > /dev/null || true
sleep 6
adb shell settings put global auto_time 0
adb shell "date @$(($(date +%s) + 190000))" || miss "The date could not be changed."
sleep 25
adb shell dumpsys notification --noredact > notes.txt || true
grep -A40 "NotificationRecord.*$id" notes.txt | grep -E "NotificationRecord|android.title|android.text" | head -6 || miss "There was no notification."
adb shell cmd statusbar expand-notifications
sleep 4
shot notification
adb shell cmd statusbar collapse
adb shell am force-stop "$id"
open_app 40
see "Your runs"
press_below "Copies"
shot copies
press "Tap to add" 10
shot added
see "Alex, $"
# The same with Android's own list of files, which opens in Downloads.
press_below "Copies"
adb shell input tap 540 2222 # Pick a file. Dark letters on yellow are hard to find.
sleep 8
shot picker
press "Bricks and" 4
press "Alex" 8
shot picked
see "Copies"
adb shell input keyevent BACK
sleep 3

# Last, because this takes minutes on a simulated phone, and the game cannot do anything else meanwhile.
adb shell am force-stop "$id"
open_app 40
press_below "Open" 15
shot opened
adb shell input tap 540 2268 # Done, below what happened in the two days. Dark letters on yellow again.
sleep 4
press "Profile"
press_below "Settings"
press_below "Check this" 1
# The message stays for a few seconds only, so the picture is taken as soon as the app's log has the result.
for i in $(seq 1 300); do
  adb logcat -d -s Unity:I > check.txt || true
  if grep -q "Self-test" check.txt; then break; fi
  sleep 2
done
shot self-test
grep -A3 "Self-test" check.txt | head -5 || true
grep -q "Self-test passed" check.txt || miss "The phone check did not pass."
