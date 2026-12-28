package net.premiumasp.student;

import android.app.*;
import android.content.*;
import android.os.Build;
import java.util.*;
import org.json.*;

/** تنبيه قبل كل ميعاد بساعة، وملخص بكرة الساعة 9 بالليل. بيشتغل من غير نت. */
public class Reminders extends BroadcastReceiver {
    static final long HOUR = 3600_000L;
    static class Ev { long at; String title, text; Ev(long a, String t, String x) { at = a; title = t; text = x; } }

    static String clock(String f) { int h = Integer.parseInt(f.split(":")[0]); return (h % 12 == 0 ? 12 : h % 12) + ":" + f.split(":")[1] + (h < 12 ? L.t(" ص") : L.t(" م")); }
    static Calendar day(int plus) { Calendar c = Calendar.getInstance(); c.add(Calendar.DATE, plus); c.set(Calendar.HOUR_OF_DAY, 0); c.set(Calendar.MINUTE, 0); c.set(Calendar.SECOND, 0); c.set(Calendar.MILLISECOND, 0); return c; }
    static boolean on(JSONObject s, Calendar c) throws JSONException { JSONArray d = s.getJSONArray("d"); for (int i = 0; i < d.length(); i++) if (d.getInt(i) == c.get(Calendar.DAY_OF_WEEK) - 1) return true; return false; }

    static List<Ev> events(Context c) {
        L.init(c);
        List<Ev> l = new ArrayList<>();
        try {
            String j = Net.prefs(c).getString("rem", ""); if (j.isEmpty()) return l;
            JSONObject o = new JSONObject(j); JSONArray s = o.getJSONArray("s"), u = o.getJSONArray("u");
            JSONArray pr = o.optJSONArray("p"), pn = o.optJSONArray("pn");
            if (pr != null && pn != null) for (int i = 0; i < pr.length(); i++) l.add(new Ev(pr.getJSONArray(i).getLong(0), pn.getString(pr.getJSONArray(i).getInt(1)), o.optString("px")));
            if (o.optInt("off") == 1) return l;
            for (int n = -1; n < 8; n++) {
                Calendar d = day(n), t = day(n + 1); List<String> tm = new ArrayList<>(); String iso = String.format(Locale.US, "%tF", t);
                for (int i = 0; i < u.length(); i++) if (u.getJSONObject(i).getString("d").equals(iso)) tm.add(L.t("امتحان ") + u.getJSONObject(i).getString("t"));
                List<String> ts = new ArrayList<>();
                for (int i = 0; i < s.length(); i++) {
                    JSONObject x = s.getJSONObject(i); String f = x.getString("f"), name = x.getString("t");
                    if (on(x, d)) { Calendar a = (Calendar) d.clone(); a.set(Calendar.HOUR_OF_DAY, Integer.parseInt(f.split(":")[0])); a.set(Calendar.MINUTE, Integer.parseInt(f.split(":")[1])); l.add(new Ev(a.getTimeInMillis() - HOUR, name + L.t(" بعد ساعة"), L.t("الساعة ") + clock(f) + L.t("، جهّز نفسك!"))); }
                    if (on(x, t)) ts.add(f + "|" + clock(f) + " " + name);
                }
                Collections.sort(ts); for (String x : ts) tm.add(x.substring(x.indexOf('|') + 1));
                Calendar e = (Calendar) d.clone(); e.set(Calendar.HOUR_OF_DAY, 21);
                l.add(new Ev(e.getTimeInMillis(), L.t("خد بالك، بكرة عندك"), tm.isEmpty() ? L.t("ولا حاجة، بكرة فاضي!") : android.text.TextUtils.join("\n", tm)));
            }
        } catch (Exception ignored) {}
        return l;
    }

    static void schedule(Context c) {
        AlarmManager am = c.getSystemService(AlarmManager.class);
        PendingIntent pi = PendingIntent.getBroadcast(c, 7, new Intent(c, Reminders.class), PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT);
        am.cancel(pi); long now = System.currentTimeMillis(), next = Long.MAX_VALUE;
        for (Ev e : events(c)) if (e.at > now && e.at < next) next = e.at;
        if (next == Long.MAX_VALUE) return;
        if (Build.VERSION.SDK_INT < 31 || am.canScheduleExactAlarms()) am.setExactAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, next, pi);
        else am.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, next, pi);
    }

    @Override public void onReceive(Context c, Intent i) {
        L.init(c);
        SharedPreferences p = Net.prefs(c); long now = System.currentTimeMillis(), from = Math.max(p.getLong("remAt", 0), now - 45 * 60_000L);
        NotificationManager nm = c.getSystemService(NotificationManager.class);
        if (Build.VERSION.SDK_INT >= 26) nm.createNotificationChannel(new NotificationChannel("rem", L.t("تنبيه المواعيد"), NotificationManager.IMPORTANCE_HIGH));
        PendingIntent open = PendingIntent.getActivity(c, 0, new Intent(c, MainActivity.class), PendingIntent.FLAG_IMMUTABLE);
        for (Ev e : events(c)) if (e.at > from && e.at <= now) {
            Notification.Builder b = Build.VERSION.SDK_INT >= 26 ? new Notification.Builder(c, "rem") : new Notification.Builder(c).setDefaults(Notification.DEFAULT_ALL);
            nm.notify(e.title.hashCode(), b.setContentTitle(e.title).setContentText(e.text).setStyle(new Notification.BigTextStyle().bigText(e.text)).setSmallIcon(android.R.drawable.ic_lock_idle_alarm).setAutoCancel(true).setContentIntent(open).build());
        }
        p.edit().putLong("remAt", now).apply(); schedule(c);
    }
}
