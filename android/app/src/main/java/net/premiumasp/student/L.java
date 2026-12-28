package net.premiumasp.student;

import android.content.Context;
import java.util.*;

/** لغة التطبيق: النص عربي، ولو الطالب اختار إنجليزي بناخد الترجمة. */
class L {
    static volatile boolean en = false;
    static final Map<String, String> M = new HashMap<>();
    static void init(Context c) { en = "en".equals(Net.prefs(c).getString("lang", "ar")); }
    static String t(String s) { String r = en ? M.get(s) : null; return r == null ? s : r; }
    static {
        M.put("رسايل الصحاب", "Friends' messages");
        M.put("رن الصحاب", "Friends' rings");
        M.put("المتابعة شغالة", "Monitoring is on");
        M.put("الاطمئنان", "Check-ins");
        M.put("طلبات محتاجة رد", "Requests waiting");
        M.put("نجدة SOS", "SOS");
        M.put("هيوصلك إشعار لما طالب يطلب حساب", "You'll be notified when a student asks for an account");
        M.put("هيوصلك رن ورسايل صحابك", "You'll get your friends' rings and messages");
        M.put("هيوصلك إشعار لو حد داس SOS", "You'll be notified if someone presses SOS");
        M.put("متابعة طلبات الحسابات شغالة", "Watching account requests");
        M.put("لاسلكي الصحاب شغال", "Friends walkie-talkie is on");
        M.put("بنطمن على ولادك", "Looking out for your children");
        M.put("المتابعة وقفت", "Monitoring stopped");
        M.put("افتح التطبيق وسجّل دخولك تاني عشان الإشعارات توصلك", "Open the app and sign in again to get notifications");
        M.put(" محتاج مساعدة", " needs help");
        M.put("طالب جديد عايز حساب. افتح ووافق أو ارفض", "A new student wants an account. Open to approve or reject");
        M.put("بيرن عليك! افتح ورد عليه", "is ringing you! Open to reply");
        M.put("بعتلك رسالة صوت", "sent you a voice message");
        M.put("بعتلك رسالة", "sent you a message");
        M.put("بلّغ عن رسالة ضايقته، افتح وشوفها", "reported a message, open to see it");
        M.put("افتح التطبيق وشوف مكانه وكلّمه حالًا", "Open the app, see the location and call now");
        M.put("بيطمّنك إنه بخير", "says they're OK");
        M.put("نزل من البيت", "left home");
        M.put("عايز حد ياخده. افتح وشوف مكانه", "wants a ride. Open to see the location");
        M.put("وصل البيت بالسلامة", "arrived home safely");
        M.put("النت فاصل، الإشعارات مش هتوصل دلوقتي", "No internet, notifications are paused");
        M.put(" ص", " AM");
        M.put(" م", " PM");
        M.put("امتحان ", "Exam: ");
        M.put(" بعد ساعة", " in an hour");
        M.put("الساعة ", "At ");
        M.put("، جهّز نفسك!", ", get ready!");
        M.put("خد بالك، بكرة عندك", "Tomorrow you have");
        M.put("ولا حاجة، بكرة فاضي!", "Nothing, tomorrow is free!");
        M.put("تنبيه المواعيد", "Reminders");
        M.put("آخر مكان اتبعت ", "Last location sent ");
        M.put("اسمح للتطبيق يستخدم المكان", "Allow the app to use your location");
        M.put("النت فاصل، بابا وماما ما وصلهمش إنك رجعت", "No internet, mum and dad don't know you're back");
        M.put("النت فاصل، هنجرب تاني", "No internet, we'll retry");
        M.put("بابا وماما بيطمنوا عليك", "Mum and dad are looking out for you");
        M.put("بنجيب مكانك…", "Getting your location…");
        M.put("حمد لله على السلامة! بلّغنا حساب بابا وماما", "Glad you're back! We told mum and dad");
        M.put("رجعت البيت", "I'm home");
        M.put("مش عارفين نجيب مكانك. افتح الـGPS.", "Can't get your location. Turn on GPS.");
        M.put("مشاركة المكان", "Location sharing");
        M.put("مكانك ما اتبعتش، هنجرب تاني", "Location not sent, we'll retry");
        M.put(" دقيقة على الموبايل", " min on your phone");
        M.put(" ساعة و", " h ");
        M.put("اقفل الموبايل شوية عشان صحتك", "Put the phone down for a while, for your health");
        M.put("بقالك ", "You've spent ");
        M.put("وقت الموبايل", "Screen time");
        M.put("ابعت لبابا وماما", "Send to mum and dad");
        M.put("اتكلم…", "Speak…");
        M.put("اختار صورة", "Choose a photo");
        M.put("اختار ملف صوت", "Choose an audio file");
        M.put("اسمح بالإشعارات من إعدادات الموبايل عشان توصلك", "Allow notifications in phone settings");
        M.put("افتح إعدادات الموبايل ودوّر على «الوصول لبيانات الاستخدام»", "Open phone settings and look for Usage access");
        M.put("الإشعارات ما اشتغلتش", "Notifications didn't start");
        M.put("الصورة ما اتبعتتش", "The photo wasn't sent");
        M.put("الوجهة اتنسخت، الصقها في التطبيق", "Destination copied, paste it in the app");
        M.put("لازم تسمح بالمكان عشان بابا وماما يطمنوا عليك", "Allow location so mum and dad can check on you");
        M.put("ما اتفتحش", "Couldn't open it");
        M.put("ما اشتغلتش، جرب تاني", "Didn't work, try again");
        M.put("مفيش برنامج يفتح اللينك ده", "No app can open this link");
        M.put("موبايلك مفيهوش كتابة بالصوت", "Your phone has no voice typing");
    }
}
