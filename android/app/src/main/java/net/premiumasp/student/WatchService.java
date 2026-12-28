package net.premiumasp.student;

import android.app.*;
import android.content.*;
import android.content.pm.ServiceInfo;
import android.media.*;
import android.os.*;
import org.json.*;

/** تليفون ولي الأمر: بيسأل السيرفر كل دقيقة، ويطلّع إشعار بصوت عالي لو ابنه داس SOS. */
public class WatchService extends Service {
    static volatile boolean running = false;
    HandlerThread ht; Handler h; PowerManager.WakeLock wl; int bad = 0;

    @Override public IBinder onBind(Intent i) { return null; }

    static void channels(Context c) {
        if (Build.VERSION.SDK_INT < 26) return;
        NotificationManager nm = c.getSystemService(NotificationManager.class);
        nm.createNotificationChannel(new NotificationChannel("watch", L.t("المتابعة شغالة"), NotificationManager.IMPORTANCE_MIN));
        nm.createNotificationChannel(new NotificationChannel("info", L.t("الاطمئنان"), NotificationManager.IMPORTANCE_DEFAULT));
        nm.createNotificationChannel(new NotificationChannel("ride", L.t("طلبات محتاجة رد"), NotificationManager.IMPORTANCE_HIGH));
        nm.createNotificationChannel(new NotificationChannel("chat", L.t("رسايل الصحاب"), NotificationManager.IMPORTANCE_DEFAULT));
        NotificationChannel r = new NotificationChannel("ring", L.t("رن الصحاب"), NotificationManager.IMPORTANCE_HIGH);
        r.setSound(RingtoneManager.getDefaultUri(RingtoneManager.TYPE_RINGTONE), new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_NOTIFICATION_RINGTONE).build()); r.enableVibration(true);
        nm.createNotificationChannel(r);
        NotificationChannel s = new NotificationChannel("sos", L.t("نجدة SOS"), NotificationManager.IMPORTANCE_HIGH);
        s.setSound(RingtoneManager.getDefaultUri(RingtoneManager.TYPE_ALARM), new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_ALARM).build());
        s.enableVibration(true); s.setVibrationPattern(new long[]{0, 800, 300, 800, 300, 800});
        nm.createNotificationChannel(s);
    }
    Notification.Builder nb(String ch) {
        PendingIntent pi = PendingIntent.getActivity(this, 0, new Intent(this, MainActivity.class), PendingIntent.FLAG_IMMUTABLE);
        return (Build.VERSION.SDK_INT >= 26 ? new Notification.Builder(this, ch) : new Notification.Builder(this)).setContentIntent(pi).setSmallIcon(android.R.drawable.ic_dialog_info);
    }
    boolean kid() { return Net.prefs(this).getBoolean("kid", false); }
    boolean boss() { return Net.prefs(this).getBoolean("boss", false); }
    String on() { return boss() ? L.t("هيوصلك إشعار لما طالب يطلب حساب") : kid() ? L.t("هيوصلك رن ورسايل صحابك") : L.t("هيوصلك إشعار لو حد داس SOS"); }
    Notification keep(String t) { return nb("watch").setContentTitle(boss() ? L.t("متابعة طلبات الحسابات شغالة") : kid() ? L.t("لاسلكي الصحاب شغال") : L.t("بنطمن على ولادك")).setContentText(t).setOngoing(true).build(); }

    @Override public int onStartCommand(Intent i, int f, int id) {
        L.init(this);
        channels(this);
        try {
            if (Build.VERSION.SDK_INT >= 34) startForeground(2, keep(on()), ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE);
            else startForeground(2, keep(on()));
        } catch (Exception e) { stopSelf(); return START_NOT_STICKY; }
        if (ht == null) {
            running = true; ht = new HandlerThread("watch"); ht.start(); h = new Handler(ht.getLooper());
            wl = getSystemService(PowerManager.class).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "student:watch"); wl.acquire();
            h.post(this::poll);
        }
        return START_STICKY;
    }

    void poll() {
        if (!running) return;
        long t0 = SystemClock.elapsedRealtime(); boolean ok = false;
        SharedPreferences p = Net.prefs(this); NotificationManager nm = getSystemService(NotificationManager.class);
        try {
            long after = p.getLong("alert", -1);
            Net.Res r = Net.call("alerts?v=3" + (after >= 0 ? "&after=" + after : "") + (kid() ? "&wait=25" : ""), null);
            if (r.code == 401 || r.code == 403) {
                nm.notify(3, nb("info").setContentTitle(L.t("المتابعة وقفت")).setContentText(L.t("افتح التطبيق وسجّل دخولك تاني عشان الإشعارات توصلك")).setAutoCancel(true).build());
                p.edit().putBoolean("watch", false).apply(); running = false; stopSelf(); MainActivity.changed(); return;
            }
            if (r.code != 200) throw new java.io.IOException("HTTP " + r.code);
            JSONObject o = new JSONObject(r.body); JSONArray a = o.getJSONArray("items");
            long last = a.length() < 20 ? o.getLong("last") : a.getJSONObject(a.length() - 1).getLong("id");
            for (int i = 0; i < a.length(); i++) {
                JSONObject x = a.getJSONObject(i); String n = x.getString("name"), k = x.getString("kind"); boolean sos = k.equals("sos");
                boolean ring = k.equals("ring"), chat = ring || k.equals("text") || k.equals("voice");
                if (chat && MainActivity.front) continue; // البرنامج مفتوح وبيعرضها بنفسه
                Notification.Builder b = nb(ring ? "ring" : chat ? "chat" : sos ? "sos" : k.equals("ride") || k.equals("report") || k.equals("signup") ? "ride" : "info").setAutoCancel(true)
                        .setContentTitle(sos ? "SOS! " + n + L.t(" محتاج مساعدة") : n)
                        .setContentText(k.equals("signup") ? L.t("طالب جديد عايز حساب. افتح ووافق أو ارفض") : ring ? L.t("بيرن عليك! افتح ورد عليه") : chat ? (k.equals("voice") ? L.t("بعتلك رسالة صوت") : L.t("بعتلك رسالة")) : k.equals("report") ? L.t("بلّغ عن رسالة ضايقته، افتح وشوفها") : sos ? L.t("افتح التطبيق وشوف مكانه وكلّمه حالًا") : k.equals("ok") ? L.t("بيطمّنك إنه بخير") : k.equals("out") ? L.t("نزل من البيت") : k.equals("ride") ? L.t("عايز حد ياخده. افتح وشوف مكانه") : L.t("وصل البيت بالسلامة"));
                if (sos) {
                    b.setCategory(Notification.CATEGORY_ALARM);
                    if (Build.VERSION.SDK_INT < 26) b.setPriority(Notification.PRIORITY_MAX).setSound(RingtoneManager.getDefaultUri(RingtoneManager.TYPE_ALARM)).setVibrate(new long[]{0, 800, 300, 800});
                }
                Notification nt = b.build(); if (sos) nt.flags |= Notification.FLAG_INSISTENT;
                nm.notify(chat && !ring ? 60 : 100 + (int) (x.getLong("id") % 100000), nt);
            }
            p.edit().putLong("alert", last).apply();
            if (bad >= 3) nm.notify(2, keep(on()));
            bad = 0; ok = true;
        } catch (Exception e) { if (++bad == 3) nm.notify(2, keep(L.t("النت فاصل، الإشعارات مش هتوصل دلوقتي"))); }
        h.postDelayed(this::poll, kid() ? ok && SystemClock.elapsedRealtime() - t0 > 3000 ? 500 : ok ? 4_000 : 25_000 : 60_000);
    }

    @Override public void onDestroy() {
        running = false; if (wl != null && wl.isHeld()) wl.release(); if (ht != null) ht.quitSafely(); super.onDestroy();
    }
}
