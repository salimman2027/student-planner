package net.premiumasp.student;

import android.content.*;
import android.os.Build;

/** بعد إعادة تشغيل الموبايل: نرجّع إشعارات ولي الأمر. مشاركة المكان لازم الطالب يشغلها بنفسه. */
public class BootReceiver extends BroadcastReceiver {
    @Override public void onReceive(Context c, Intent i) {
        Net.prefs(c).edit().putBoolean("out", false).apply();
        Reminders.schedule(c); ScreenTime.schedule(c);
        if (!Net.prefs(c).getBoolean("watch", false)) return;
        Intent s = new Intent(c, WatchService.class);
        try { if (Build.VERSION.SDK_INT >= 26) c.startForegroundService(s); else c.startService(s); } catch (Exception ignored) {}
    }
}
