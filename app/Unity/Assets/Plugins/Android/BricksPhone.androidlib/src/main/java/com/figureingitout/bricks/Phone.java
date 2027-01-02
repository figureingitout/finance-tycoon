package com.figureingitout.bricks;

import android.app.Activity;
import android.content.ContentResolver;
import android.content.ContentUris;
import android.content.ContentValues;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.database.Cursor;
import android.graphics.Color;
import android.graphics.Insets;
import android.graphics.Rect;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.os.SystemClock;
import android.provider.MediaStore;
import android.provider.Settings;
import android.util.Log;
import android.view.HapticFeedbackConstants;
import android.view.View;
import android.view.Window;
import android.view.WindowInsets;
import android.view.WindowManager;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;

/**
 * Small things that Unity does not offer. What the game decides is in C#, see AndroidPhone.cs.
 * Unity calls all of this from its own thread, never from the one that draws Android's windows.
 */
public final class Phone {
    static final String TAG = "Bricks";
    private static final String FOLDER = Environment.DIRECTORY_DOWNLOADS + "/Bricks and Tickers";
    private static final long MOMENT = 1000;

    private static Activity activity;
    private static volatile float[] edges = new float[5];
    private static volatile boolean reducesMotion;
    private static long askedAt;

    private Phone() { }

    public static void start(Activity game) {
        activity = game;
        game.runOnUiThread(() -> {
            Window window = game.getWindow();
            window.clearFlags(WindowManager.LayoutParams.FLAG_FULLSCREEN);
            window.addFlags(WindowManager.LayoutParams.FLAG_DRAWS_SYSTEM_BAR_BACKGROUNDS); // Unity's theme is an old one, in which the bars are black whatever their color.
            window.setStatusBarColor(Color.TRANSPARENT);
            window.setNavigationBarColor(Color.TRANSPARENT);
            window.setNavigationBarContrastEnforced(false);
            look();
        });
    }

    /**
     * The game fills the whole screen, and its own pages keep clear of the clock, the camera and the bar at the bottom. Unity can either
     * fill the screen or leave the clock visible, so it is told to fill the screen and this brings the clock back, also each time Unity hides it again.
     */
    private static void showBars(Window window, WindowInsets insets) {
        View all = window.getDecorView();
        if (Build.VERSION.SDK_INT >= 30) {
            if (insets.isVisible(WindowInsets.Type.statusBars()) && insets.isVisible(WindowInsets.Type.navigationBars())) return;
            window.setDecorFitsSystemWindows(false);
            if (window.getInsetsController() != null) window.getInsetsController().show(WindowInsets.Type.systemBars());
        } else {
            int wanted = View.SYSTEM_UI_FLAG_LAYOUT_STABLE | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION;
            if (all.getSystemUiVisibility() != wanted) all.setSystemUiVisibility(wanted);
        }
    }

    /** What the clock, the camera and Android's own buttons cover at the left, top, right and bottom, and what the keyboard covers, each as a part of the game's picture from 0 to 1. */
    public static float[] edges() {
        activity.runOnUiThread(Phone::look);
        return edges;
    }

    private static void look() {
        reducesMotion = Settings.Global.getFloat(activity.getContentResolver(), Settings.Global.ANIMATOR_DURATION_SCALE, 1) == 0;
        View all = activity.getWindow().getDecorView(), game = activity.findViewById(android.R.id.content);
        WindowInsets insets = all.getRootWindowInsets();
        if (insets == null || game == null || game.getWidth() == 0 || game.getHeight() == 0) return;
        showBars(activity.getWindow(), insets);
        int left, top, right, bottom, keyboard;
        if (Build.VERSION.SDK_INT >= 30) {
            Insets bars = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
            left = bars.left;
            top = bars.top;
            right = bars.right;
            bottom = bars.bottom;
            keyboard = insets.getInsets(WindowInsets.Type.ime()).bottom;
        } else {
            left = insets.getStableInsetLeft();
            top = insets.getStableInsetTop();
            right = insets.getStableInsetRight();
            bottom = insets.getStableInsetBottom();
            if (insets.getDisplayCutout() != null) {
                left = Math.max(left, insets.getDisplayCutout().getSafeInsetLeft());
                top = Math.max(top, insets.getDisplayCutout().getSafeInsetTop());
                right = Math.max(right, insets.getDisplayCutout().getSafeInsetRight());
                bottom = Math.max(bottom, insets.getDisplayCutout().getSafeInsetBottom());
            }
            keyboard = insets.getSystemWindowInsetBottom();
        }

        // Unity's keyboard belongs to a window of its own. Then only the part of the screen that can be seen tells how high it is.
        Rect seen = new Rect();
        all.getWindowVisibleDisplayFrame(seen);
        int[] place = new int[2];
        all.getLocationOnScreen(place);
        keyboard = Math.max(keyboard, place[1] + all.getHeight() - seen.bottom);
        if (keyboard <= bottom + all.getHeight() / 10) keyboard = 0; // Only Android's own buttons.

        game.getLocationInWindow(place);
        float width = game.getWidth(), height = game.getHeight();
        float under = all.getHeight() - place[1] - height, beside = all.getWidth() - place[0] - width;
        edges = new float[] {
            Math.max(0, left - place[0]) / width, Math.max(0, top - place[1]) / height, Math.max(0, right - beside) / width, Math.max(0, bottom - under) / height, Math.max(0, keyboard - under) / height,
        };
    }

    public static boolean reducesMotion() { return reducesMotion; }

    /** Phones without the hardware, or with this turned off, do nothing. */
    public static void knock() {
        activity.runOnUiThread(() -> activity.getWindow().getDecorView().performHapticFeedback(HapticFeedbackConstants.KEYBOARD_TAP));
    }

    /** What the back button does where there is nothing to go back to. The game stays open, as with Android's own apps. */
    public static void leave() {
        activity.runOnUiThread(() -> activity.moveTaskToBack(true));
    }

    // ---- Files -------------------------------------------------------------------------------------------------------

    /** Opens Android's sheet with everything a picture can be sent to. */
    public static void share(byte[] picture, String words) {
        try {
            write(PictureProvider.file(activity), picture);
        } catch (IOException error) {
            Log.e(TAG, "The picture could not be shared.", error);
            return;
        }
        Uri address = PictureProvider.address(activity);
        Intent send = new Intent(Intent.ACTION_SEND).setType("image/png").putExtra(Intent.EXTRA_STREAM, address).putExtra(Intent.EXTRA_TEXT, words).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
        send.setClipData(android.content.ClipData.newRawUri("", address)); // So that the sheet can show the picture too.
        activity.runOnUiThread(() -> activity.startActivity(Intent.createChooser(send, null)));
    }

    private static void write(File file, byte[] bytes) throws IOException {
        try (FileOutputStream out = new FileOutputStream(file)) {
            out.write(bytes);
        }
    }

    /** Puts a copy of a file into the phone's Downloads folder. One with the same name that the game put there before is replaced. */
    public static boolean handOver(String path) {
        File file = new File(path);
        ContentResolver resolver = activity.getContentResolver();
        Uri place = find(resolver, file.getName());
        boolean isNew = place == null;
        try {
            if (isNew) {
                ContentValues values = new ContentValues();
                values.put(MediaStore.MediaColumns.DISPLAY_NAME, file.getName());
                values.put(MediaStore.MediaColumns.MIME_TYPE, typeOf(file.getName()));
                values.put(MediaStore.MediaColumns.RELATIVE_PATH, FOLDER);
                place = resolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, values);
                if (place == null) return false;
            }
            try (InputStream in = new FileInputStream(file); OutputStream out = resolver.openOutputStream(place, "wt")) {
                copy(in, out, Long.MAX_VALUE);
            }
            return true;
        } catch (IOException | RuntimeException error) {
            Log.e(TAG, "The file could not be handed over.", error);
            if (isNew && place != null) resolver.delete(place, null, null);
            return false;
        }
    }

    private static Uri find(ContentResolver resolver, String name) {
        String[] wanted = { name, FOLDER + "/" };
        try (Cursor found = resolver.query(MediaStore.Downloads.EXTERNAL_CONTENT_URI, new String[] { MediaStore.MediaColumns._ID }, MediaStore.MediaColumns.DISPLAY_NAME + "=? AND " + MediaStore.MediaColumns.RELATIVE_PATH + "=?", wanted, null)) {
            return found != null && found.moveToFirst() ? ContentUris.withAppendedId(MediaStore.Downloads.EXTERNAL_CONTENT_URI, found.getLong(0)) : null;
        }
    }

    private static String typeOf(String name) {
        return name.endsWith(".txt") ? "text/plain" : name.endsWith(".csv") ? "text/csv" : name.endsWith(".json") ? "application/json" : "application/octet-stream";
    }

    static void copy(InputStream in, OutputStream out, long most) throws IOException {
        byte[] some = new byte[1 << 16];
        long all = 0;
        for (int count = in.read(some); count >= 0; count = in.read(some)) {
            all += count;
            if (all > most) throw new IOException("The file is too large.");
            out.write(some, 0, count);
        }
    }

    /** Lets the player pick a file, which is then copied into a folder of the game. */
    public static void pick(String folder) {
        activity.runOnUiThread(() -> activity.startActivity(new Intent(activity, PickActivity.class).putExtra(PickActivity.FOLDER, folder)));
    }

    // ---- Notifications -----------------------------------------------------------------------------------------------

    /** 0 not asked, 1 denied, 2 allowed. */
    public static int mayNotify() {
        if (activity.getSystemService(android.app.NotificationManager.class).areNotificationsEnabled()) return 2;
        if (Build.VERSION.SDK_INT < 33) return 1;
        if (!Notes.store(activity).getBoolean("asked", false)) return 0;
        return SystemClock.elapsedRealtime() - askedAt < MOMENT || !activity.hasWindowFocus() ? 0 : 1; // While Android asks, there is no answer yet.
    }

    public static void ask() {
        if (Build.VERSION.SDK_INT < 33) return;
        askedAt = SystemClock.elapsedRealtime();
        Notes.store(activity).edit().putBoolean("asked", true).apply();
        activity.runOnUiThread(() -> {
            if (activity.checkSelfPermission(android.Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) activity.requestPermissions(new String[] { android.Manifest.permission.POST_NOTIFICATIONS }, 1);
        });
    }

    public static void openSettings() {
        activity.runOnUiThread(() -> activity.startActivity(new Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, activity.getPackageName())));
    }

    /** Around the work that is done when the game is left, which takes a while on a slow phone. */
    public static void beginFinish() { Finish.begin(activity); }
    public static void endFinish() { Finish.end(activity); }

    public static void clearNotes() { Notes.clear(activity); }

    public static void planNotes(long[] at, String[] titles, String[] texts, String[] opens, boolean[] quiet) { Notes.plan(activity, at, titles, texts, opens, quiet); }

    /** What the notification that the player tapped opens, once. Empty if none was tapped. */
    public static String takeOpened() {
        Intent intent = activity.getIntent();
        if (intent == null || !intent.hasExtra(Notes.OPENS)) return "";
        String opens = intent.getStringExtra(Notes.OPENS);
        intent.removeExtra(Notes.OPENS);

        // Android starts the app with the same intent again when it is opened from the list of recent apps.
        return opens == null || (intent.getFlags() & Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY) != 0 ? "" : opens;
    }
}
