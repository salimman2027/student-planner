package net.premiumasp.student;

import android.app.*;
import android.content.*;
import android.content.pm.ServiceInfo;
import android.location.*;
import android.os.*;
import java.util.Locale;

/** الطالب داس «أنا نازل»: بيبعت مكانه كل ربع ساعة، وإشعار ظاهر طول الوقت، ويقف لما يدوس «رجعت البيت». */
public class OutService extends Service {
    static final String HOME = "home";
    static final long EVERY = 15 * 60_000L, CHECK = 4 * 60_000L, RETRY = 2 * 60_000L, WAIT = 45_000L;
    static volatile boolean running = false;
    HandlerThread ht; Handler h; LocationManager lm; PowerManager.WakeLock wl;
    Location best; LocationListener cur; boolean started = false;

    @Override public IBinder onBind(Intent i) { return null; }

    Notification note(String t) {
        NotificationManager nm = getSystemService(NotificationManager.class);
        Notification.Builder b;
        if (Build.VERSION.SDK_INT >= 26) {
            nm.createNotificationChannel(new NotificationChannel("out", L.t("مشاركة المكان"), NotificationManager.IMPORTANCE_LOW));
            b = new Notification.Builder(this, "out");
        } else b = new Notification.Builder(this);
        PendingIntent open = PendingIntent.getActivity(this, 0, new Intent(this, MainActivity.class), PendingIntent.FLAG_IMMUTABLE);
        PendingIntent home = PendingIntent.getService(this, 1, new Intent(this, OutService.class).setAction(HOME), PendingIntent.FLAG_IMMUTABLE);
        return b.setContentTitle(L.t("بابا وماما بيطمنوا عليك")).setContentText(t).setSmallIcon(android.R.drawable.ic_menu_mylocation).setOngoing(true).setContentIntent(open)
                .addAction(new Notification.Action.Builder(null, L.t("رجعت البيت"), home).build()).build();
    }
    void update(String t) { if (running) getSystemService(NotificationManager.class).notify(1, note(t)); }

    @Override public int onStartCommand(Intent i, int f, int id) {
        L.init(this);
        try {
            if (Build.VERSION.SDK_INT >= 29) startForeground(1, note(L.t("بنجيب مكانك…")), ServiceInfo.FOREGROUND_SERVICE_TYPE_LOCATION);
            else startForeground(1, note(L.t("بنجيب مكانك…")));
        } catch (Exception e) { stopSelf(); return START_NOT_STICKY; }
        if (ht == null) { ht = new HandlerThread("out"); ht.start(); h = new Handler(ht.getLooper()); }
        if (i != null && HOME.equals(i.getAction())) { h.removeCallbacksAndMessages(null); h.post(this::goHome); return START_NOT_STICKY; }
        if (!started) {
            started = running = true;
            lm = getSystemService(LocationManager.class);
            wl = getSystemService(PowerManager.class).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "student:out"); wl.acquire(24 * 3600_000L);
            boolean again = i == null;
            Net.prefs(this).edit().putBoolean("out", true).apply();
            h.post(() -> { if (!again) try { Net.call("loc", "{\"kind\":\"out\"}"); } catch (Exception ignored) {} locate(); });
        }
        return START_STICKY;
    }

    void goHome() { goHome(null); }
    void goHome(Location at) {
        boolean ok = false;
        String body = at == null ? "{\"kind\":\"home\"}" : String.format(Locale.US, "{\"kind\":\"home\",\"lat\":%.6f,\"lng\":%.6f,\"acc\":%.0f}", at.getLatitude(), at.getLongitude(), at.getAccuracy());
        for (int n = 0; n < 3 && !ok; n++) {
            try { int c = Net.call("loc", body).code; ok = c == 200 || c == 401; } catch (Exception e) { SystemClock.sleep(3000); }
        }
        final boolean sent = ok;
        new Handler(Looper.getMainLooper()).post(() -> android.widget.Toast.makeText(this, sent ? L.t("حمد لله على السلامة! بلّغنا حساب بابا وماما") : L.t("النت فاصل، بابا وماما ما وصلهمش إنك رجعت"), android.widget.Toast.LENGTH_LONG).show());
        Net.prefs(this).edit().putBoolean("out", false).apply();
        running = false; stopSelf(); MainActivity.changed();
    }

    // بنشغّل الـGPS لحد 45 ثانية بس كل مرة عشان البطارية
    void locate() {
        if (!running) return;
        best = null;
        cur = new LocationListener() {
            @Override public void onLocationChanged(Location l) {
                if (best == null || l.getAccuracy() <= best.getAccuracy()) best = l;
                if (best.getAccuracy() <= 25) finish(this);
            }
            @Override public void onProviderEnabled(String p) {}
            @Override public void onProviderDisabled(String p) {}
            @Override public void onStatusChanged(String p, int s, Bundle b) {}
        };
        final LocationListener me = cur;
        try {
            for (String p : new String[]{LocationManager.GPS_PROVIDER, LocationManager.NETWORK_PROVIDER})
                if (lm.getAllProviders().contains(p) && lm.isProviderEnabled(p)) lm.requestLocationUpdates(p, 1000, 0, me, ht.getLooper());
        } catch (SecurityException e) { update(L.t("اسمح للتطبيق يستخدم المكان")); }
        h.postDelayed(() -> finish(me), WAIT);
    }

    void finish(LocationListener l) {
        if (l != cur || !running) return;
        cur = null;
        try { lm.removeUpdates(l); } catch (Exception ignored) {}
        // لو البيت محفوظ: بنشيّك كل 4 دقايق، وأول ما يوصل بنبلّغ الأهل ونقف لوحدنا
        SharedPreferences pr = Net.prefs(this); String hm = pr.getString("home", ""); boolean hasHome = !hm.isEmpty();
        if (hasHome && best != null && best.getAccuracy() <= 150) {
            String[] a = hm.split(","); float[] d = new float[1];
            Location.distanceBetween(best.getLatitude(), best.getLongitude(), Double.parseDouble(a[0]), Double.parseDouble(a[1]), d);
            if (d[0] > 250) pr.edit().putBoolean("away", true).apply();
            else if (d[0] <= 150 && pr.getBoolean("away", false)) { goHome(best); return; }
        }
        long since = System.currentTimeMillis() - pr.getLong("sent", 0);
        if (hasHome && best != null && since < EVERY - 60_000L) { h.postDelayed(this::locate, Math.min(CHECK, EVERY - since)); return; }
        String msg; boolean ok = false;
        if (best == null) msg = L.t("مش عارفين نجيب مكانك. افتح الـGPS.");
        else try {
            int c = Net.call("loc", String.format(Locale.US, "{\"kind\":\"track\",\"lat\":%.6f,\"lng\":%.6f,\"acc\":%.0f}", best.getLatitude(), best.getLongitude(), best.getAccuracy())).code;
            ok = c == 200;
            if (c == 401 || c == 403) { Net.prefs(this).edit().putBoolean("out", false).apply(); running = false; stopSelf(); MainActivity.changed(); return; }
            msg = ok ? L.t("آخر مكان اتبعت ") + android.text.format.DateFormat.getTimeFormat(this).format(new java.util.Date()) : L.t("مكانك ما اتبعتش، هنجرب تاني");
        } catch (Exception e) { msg = L.t("النت فاصل، هنجرب تاني"); }
        if (ok) Net.prefs(this).edit().putLong("sent", System.currentTimeMillis()).apply();
        update(msg); MainActivity.changed();
        h.postDelayed(this::locate, ok ? (hasHome ? CHECK : EVERY) : RETRY);
    }

    @Override public void onDestroy() {
        running = false;
        if (cur != null) try { lm.removeUpdates(cur); } catch (Exception ignored) {}
        if (wl != null && wl.isHeld()) wl.release();
        if (ht != null) ht.quitSafely();
        super.onDestroy();
    }
}
