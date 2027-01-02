package com.figureingitout.bricks;

import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Bundle;
import android.provider.DocumentsContract;
import android.provider.OpenableColumns;
import android.util.Log;
import android.widget.Toast;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;

/** Opens Android's own list of files and copies the one that the player picks into the game's folder. The game looks there when it comes back. */
public final class PickActivity extends Activity {
    static final String FOLDER = "bricks.folder";
    private static final long MOST = 200L << 20;

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        if (state != null) return; // Android made this again, and the list is already open.
        try {
            Uri downloads = DocumentsContract.buildDocumentUri("com.android.externalstorage.documents", "primary:Download"); // Copies are there. Without this, the list may start empty.
            startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("*/*").putExtra(DocumentsContract.EXTRA_INITIAL_URI, downloads), 1);
        } catch (ActivityNotFoundException error) {
            say("This phone has no app for picking files.");
            finish();
        }
    }

    @Override
    protected void onActivityResult(int request, int result, Intent data) {
        if (result == RESULT_OK && data != null && data.getData() != null) take(data.getData());
        finish();
    }

    private void take(Uri from) {
        String name = name(from);
        String end = name.substring(name.lastIndexOf('.') + 1).toLowerCase(java.util.Locale.ROOT);
        if (!end.equals("tycoonsave") && !end.equals("csv") && !end.equals("json")) {
            say("The game cannot use this file.");
            return;
        }
        File to = new File(getIntent().getStringExtra(FOLDER), name), part = new File(getCacheDir(), "picked");
        try (InputStream in = getContentResolver().openInputStream(from); OutputStream out = new FileOutputStream(part)) {
            Phone.copy(in, out, MOST);
        } catch (IOException | RuntimeException error) {
            Log.e(Phone.TAG, "The file could not be copied.", error);
            say("The file could not be copied.");
            part.delete();
            return;
        }
        try (InputStream in = new java.io.FileInputStream(part); OutputStream out = new FileOutputStream(to)) {
            Phone.copy(in, out, MOST);
        } catch (IOException error) {
            Log.e(Phone.TAG, "The file could not be copied.", error);
            say("The file could not be copied. Is the phone full?");
            to.delete();
        }
        part.delete();
    }

    /** The file's own name, without anything that could lead into another folder. */
    private String name(Uri from) {
        String name = "";
        try (Cursor found = getContentResolver().query(from, new String[] { OpenableColumns.DISPLAY_NAME }, null, null, null)) {
            if (found != null && found.moveToFirst() && found.getString(0) != null) name = found.getString(0);
        }
        name = name.replaceAll("[^\\p{L}\\p{N} ._()-]", "_");
        while (name.startsWith(".")) name = name.substring(1);
        return name;
    }

    private void say(String words) { Toast.makeText(this, words, Toast.LENGTH_LONG).show(); }
}
