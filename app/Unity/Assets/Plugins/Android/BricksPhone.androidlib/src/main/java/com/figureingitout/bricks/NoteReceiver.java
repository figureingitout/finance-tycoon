package com.figureingitout.bricks;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;

/** Android calls this when a notification is due and after the phone was restarted. */
public final class NoteReceiver extends BroadcastReceiver {
    @Override
    public void onReceive(Context context, Intent intent) {
        if (Intent.ACTION_BOOT_COMPLETED.equals(intent.getAction())) Notes.setAlarms(context);
        else Notes.show(context, intent.getIntExtra(Notes.NUMBER, -1));
    }
}
