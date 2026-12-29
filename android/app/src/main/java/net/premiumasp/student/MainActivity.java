package net.premiumasp.student;

import android.Manifest;
import android.app.Activity;
import android.app.NotificationManager;
import android.content.*;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.net.Uri;
import android.os.*;
import android.provider.Settings;
import android.speech.RecognizerIntent;
import android.webkit.*;
import android.widget.Toast;
import java.lang.ref.WeakReference;
import java.util.*;

public class MainActivity extends Activity {
    static WeakReference<MainActivity> self = new WeakReference<>(null);
    static final int P_OUT = 1, P_WATCH = 2, P_GEO = 3, P_MIC = 4, A_FILE = 10, A_SPEAK = 11;
    WebView web; ValueCallback<Uri[]> chooser; Uri camUri; GeolocationPermissions.Callback geo; PermissionRequest mic; String geoOrigin;

    static void changed() {
        MainActivity a = self.get();
        if (a != null) a.runOnUiThread(() -> a.web.evaluateJavascript("window.nativeChanged&&nativeChanged()", null));
    }
    static boolean ours(Uri u) { return "https".equals(u.getScheme()) && Uri.parse(Net.BASE).getHost().equals(u.getHost()); }
    boolean has(String p) { return checkSelfPermission(p) == PackageManager.PERMISSION_GRANTED; }
    void toast(String t) { Toast.makeText(this, t, Toast.LENGTH_LONG).show(); }

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        self = new WeakReference<>(this); L.init(this);
        getWindow().setStatusBarColor(Color.parseColor("#1b1f4b"));
        web = new WebView(this); setContentView(web);
        WebSettings s = web.getSettings();
        s.setJavaScriptEnabled(true); s.setDomStorageEnabled(true); s.setGeolocationEnabled(true); s.setMediaPlaybackRequiresUserGesture(false);
        s.setAllowFileAccess(false);
        s.setTextZoom(Math.max(85, Math.min(120, Math.round(getResources().getConfiguration().fontScale * 100))));
        web.setWebViewClient(new WebViewClient() {
            // الصفحات بتاعتنا بس جوه التطبيق، وأي لينك تاني (خرائط، واتس، اتصال) بيفتح بره
            @Override public boolean shouldOverrideUrlLoading(WebView v, WebResourceRequest r) {
                Uri u = r.getUrl();
                if (ours(u)) return false;
                if (Arrays.asList("https", "http", "tel").contains(u.getScheme()))
                    try { startActivity(new Intent("tel".equals(u.getScheme()) ? Intent.ACTION_DIAL : Intent.ACTION_VIEW, u)); } catch (Exception e) { toast(L.t("مفيش برنامج يفتح اللينك ده")); }
                return true;
            }
            @Override public void onPageFinished(WebView v, String u) { CookieManager.getInstance().flush(); }
            @Override public void onReceivedError(WebView v, WebResourceRequest r, WebResourceError e) {
                if (r.isForMainFrame()) v.loadDataWithBaseURL(null, "<html dir=rtl><meta name=viewport content='width=device-width'><body style='font-family:sans-serif;text-align:center;padding:40px 20px'><h2>النت فاصل</h2><p>بص على النت وجرب تاني.</p><p><a style='font-size:20px' href='" + Net.BASE + "'>جرب تاني</a></p><p><a style='font-size:20px;color:#b00020' href='tel:122'>كلّم النجدة 122</a></p></body></html>", "text/html", "utf-8", null);
            }
        });
        web.setWebChromeClient(new WebChromeClient() {
            @Override public void onGeolocationPermissionsShowPrompt(String o, GeolocationPermissions.Callback cb) {
                if (!ours(Uri.parse(o))) { cb.invoke(o, false, false); return; }
                if (has(Manifest.permission.ACCESS_FINE_LOCATION) || has(Manifest.permission.ACCESS_COARSE_LOCATION)) { cb.invoke(o, true, false); return; }
                geo = cb; geoOrigin = o;
                requestPermissions(new String[]{Manifest.permission.ACCESS_FINE_LOCATION, Manifest.permission.ACCESS_COARSE_LOCATION}, P_GEO);
            }
            @Override public void onPermissionRequest(PermissionRequest r) { runOnUiThread(() -> {
                if (!ours(r.getOrigin()) || !Arrays.equals(r.getResources(), new String[]{PermissionRequest.RESOURCE_AUDIO_CAPTURE})) { r.deny(); return; }
                if (has(Manifest.permission.RECORD_AUDIO)) { r.grant(r.getResources()); return; }
                mic = r; requestPermissions(new String[]{Manifest.permission.RECORD_AUDIO}, P_MIC);
            }); }
            @Override public boolean onShowFileChooser(WebView v, ValueCallback<Uri[]> cb, FileChooserParams p) {
                if (chooser != null) chooser.onReceiveValue(null);
                chooser = cb; camUri = null;
                Intent cam = null;
                String[] acc = p.getAcceptTypes();
                boolean audio = acc != null && acc.length > 0 && acc[0] != null && acc[0].startsWith("audio");
                if (!audio) try {
                    java.io.File f = new java.io.File(PhotoProvider.dir(MainActivity.this), "cam_" + System.currentTimeMillis() + ".jpg");
                    camUri = Uri.parse("content://" + PhotoProvider.AUTH + "/" + f.getName());
                    cam = new Intent(android.provider.MediaStore.ACTION_IMAGE_CAPTURE).putExtra(android.provider.MediaStore.EXTRA_OUTPUT, camUri).addFlags(Intent.FLAG_GRANT_WRITE_URI_PERMISSION | Intent.FLAG_GRANT_READ_URI_PERMISSION);
                    cam.setClipData(ClipData.newRawUri("photo", camUri));
                } catch (Exception ignored) {}
                try {
                    if (p.isCaptureEnabled() && cam != null) try { startActivityForResult(cam, A_FILE); return true; } catch (ActivityNotFoundException ignored) {}
                    Intent pick = new Intent(Intent.ACTION_GET_CONTENT).setType(audio ? "audio/*" : "image/*").addCategory(Intent.CATEGORY_OPENABLE);
                    Intent ch = Intent.createChooser(pick, audio ? L.t("اختار ملف صوت") : L.t("اختار صورة"));
                    if (cam != null) ch.putExtra(Intent.EXTRA_INITIAL_INTENTS, new Intent[]{cam});
                    startActivityForResult(ch, A_FILE); return true;
                } catch (Exception e) { chooser = null; return false; }
            }
        });
        web.addJavascriptInterface(new Bridge(), "SPNative");
        web.loadUrl(Net.BASE);
        if (Net.prefs(this).getBoolean("watch", false) && !WatchService.running) startWatch();
    }

    class Bridge {
        // وضع مشاهدة الفيديوهات: زرار الرجوع ما يشتغلش، والشاشة تتثبّت (Screen pinning) لحد ما الباسورد يتكتب
        @JavascriptInterface public void kiosk(boolean on) { runOnUiThread(() -> { kioskOn = on; try { if (on) startLockTask(); else stopLockTask(); } catch (Exception ignored) {} getWindow().getDecorView().setSystemUiVisibility(on ? (android.view.View.SYSTEM_UI_FLAG_FULLSCREEN | android.view.View.SYSTEM_UI_FLAG_HIDE_NAVIGATION | android.view.View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY) : 0); }); }
        @JavascriptInterface public boolean isOut() { return OutService.running; }
        @JavascriptInterface public String lastSent() { return OutService.running ? "" + Net.prefs(MainActivity.this).getLong("sent", 0) : "0"; }
        @JavascriptInterface public void startOut() { runOnUiThread(() -> {
            List<String> n = new ArrayList<>();
            if (!has(Manifest.permission.ACCESS_FINE_LOCATION)) { n.add(Manifest.permission.ACCESS_FINE_LOCATION); n.add(Manifest.permission.ACCESS_COARSE_LOCATION); }
            if (Build.VERSION.SDK_INT >= 33 && !has(Manifest.permission.POST_NOTIFICATIONS)) n.add(Manifest.permission.POST_NOTIFICATIONS);
            if (n.isEmpty()) startOutNow(); else requestPermissions(n.toArray(new String[0]), P_OUT);
        }); }
        @JavascriptInterface public void stopOut() { runOnUiThread(() -> { try { start(new Intent(MainActivity.this, OutService.class).setAction(OutService.HOME)); } catch (Exception ignored) {} }); }
        @JavascriptInterface public boolean watching() { return Net.prefs(MainActivity.this).getBoolean("watch", false); }
        @JavascriptInterface public void watchKid(boolean on) { setWatch(on, true); }
        @JavascriptInterface public void watchAdmin(boolean on) { Net.prefs(MainActivity.this).edit().putBoolean("boss", on).apply(); setWatch(on, false); }
        @JavascriptInterface public void watch(boolean on) { setWatch(on, false); }
        void setWatch(boolean on, boolean kid) { runOnUiThread(() -> {
            Net.prefs(MainActivity.this).edit().putBoolean("kid", kid).apply();
            if (!on) { Net.prefs(MainActivity.this).edit().putBoolean("watch", false).remove("alert").apply(); stopService(new Intent(MainActivity.this, WatchService.class)); changed(); return; }
            if (Build.VERSION.SDK_INT >= 33 && !has(Manifest.permission.POST_NOTIFICATIONS)) requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS}, P_WATCH);
            else startWatch();
        }); }
        @JavascriptInterface public void remind(String j) {
            if (j == null || j.length() > 60000) return;
            Net.prefs(MainActivity.this).edit().putString("rem", j).putLong("remAt", System.currentTimeMillis()).apply(); Reminders.schedule(MainActivity.this);
            if (Build.VERSION.SDK_INT >= 33) runOnUiThread(() -> { if (!has(Manifest.permission.POST_NOTIFICATIONS) && !Net.prefs(MainActivity.this).getBoolean("asked", false)) { Net.prefs(MainActivity.this).edit().putBoolean("asked", true).apply(); requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS}, 9); } });
        }
        @JavascriptInterface public void setLang(String l) { Net.prefs(MainActivity.this).edit().putString("lang", "en".equals(l) ? "en" : "ar").apply(); L.init(MainActivity.this); }
        @JavascriptInterface public boolean notifOk() { return getSystemService(NotificationManager.class).areNotificationsEnabled(); }
        @JavascriptInterface public void notifAsk() { runOnUiThread(() -> {
            if (Build.VERSION.SDK_INT >= 33 && !has(Manifest.permission.POST_NOTIFICATIONS) && shouldShowRequestPermissionRationale(Manifest.permission.POST_NOTIFICATIONS)) { requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS}, 9); return; }
            try { startActivity(Build.VERSION.SDK_INT >= 26 ? new Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, getPackageName()) : new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:" + getPackageName()))); } catch (Exception e) { toast(L.t("ما اتفتحش")); }
        }); }
        @JavascriptInterface public boolean screenOk() { return ScreenTime.allowed(MainActivity.this); }
        @JavascriptInterface public String screenMins() { return "" + ScreenTime.minutes(MainActivity.this); }
        @JavascriptInterface public void screenAsk() { runOnUiThread(() -> { try { startActivity(new Intent(Settings.ACTION_USAGE_ACCESS_SETTINGS)); } catch (Exception e) { toast(L.t("افتح إعدادات الموبايل ودوّر على «الوصول لبيانات الاستخدام»")); } }); }
        @JavascriptInterface public void screenLimit(int max, String msgs) { Net.prefs(MainActivity.this).edit().putInt("scrMax", Math.max(0, max)).putString("scrMsg", msgs == null || msgs.length() > 5000 ? "[]" : msgs).apply(); ScreenTime.schedule(MainActivity.this); }
        @JavascriptInterface public void setHome(String p) { Net.prefs(MainActivity.this).edit().putString("home", p != null && p.matches("-?[0-9.]+,-?[0-9.]+") ? p : "").apply(); }
        @JavascriptInterface public void openApp(String id) { runOnUiThread(() -> {
            if (!Arrays.asList("sinet.startup.inDriver", "com.careem.acma", "com.didiglobal.passenger").contains(id)) return;
            Intent i = getPackageManager().getLaunchIntentForPackage(id);
            try { startActivity(i != null ? i : new Intent(Intent.ACTION_VIEW, Uri.parse("https://play.google.com/store/apps/details?id=" + id))); toast(L.t("الوجهة اتنسخت، الصقها في التطبيق")); } catch (Exception e) { toast(L.t("ما اتفتحش")); }
        }); }
        @JavascriptInterface public void stopAll() { runOnUiThread(() -> {
            Net.prefs(MainActivity.this).edit().clear().commit(); Reminders.schedule(MainActivity.this); ScreenTime.schedule(MainActivity.this);
            stopService(new Intent(MainActivity.this, OutService.class)); stopService(new Intent(MainActivity.this, WatchService.class));
        }); }
        @JavascriptInterface public void speak() { runOnUiThread(() -> {
            try { startActivityForResult(new Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH).putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM).putExtra(RecognizerIntent.EXTRA_LANGUAGE, "ar-EG").putExtra(RecognizerIntent.EXTRA_PROMPT, L.t("اتكلم…")), A_SPEAK); }
            catch (Exception e) { toast(L.t("موبايلك مفيهوش كتابة بالصوت")); }
        }); }
        @JavascriptInterface public void share(String b64, String text) { runOnUiThread(() -> {
            try {
                java.io.File f = new java.io.File(PhotoProvider.dir(MainActivity.this), "me.jpg");
                try (java.io.FileOutputStream o = new java.io.FileOutputStream(f)) { o.write(android.util.Base64.decode(b64, android.util.Base64.DEFAULT)); }
                Uri u = Uri.parse("content://" + PhotoProvider.AUTH + "/me.jpg");
                Intent i = new Intent(Intent.ACTION_SEND).setType("image/jpeg").putExtra(Intent.EXTRA_STREAM, u).putExtra(Intent.EXTRA_TEXT, text).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
                i.setClipData(ClipData.newRawUri("me", u));
                startActivity(Intent.createChooser(i, L.t("ابعت لبابا وماما")));
            } catch (Exception e) { toast(L.t("الصورة ما اتبعتتش")); }
        }); }
    }

    void start(Intent i) { if (Build.VERSION.SDK_INT >= 26) startForegroundService(i); else startService(i); }
    void startOutNow() {
        if (!has(Manifest.permission.ACCESS_FINE_LOCATION) && !has(Manifest.permission.ACCESS_COARSE_LOCATION)) { toast(L.t("لازم تسمح بالمكان عشان بابا وماما يطمنوا عليك")); changed(); return; }
        Net.prefs(this).edit().putLong("sent", 0).putBoolean("away", false).apply();
        try { start(new Intent(this, OutService.class)); battery(); } catch (Exception e) { toast(L.t("ما اشتغلتش، جرب تاني")); }
        new Handler(Looper.getMainLooper()).postDelayed(MainActivity::changed, 700);
    }
    void startWatch() {
        if (Build.VERSION.SDK_INT >= 33 && !has(Manifest.permission.POST_NOTIFICATIONS)) { toast(L.t("اسمح بالإشعارات من إعدادات الموبايل عشان توصلك")); Net.prefs(this).edit().putBoolean("watch", false).apply(); changed(); return; }
        try { start(new Intent(this, WatchService.class)); Net.prefs(this).edit().putBoolean("watch", true).apply(); battery(); } catch (Exception e) { toast(L.t("الإشعارات ما اشتغلتش")); }
        changed();
    }
    // من غير الاستثناء ده الموبايل بيوقف الشغل والشاشة مقفولة
    void battery() {
        try {
            if (!getSystemService(PowerManager.class).isIgnoringBatteryOptimizations(getPackageName()))
                startActivity(new Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, Uri.parse("package:" + getPackageName())));
        } catch (Exception ignored) {}
    }

    @Override public void onRequestPermissionsResult(int q, String[] p, int[] r) {
        if (q == P_OUT) startOutNow();
        if (q == P_WATCH) startWatch();
        if (q == P_MIC && mic != null) { if (has(Manifest.permission.RECORD_AUDIO)) mic.grant(mic.getResources()); else mic.deny(); mic = null; }
        if (q == P_GEO && geo != null) { geo.invoke(geoOrigin, has(Manifest.permission.ACCESS_FINE_LOCATION) || has(Manifest.permission.ACCESS_COARSE_LOCATION), false); geo = null; }
    }
    @Override protected void onActivityResult(int q, int res, Intent d) {
        if (q == A_FILE && chooser != null) {
            Uri u = res != RESULT_OK ? null : d != null && d.getData() != null ? d.getData() : camUri;
            chooser.onReceiveValue(u == null ? null : new Uri[]{u}); chooser = null;
        }
        if (q == A_SPEAK && res == RESULT_OK && d != null) {
            List<String> t = d.getStringArrayListExtra(RecognizerIntent.EXTRA_RESULTS);
            if (t != null && !t.isEmpty()) web.evaluateJavascript("window.nativeSpeech&&nativeSpeech(" + org.json.JSONObject.quote(t.get(0)) + ")", null);
        }
    }
    static volatile boolean front = false;
    @Override protected void onResume() { super.onResume(); front = true; changed(); }
    @Override protected void onPause() { super.onPause(); front = false; CookieManager.getInstance().flush(); }
    @Override protected void onDestroy() { if (self.get() == this) self = new WeakReference<>(null); web.destroy(); super.onDestroy(); }
    volatile boolean kioskOn = false;
    @Override public void onBackPressed() { if (kioskOn) return; if (web.canGoBack()) web.goBack(); else super.onBackPressed(); }
}
