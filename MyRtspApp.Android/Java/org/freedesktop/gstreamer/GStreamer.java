package org.freedesktop.gstreamer;

import android.content.Context;

public class GStreamer {
    public static void init(Context context) throws Exception {
        nativeInit(context);
    }
    private static native void nativeInit(Context context) throws Exception;
}