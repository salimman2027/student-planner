package net.premiumasp.student;

import android.app.*;
import android.app.usage.*;
import android.content.*;
import android.os.*;
import java.util.*;
import org.json.JSONArray;

/** وقت الشاشة النهارده، وتنبيه لطيف كل نص ساعة بعد الحد. الأرقام بتفضل على الموبايل. */
public class ScreenTime extends BroadcastReceiver {
    static boolean allowed(Context c) {
        AppOpsManager a = c.getSystemService(AppOpsManager.class);
        return a.checkOpNoThrow(AppOpsManager.OPSTR_GET_USAGE_STATS, android.os.Process.myUid(), c.getPackageName()) == AppOpsManager.MODE_ALLOWED;
    }
    static long midnight() { Calendar d = Calendar.getInstance(); d.set(Calendar.HOUR_OF_DAY, 0); d.set(Calendar.MINUTE, 0); d.set(Calendar.SECOND, 0); d.set(Calendar.MILLISECOND, 0); return d.getTimeInMillis(); }

    static int minutes(Context c) {
        if (!allowed(c)) return 0;
        long from = midnight(), now = System.currentTimeMillis(), sum = 0;
        UsageStatsManager u = c.getSystemService(UsageStatsManager.class);
        if (Build.VERSION.SDK_INT >= 28) {
            UsageEvents ev = u.queryEvents(from, now); UsageEvents.Event e = new UsageEvents.Event(); long on = -1; boolean any = false;
            while (ev != null && ev.getNextEvent(e)) {
                if (e.getEventType() == UsageEvents.Event.SCREEN_INTERACTIVE) { if (on < 0) on = e.getTimeStamp(); any = true; }
                else if (e.getEventType() == UsageEvents.Event.SCREEN_NON_INTERACTIVE) { if (on >= 0) sum += e.getTimeStamp() - on; else if (!any) sum += e.getTimeStamp() - from; on = -1; any = true; }
            }
            if (c.getSystemService(PowerManager.class).isInteractive()) { if (on >= 0) sum += now - on; else if (!any) sum += now - from; }
        } else {
            List<UsageStats> l = u.queryUsageStats(UsageStatsManager.INTERVAL_DAILY, from, now);
            if (l != null) for (UsageStats s : l) if (s.getLastTimeUsed() >= from) sum += s.getTotalTimeInForeground();
            sum = Math.min(sum, now - from);
        }
        return (int) (sum / 60_000L);
    }

    static void schedule(Context c) {
        AlarmManager am = c.getSystemService(AlarmManager.class);
        PendingIntent pi = PendingIntent.getBroadcast(c, 8, new Intent(c, ScreenTime.class), PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT);
        am.cancel(pi);
        // من غير WAKEUP: مش محتاجين نصحّي الموبايل وهو مقفول أصلًا
        if (Net.prefs(c).getInt("scrMax", 0) > 0) am.setInexactRepeating(AlarmManager.RTC, System.currentTimeMillis() + 5 * 60_000L, 10 * 60_000L, pi);
    }

    @Override public void onReceive(Context c, Intent i) {
        L.init(c);
        SharedPreferences p = Net.prefs(c); int max = p.getInt("scrMax", 0); long now = System.currentTimeMillis();
        if (max <= 0 || !c.getSystemService(PowerManager.class).isInteractive() || now - p.getLong("scrAt", 0) < 28 * 60_000L) return;
        int m = minutes(c); if (m < max) return;
        String t = L.t("اقفل الموبايل شوية عشان صحتك");
        try { JSONArray a = new JSONArray(p.getString("scrMsg", "[]")); if (a.length() > 0) { int n = p.getInt("scrN", 0); t = a.getString(n % a.length()); p.edit().putInt("scrN", n + 1).apply(); } } catch (Exception ignored) {}
        NotificationManager nm = c.getSystemService(NotificationManager.class);
        if (Build.VERSION.SDK_INT >= 26) nm.createNotificationChannel(new NotificationChannel("scr", L.t("وقت الموبايل"), NotificationManager.IMPORTANCE_HIGH));
        PendingIntent open = PendingIntent.getActivity(c, 0, new Intent(c, MainActivity.class), PendingIntent.FLAG_IMMUTABLE);
        Notification.Builder b = Build.VERSION.SDK_INT >= 26 ? new Notification.Builder(c, "scr") : new Notification.Builder(c).setDefaults(Notification.DEFAULT_ALL);
        nm.notify(50, b.setContentTitle(L.t("بقالك ") + m / 60 + L.t(" ساعة و") + m % 60 + L.t(" دقيقة على الموبايل")).setContentText(t).setStyle(new Notification.BigTextStyle().bigText(t)).setSmallIcon(android.R.drawable.ic_lock_idle_alarm).setAutoCancel(true).setContentIntent(open).build());
        p.edit().putLong("scrAt", now).apply();
    }
}
