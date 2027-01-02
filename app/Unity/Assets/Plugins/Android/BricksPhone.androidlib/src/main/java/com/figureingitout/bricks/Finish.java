package com.figureingitout.bricks;

import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.os.IBinder;
import android.util.Log;

/** Does nothing itself. While it runs, Android lets the game finish what it does when it is left, and does not stop it after a few seconds. */
public final class Finish extends Service {
    static void begin(Context context) {
        try {
            context.startService(new Intent(context, Finish.class));
        } catch (IllegalStateException error) {
            Log.w(Phone.TAG, "Android gives the game no more time.", error); // It was already in the background for a while.
        }
    }

    static void end(Context context) { context.stopService(new Intent(context, Finish.class)); }

    @Override
    public int onStartCommand(Intent intent, int flags, int number) { return START_NOT_STICKY; }

    @Override
    public IBinder onBind(Intent intent) { return null; }
}
