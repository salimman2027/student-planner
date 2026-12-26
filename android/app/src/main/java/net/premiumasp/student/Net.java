package net.premiumasp.student;

import android.content.Context;
import android.content.SharedPreferences;
import android.webkit.CookieManager;
import java.io.*;
import java.net.HttpURLConnection;
import java.net.URL;

/** اتصال بسيط بالسيرفر بنفس جلسة الدخول بتاعة الصفحة. */
class Net {
    static final String BASE = "https://student-planner.premiumasp.net/";
    static class Res { int code; String body = ""; }

    static SharedPreferences prefs(Context c) { return c.getSharedPreferences("sp", Context.MODE_PRIVATE); }

    static Res call(String path, String json) throws IOException {
        String ck = CookieManager.getInstance().getCookie(BASE);
        Res r = new Res();
        if (ck == null || !ck.contains("sp_session=")) { r.code = 401; return r; }
        HttpURLConnection c = (HttpURLConnection) new URL(BASE + "api/" + path).openConnection();
        try {
            c.setConnectTimeout(15000); c.setReadTimeout(path.contains("wait=") ? 40000 : 15000); c.setInstanceFollowRedirects(false);
            c.setRequestProperty("Cookie", ck);
            if (json != null) {
                c.setRequestMethod("POST"); c.setDoOutput(true); c.setRequestProperty("Content-Type", "application/json");
                try (OutputStream o = c.getOutputStream()) { o.write(json.getBytes("UTF-8")); }
            }
            r.code = c.getResponseCode();
            InputStream in = r.code < 400 ? c.getInputStream() : c.getErrorStream();
            if (in != null) try (InputStream i = in) {
                ByteArrayOutputStream b = new ByteArrayOutputStream(); byte[] buf = new byte[8192]; int n;
                while ((n = i.read(buf)) > 0) b.write(buf, 0, n);
                r.body = b.toString("UTF-8");
            }
            return r;
        } finally { c.disconnect(); }
    }
}
