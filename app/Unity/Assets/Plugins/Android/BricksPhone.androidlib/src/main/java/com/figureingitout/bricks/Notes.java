package com.figureingitout.bricks;

import android.app.AlarmManager;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.util.Log;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/** Notifications that the phone itself keeps and shows at about their time. Nothing goes over the internet. */
final class Notes {
    static final String OPENS = "bricks.opens", NUMBER = "bricks.number";
    private static final String PLANNED = "planned", LOUD = "alerts", QUIET = "quiet";

    private Notes() { }

    static SharedPreferences store(Context context) { return context.getSharedPreferences("bricks.notes", Context.MODE_PRIVATE); }

    static void plan(Context context, long[] at, String[] titles, String[] texts, String[] opens, boolean[] quiet) {
        clear(context);
        JSONArray all = new JSONArray();
        try {
            for (int i = 0; i < at.length; i++) all.put(new JSONObject().put("at", at[i]).put("title", titles[i]).put("text", texts[i]).put("opens", opens[i]).put("quiet", quiet[i]));
        } catch (JSONException error) {
            throw new IllegalStateException(error);
        }
        store(context).edit().putString(PLANNED, all.toString()).commit(); // The app is being left, so this must not wait.
        setAlarms(context);
    }

    private static JSONArray planned(Context context) {
        try {
            return new JSONArray(store(context).getString(PLANNED, "[]"));
        } catch (JSONException error) {
            Log.e(Phone.TAG, "The planned notifications cannot be read.", error);
            return new JSONArray();
        }
    }

    static void setAlarms(Context context) {
        JSONArray all = planned(context);
        AlarmManager alarms = context.getSystemService(AlarmManager.class);
        for (int i = 0; i < all.length(); i++) {
            long at = all.optJSONObject(i).optLong("at");
            if (at > System.currentTimeMillis()) alarms.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, at, alarm(context, i));
        }
    }

    static void clear(Context context) {
        AlarmManager alarms = context.getSystemService(AlarmManager.class);
        for (int i = 0, count = planned(context).length(); i < count; i++) alarms.cancel(alarm(context, i));
        store(context).edit().remove(PLANNED).commit();
        context.getSystemService(NotificationManager.class).cancelAll();
    }

    private static PendingIntent alarm(Context context, int number) {
        return PendingIntent.getBroadcast(context, number, new Intent(context, NoteReceiver.class).putExtra(NUMBER, number), PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
    }

    static void show(Context context, int number) {
        JSONObject note = planned(context).optJSONObject(number);
        Intent game = context.getPackageManager().getLaunchIntentForPackage(context.getPackageName());
        if (note == null || game == null) return;
        NotificationManager manager = context.getSystemService(NotificationManager.class);
        manager.createNotificationChannel(new NotificationChannel(LOUD, context.getString(R.string.bricks_channel_alerts), NotificationManager.IMPORTANCE_DEFAULT));
        manager.createNotificationChannel(new NotificationChannel(QUIET, context.getString(R.string.bricks_channel_quiet), NotificationManager.IMPORTANCE_LOW));
        PendingIntent tap = PendingIntent.getActivity(context, number, game.putExtra(OPENS, note.optString("opens")), PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        String text = note.optString("text");
        manager.notify(number, new Notification.Builder(context, note.optBoolean("quiet") ? QUIET : LOUD)
            .setSmallIcon(R.drawable.bricks_note).setContentTitle(note.optString("title")).setContentText(text).setStyle(new Notification.BigTextStyle().bigText(text))
            .setWhen(note.optLong("at")).setShowWhen(true).setContentIntent(tap).setAutoCancel(true).build());
    }
}
