package com.figureingitout.bricks;

import android.content.ContentProvider;
import android.content.ContentValues;
import android.content.Context;
import android.database.Cursor;
import android.database.MatrixCursor;
import android.net.Uri;
import android.os.ParcelFileDescriptor;
import android.provider.OpenableColumns;
import java.io.File;
import java.io.FileNotFoundException;

/** Gives out the one picture that was shared last, and nothing else, only to the app that the player chose. */
public final class PictureProvider extends ContentProvider {
    private static final String NAME = "Bricks and Tickers.png";

    static File file(Context context) { return new File(context.getCacheDir(), "shared.png"); }

    static Uri address(Context context) { return Uri.parse("content://" + context.getPackageName() + ".bricks.picture/" + Uri.encode(NAME)); }

    @Override
    public boolean onCreate() { return true; }

    @Override
    public ParcelFileDescriptor openFile(Uri uri, String mode) throws FileNotFoundException {
        if (!"r".equals(mode)) throw new FileNotFoundException("This picture can only be read.");
        return ParcelFileDescriptor.open(file(getContext()), ParcelFileDescriptor.MODE_READ_ONLY);
    }

    @Override
    public String getType(Uri uri) { return "image/png"; }

    @Override
    public Cursor query(Uri uri, String[] columns, String where, String[] values, String order) {
        if (columns == null) columns = new String[] { OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE };
        MatrixCursor answer = new MatrixCursor(columns, 1);
        MatrixCursor.RowBuilder row = answer.newRow();
        for (String column : columns) row.add(OpenableColumns.DISPLAY_NAME.equals(column) ? NAME : OpenableColumns.SIZE.equals(column) ? (Object) file(getContext()).length() : null);
        return answer;
    }

    @Override
    public Uri insert(Uri uri, ContentValues values) { throw new UnsupportedOperationException(); }

    @Override
    public int delete(Uri uri, String where, String[] values) { throw new UnsupportedOperationException(); }

    @Override
    public int update(Uri uri, ContentValues values, String where, String[] more) { throw new UnsupportedOperationException(); }
}
