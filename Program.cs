using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Data.Sqlite;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 420 * 1024);
var app = builder.Build();

const string Cookie = "sp_session";
string[] cols = ["slots", "done", "exams", "rewards", "claims", "profile", "money", "friends", "upcoming", "vault", "places", "teachers", "sleep", "spots", "vids"];
string[] audio = ["audio/webm", "audio/ogg", "audio/mp4"];
string[] kinds = ["track", "out", "home", "ok", "sos", "ride"];
var dir = builder.Configuration["DataDir"] ?? Path.Combine(app.Environment.ContentRootPath, "App_Data");
Directory.CreateDirectory(dir);
var cs = new SqliteConnectionStringBuilder { DataSource = Path.Combine(dir, "planner.db"), ForeignKeys = true, DefaultTimeout = 15 }.ToString();

SqliteConnection Open() { var c = new SqliteConnection(cs); c.Open(); return c; }
static SqliteCommand Cmd(SqliteConnection c, string sql, params (string k, object? v)[] ps)
{
    var q = c.CreateCommand(); q.CommandText = sql;
    foreach (var (k, v) in ps) q.Parameters.AddWithValue(k, v ?? DBNull.Value);
    return q;
}

byte[] key;
using (var c = Open())
{
    Cmd(c, @"PRAGMA journal_mode=WAL;
        CREATE TABLE IF NOT EXISTS Users(Id TEXT PRIMARY KEY, Username TEXT NOT NULL UNIQUE, Name TEXT NOT NULL, Hash TEXT NOT NULL,
            Role TEXT NOT NULL, Active INTEGER NOT NULL DEFAULT 1, Ver INTEGER NOT NULL DEFAULT 1, Created TEXT NOT NULL, LastLogin TEXT);
        CREATE TABLE IF NOT EXISTS Docs(UserId TEXT NOT NULL REFERENCES Users(Id) ON DELETE CASCADE, Col TEXT NOT NULL, Id TEXT NOT NULL, Data TEXT NOT NULL,
            PRIMARY KEY(UserId, Col, Id));
        CREATE TABLE IF NOT EXISTS Links(ParentId TEXT NOT NULL REFERENCES Users(Id) ON DELETE CASCADE, StudentId TEXT NOT NULL REFERENCES Users(Id) ON DELETE CASCADE,
            PRIMARY KEY(ParentId, StudentId));
        CREATE TABLE IF NOT EXISTS Locs(Id INTEGER PRIMARY KEY AUTOINCREMENT, UserId TEXT NOT NULL REFERENCES Users(Id) ON DELETE CASCADE, At TEXT NOT NULL,
            Kind TEXT NOT NULL, Lat REAL, Lng REAL, Acc REAL, SeenBy TEXT);
        CREATE INDEX IF NOT EXISTS LocsUser ON Locs(UserId, Id);
        CREATE TABLE IF NOT EXISTS Notes(Id INTEGER PRIMARY KEY AUTOINCREMENT, StudentId TEXT NOT NULL REFERENCES Users(Id) ON DELETE CASCADE, ParentId TEXT NOT NULL REFERENCES Users(Id) ON DELETE CASCADE,
            At TEXT NOT NULL, Text TEXT NOT NULL, Stars INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS Decisions(StudentId TEXT NOT NULL REFERENCES Users(Id) ON DELETE CASCADE, Ref TEXT NOT NULL, Ok INTEGER NOT NULL, ByName TEXT NOT NULL, PRIMARY KEY(StudentId, Ref));
        CREATE TABLE IF NOT EXISTS Teams(Code TEXT PRIMARY KEY, Name TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS Members(UserId TEXT PRIMARY KEY REFERENCES Users(Id) ON DELETE CASCADE, Code TEXT NOT NULL REFERENCES Teams(Code) ON DELETE CASCADE);
        CREATE TABLE IF NOT EXISTS Meta(K TEXT PRIMARY KEY, V TEXT NOT NULL);").ExecuteNonQuery();
    if ((long)Cmd(c, "SELECT COUNT(*) FROM pragma_table_info('Locs') WHERE name='Note'").ExecuteScalar()! == 0) Cmd(c, "ALTER TABLE Locs ADD COLUMN Note TEXT").ExecuteNonQuery();
    if ((long)Cmd(c, "SELECT COUNT(*) FROM pragma_table_info('Users') WHERE name='Email'").ExecuteScalar()! == 0) Cmd(c, "ALTER TABLE Users ADD COLUMN Email TEXT; ALTER TABLE Users ADD COLUMN MailOn INTEGER NOT NULL DEFAULT 0").ExecuteNonQuery();
    Cmd(c, "CREATE TABLE IF NOT EXISTS MailLog(UserId TEXT NOT NULL, Day TEXT NOT NULL, PRIMARY KEY(UserId, Day))").ExecuteNonQuery();
    if ((long)Cmd(c, "SELECT COUNT(*) FROM pragma_table_info('Users') WHERE name='TalkOff'").ExecuteScalar()! == 0) Cmd(c, "ALTER TABLE Users ADD COLUMN TalkOff INTEGER NOT NULL DEFAULT 0").ExecuteNonQuery();
    Cmd(c, @"CREATE TABLE IF NOT EXISTS Invites(Code TEXT PRIMARY KEY, UserId TEXT NOT NULL UNIQUE REFERENCES Users(Id) ON DELETE CASCADE, Exp TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS Buddies(A TEXT NOT NULL REFERENCES Users(Id) ON DELETE CASCADE, B TEXT NOT NULL REFERENCES Users(Id) ON DELETE CASCADE, PRIMARY KEY(A, B));
        CREATE TABLE IF NOT EXISTS Chats(Id TEXT PRIMARY KEY, Name TEXT NOT NULL, Pair INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS ChatMembers(ChatId TEXT NOT NULL REFERENCES Chats(Id) ON DELETE CASCADE, UserId TEXT NOT NULL REFERENCES Users(Id) ON DELETE CASCADE, Seen INTEGER NOT NULL DEFAULT 0, PRIMARY KEY(ChatId, UserId));
        CREATE TABLE IF NOT EXISTS Msgs(Id INTEGER PRIMARY KEY AUTOINCREMENT, ChatId TEXT NOT NULL REFERENCES Chats(Id) ON DELETE CASCADE, UserId TEXT NOT NULL REFERENCES Users(Id) ON DELETE CASCADE,
            At TEXT NOT NULL, Kind TEXT NOT NULL, Body TEXT NOT NULL, Voice BLOB);
        CREATE INDEX IF NOT EXISTS MsgsChat ON Msgs(ChatId, Id);
        CREATE TABLE IF NOT EXISTS Signups(Id INTEGER PRIMARY KEY AUTOINCREMENT, Username TEXT NOT NULL UNIQUE, Name TEXT NOT NULL, Hash TEXT NOT NULL, At TEXT NOT NULL);").ExecuteNonQuery();
    // مفتاح توقيع الجلسات: عشوائي ويتعمل مرة واحدة
    Cmd(c, "INSERT OR IGNORE INTO Meta VALUES('key',$v)", ("$v", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)))).ExecuteNonQuery();
    key = Convert.FromBase64String((string)Cmd(c, "SELECT V FROM Meta WHERE K='key'").ExecuteScalar()!);
    // أول مدير: من الإعدادات لو موجودة، ومن غيرها بيتعمل من صفحة الدخول أول مرة
    if ((long)Cmd(c, "SELECT COUNT(*) FROM Users WHERE Role='admin'").ExecuteScalar()! == 0)
    {
        var pw = builder.Configuration["Admin:Password"] ?? "";
        if (pw.Length >= 8)
            Cmd(c, "INSERT INTO Users(Id,Username,Name,Hash,Role,Created) VALUES($i,$u,'المدير',$h,'admin',$t)", ("$i", NewId()),
                ("$u", (builder.Configuration["Admin:Username"] ?? "admin").Trim().ToLowerInvariant()), ("$h", HashPw(pw)), ("$t", Now())).ExecuteNonQuery();
    }
}

static string NewId() => Guid.NewGuid().ToString("N");
static string Now() => DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
static byte[] Kdf(string p, byte[] salt) => Rfc2898DeriveBytes.Pbkdf2(p, salt, 210_000, HashAlgorithmName.SHA256, 32);
static string HashPw(string p) { var s = RandomNumberGenerator.GetBytes(16); return Convert.ToBase64String(s) + ":" + Convert.ToBase64String(Kdf(p, s)); }
static bool CheckPw(string p, string h) { var a = h.Split(':'); return CryptographicOperations.FixedTimeEquals(Kdf(p, Convert.FromBase64String(a[0])), Convert.FromBase64String(a[1])); }
static string Str(JsonElement b, string k) => b.ValueKind == JsonValueKind.Object && b.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
static IResult Err(int code, string m) => Results.Json(new { error = m }, statusCode: code);
static bool GoodPw(string p) => p.Length is >= 8 and <= 100;
string Sign(string s) => Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(s)));
var dummy = HashPw("not-a-real-password");

// من غير «افتكرني» الجلسة بتنتهي مع قفل المتصفح، وبحد أقصى 12 ساعة
void SetSession(HttpContext x, string id, long ver, bool keep = true)
{
    var p = $"{id}.{ver}.{DateTimeOffset.UtcNow.AddHours(keep ? 720 : 12).ToUnixTimeSeconds()}";
    x.Response.Cookies.Append(Cookie, p + "." + Sign(p), new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = x.Request.IsHttps, MaxAge = keep ? TimeSpan.FromDays(30) : null, Path = "/" });
}
User? Me(HttpContext x)
{
    var a = (x.Request.Cookies[Cookie] ?? "").Split('.');
    if (a.Length != 4 || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Sign($"{a[0]}.{a[1]}.{a[2]}")), Encoding.UTF8.GetBytes(a[3]))) return null;
    if (long.Parse(a[2]) < DateTimeOffset.UtcNow.ToUnixTimeSeconds()) return null;
    using var c = Open();
    using var r = Cmd(c, "SELECT Id,Username,Name,Role,Ver FROM Users WHERE Id=$i AND Ver=$v AND Active=1", ("$i", a[0]), ("$v", long.Parse(a[1]))).ExecuteReader();
    return r.Read() ? new User(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt64(4)) : null;
}

// محاولات الدخول الغلط: 8 كل 10 دقايق لكل اسم من نفس العنوان، و40 للعنوان كله
var hub = new ConcurrentDictionary<string, ConcurrentDictionary<Guid, Channel<string>>>();
var fails = new ConcurrentDictionary<string, (int n, DateTime until)>();
bool Blocked(string k, int max) => fails.TryGetValue(k, out var f) && f.until > DateTime.UtcNow && f.n >= max;
void Fail(string k)
{
    if (fails.Count > 5000) foreach (var f in fails) if (f.Value.until < DateTime.UtcNow) fails.TryRemove(f.Key, out _);
    fails.AddOrUpdate(k, (1, DateTime.UtcNow.AddMinutes(10)), (_, f) => f.until < DateTime.UtcNow ? (1, DateTime.UtcNow.AddMinutes(10)) : (f.n + 1, f.until));
}

app.Use(async (x, next) =>
{
    x.Response.Headers.XContentTypeOptions = "nosniff";
    x.Response.Headers.XFrameOptions = "DENY";
    x.Response.Headers["Referrer-Policy"] = "same-origin";
    if (x.Request.Path.StartsWithSegments("/api"))
    {
        x.Response.Headers.CacheControl = "no-store";
        if (x.Request.Path != "/api/login" && x.Request.Path != "/api/setup" && x.Request.Path != "/api/signup")
        {
            var me = Me(x);
            if (me is null) { await Err(401, "سجّل دخولك الأول.").ExecuteAsync(x); return; }
            var need = x.Request.Path.StartsWithSegments("/api/students") || x.Request.Path.StartsWithSegments("/api/parents") ? "admin"
                : x.Request.Path.StartsWithSegments("/api/children") ? "parent"
                : x.Request.Path.StartsWithSegments("/api/data") || x.Request.Path.StartsWithSegments("/api/loc") || x.Request.Path.StartsWithSegments("/api/family") || x.Request.Path.StartsWithSegments("/api/team") || x.Request.Path.StartsWithSegments("/api/talk") ? "student" : null;
            if (need is not null && me.Role != need) { await Err(403, "الصفحة دي مش لحسابك.").ExecuteAsync(x); return; }
            x.Items["me"] = me;
            if (x.Request.Path.StartsWithSegments("/api/talk"))
            {
                using var tc = Open();
                if ((long)Cmd(tc, "SELECT TalkOff FROM Users WHERE Id=$i", ("$i", me.Id)).ExecuteScalar()! == 1) { await Err(403, "بابا وماما قافلين الكلام دلوقتي. اتكلم معاهم.").ExecuteAsync(x); return; }
            }
        }
    }
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
User Cur(HttpContext x) => (User)x.Items["me"]!;

app.MapPost("/api/login", (HttpContext x, JsonElement b) =>
{
    var u = Str(b, "username").Trim().ToLowerInvariant(); var p = Str(b, "password");
    var ip = x.Connection.RemoteIpAddress?.ToString() ?? "?"; var k = ip + "|" + u;
    if (u.Length > 60 || p.Length > 100) return Err(401, "اسم المستخدم أو كلمة السر غلط.");
    if (Blocked(k, 8) || Blocked(ip, 40)) return Err(429, "محاولات كتير غلط. جرب بعد 10 دقايق.");
    using var c = Open();
    string? id = null, hash = null, role = null; long ver = 0, active = 0;
    using (var r = Cmd(c, "SELECT Id,Hash,Role,Ver,Active FROM Users WHERE Username=$u", ("$u", u)).ExecuteReader())
        if (r.Read()) { id = r.GetString(0); hash = r.GetString(1); role = r.GetString(2); ver = r.GetInt64(3); active = r.GetInt64(4); }
    var wait = id is null ? (string?)Cmd(c, "SELECT Hash FROM Signups WHERE Username=$u", ("$u", u)).ExecuteScalar() : null;
    var ok = CheckPw(p, hash ?? wait ?? dummy);
    if (ok && wait is not null) return Err(403, "طلبك لسه عند المدير. أول ما يوافق هتقدر تدخل.");
    ok = ok && id is not null;
    if (!ok) { Fail(k); Fail(ip); return Err(401, "اسم المستخدم أو كلمة السر غلط."); }
    if (active == 0) return Err(403, "الحساب موقوف. كلّم المدير.");
    fails.TryRemove(k, out _);
    Cmd(c, "UPDATE Users SET LastLogin=$t WHERE Id=$i", ("$t", Now()), ("$i", id)).ExecuteNonQuery();
    SetSession(x, id!, ver, !(b.TryGetProperty("keep", out var kp) && kp.ValueKind == JsonValueKind.False));
    return Results.Json(new { role });
});
// الطالب بيطلب حساب بنفسه، وما بيدخلش غير لما المدير يوافق
app.MapPost("/api/signup", (HttpContext x, JsonElement b) =>
{
    var name = Regex.Replace(Str(b, "name"), @"[\s\p{C}]+", " ").Trim(); var u = Str(b, "username").Trim().ToLowerInvariant(); var p = Str(b, "password");
    var k = "new|" + (x.Connection.RemoteIpAddress?.ToString() ?? "?");
    if (name.Length is < 2 or > 80) return Err(400, "اكتب اسمك عشان المدير يعرفك.");
    if (!Regex.IsMatch(u, @"^[\p{L}\p{N}._-]{3,30}\z")) return Err(400, "اسم المستخدم من 3 إلى 30 حرف أو رقم، من غير مسافات.");
    if (!GoodPw(p)) return Err(400, "كلمة السر لازم تكون 8 حروف أو أكتر.");
    if (Blocked(k, 20)) return Err(429, "طلبات كتير من نفس المكان. جرب بعد 10 دقايق.");
    Fail(k);
    using var c = Open();
    if ((long)Cmd(c, "SELECT COUNT(*) FROM Users WHERE Role='admin'").ExecuteScalar()! == 0) return Err(403, "البرنامج لسه بيتجهز. جرب بعدين.");
    if ((long)Cmd(c, "SELECT COUNT(*) FROM Signups").ExecuteScalar()! >= 200) return Err(429, "فيه طلبات كتير مستنية. كلّم المدير وجرب بعدين.");
    try
    {
        if (Cmd(c, "INSERT INTO Signups(Username,Name,Hash,At) SELECT $u,$n,$h,$t WHERE NOT EXISTS(SELECT 1 FROM Users WHERE Username=$u)", ("$u", u), ("$n", name), ("$h", HashPw(p)), ("$t", Now())).ExecuteNonQuery() == 0) return Err(409, "اسم المستخدم ده محجوز. جرب اسم تاني.");
    }
    catch (SqliteException e) when (e.SqliteErrorCode == 19) { return Err(409, "اسم المستخدم ده محجوز. جرب اسم تاني."); }
    return Results.Json(new { ok = true });
});
app.MapGet("/api/students/requests", () =>
{
    var l = new List<object>(); using var c = Open(); using var r = Cmd(c, "SELECT Id,Username,Name,At FROM Signups ORDER BY Id").ExecuteReader();
    while (r.Read()) l.Add(new { id = r.GetInt64(0), username = r.GetString(1), name = r.GetString(2), at = r.GetString(3) });
    return Results.Json(l);
});
app.MapPost("/api/students/requests/{n:long}", (long n) =>
{
    using var c = Open(); using var tx = c.BeginTransaction();
    int Run(string sql, params (string, object?)[] ps) { using var q = Cmd(c, sql, ps); q.Transaction = tx; return q.ExecuteNonQuery(); }
    try { if (Run("INSERT INTO Users(Id,Username,Name,Hash,Role,Created) SELECT $i,Username,Name,Hash,'student',$t FROM Signups WHERE Id=$n", ("$i", NewId()), ("$t", Now()), ("$n", n)) == 0) return Err(404, "الطلب ده مش موجود."); }
    catch (SqliteException e) when (e.SqliteErrorCode == 19) { return Err(409, "فيه حساب بنفس اسم المستخدم. ارفض الطلب وخليه يختار اسم تاني."); }
    Run("DELETE FROM Signups WHERE Id=$n", ("$n", n)); tx.Commit();
    return Results.Json(new { ok = true });
});
app.MapDelete("/api/students/requests/{n:long}", (long n) => { using var c = Open(); return Cmd(c, "DELETE FROM Signups WHERE Id=$n", ("$n", n)).ExecuteNonQuery() == 0 ? Err(404, "الطلب ده مش موجود.") : Results.Json(new { ok = true }); });
// إنشاء حساب المدير: شغالة بس طول ما مفيش مدير
app.MapGet("/api/setup", () => { using var c = Open(); return Results.Json(new { needed = (long)Cmd(c, "SELECT COUNT(*) FROM Users WHERE Role='admin'").ExecuteScalar()! == 0 }); });
app.MapPost("/api/setup", (HttpContext x, JsonElement b) =>
{
    var u = Str(b, "username").Trim().ToLowerInvariant(); var p = Str(b, "password"); var id = NewId();
    using var c = Open();
    if ((long)Cmd(c, "SELECT COUNT(*) FROM Users WHERE Role='admin'").ExecuteScalar()! > 0) return Err(403, "حساب المدير معمول قبل كده.");
    if (!Regex.IsMatch(u, @"^[\p{L}\p{N}._-]{3,30}\z")) return Err(400, "اسم المستخدم من 3 إلى 30 حرف أو رقم، من غير مسافات.");
    if (!GoodPw(p)) return Err(400, "كلمة السر لازم تكون 8 حروف أو أكتر.");
    // الشرط جوه نفس الأمر عشان لو طلبين وصلوا مع بعض يتعمل مدير واحد بس
    if (Cmd(c, "INSERT INTO Users(Id,Username,Name,Hash,Role,Created) SELECT $i,$u,'المدير',$h,'admin',$t WHERE NOT EXISTS(SELECT 1 FROM Users WHERE Role='admin')",
        ("$i", id), ("$u", u), ("$h", HashPw(p)), ("$t", Now())).ExecuteNonQuery() == 0) return Err(403, "حساب المدير معمول قبل كده.");
    SetSession(x, id, 1);
    return Results.Json(new { role = "admin" });
});
app.MapPost("/api/logout", (HttpContext x) => { x.Response.Cookies.Delete(Cookie); return Results.Json(new { ok = true }); });
app.MapGet("/api/me", (HttpContext x) => { var m = Cur(x); return Results.Json(new { username = m.Username, name = m.Name, role = m.Role }); });
app.MapPost("/api/password", (HttpContext x, JsonElement b) =>
{
    var m = Cur(x); var k = "pw|" + m.Id;
    if (Blocked(k, 8)) return Err(429, "محاولات كتير غلط. جرب بعد 10 دقايق.");
    if (!GoodPw(Str(b, "password"))) return Err(400, "كلمة السر الجديدة لازم تكون 8 حروف أو أكتر.");
    using var c = Open();
    if (!CheckPw(Str(b, "old"), (string)Cmd(c, "SELECT Hash FROM Users WHERE Id=$i", ("$i", m.Id)).ExecuteScalar()!)) { Fail(k); return Err(400, "كلمة السر الحالية غلط."); }
    // مفتاح الخزنة بيتغير مع كلمة السر في نفس العملية، عشان الباسوردات المحفوظة ما تضيعش
    var hasVault = (long)Cmd(c, "SELECT COUNT(*) FROM Docs WHERE UserId=$i AND Col='profile' AND Id='vault'", ("$i", m.Id)).ExecuteScalar()! > 0;
    var vault = b.TryGetProperty("vault", out var vk) && vk.ValueKind == JsonValueKind.Object && vk.GetRawText().Length < 2000 ? vk.GetRawText() : null;
    if (hasVault && vault is null && !(b.TryGetProperty("keepVault", out var kv) && kv.ValueKind == JsonValueKind.True)) return Err(400, "حدّث الصفحة وجرب تاني، عشان الباسوردات المحفوظة ما تتقفلش.");
    using var tx = c.BeginTransaction();
    using var up = Cmd(c, "UPDATE Users SET Hash=$h, Ver=Ver+1 WHERE Id=$i RETURNING Ver", ("$h", HashPw(Str(b, "password"))), ("$i", m.Id)); up.Transaction = tx;
    var ver = (long)up.ExecuteScalar()!;
    if (hasVault && vault is not null) { using var uv = Cmd(c, "UPDATE Docs SET Data=$d WHERE UserId=$i AND Col='profile' AND Id='vault'", ("$d", vault), ("$i", m.Id)); uv.Transaction = tx; uv.ExecuteNonQuery(); }
    tx.Commit();
    var left = (x.Request.Cookies[Cookie] ?? "").Split('.'); SetSession(x, m.Id, ver, left.Length == 4 && long.TryParse(left[2], out var ex) && ex > DateTimeOffset.UtcNow.AddHours(12).ToUnixTimeSeconds());
    return Results.Json(new { ok = true });
});

app.MapPost("/api/verify", (HttpContext x, JsonElement b) =>
{
    var k = "pw|" + Cur(x).Id; if (Blocked(k, 8)) return Err(429, "محاولات كتير غلط. جرب بعد 10 دقايق.");
    using var c = Open();
    if (!CheckPw(Str(b, "password"), (string)Cmd(c, "SELECT Hash FROM Users WHERE Id=$i", ("$i", Cur(x).Id)).ExecuteScalar()!)) { Fail(k); return Err(400, "باسورد الدخول غلط."); }
    return Results.Json(new { ok = true });
});

// إيميل بكرة لولي الأمر، الساعة 9 بالليل بتوقيت القاهرة
var cairo = TimeZoneInfo.TryFindSystemTimeZoneById("Africa/Cairo", out var tz) ? tz : TimeZoneInfo.FindSystemTimeZoneById("Egypt Standard Time");
string Seal(string s) { var n = RandomNumberGenerator.GetBytes(12); var d = Encoding.UTF8.GetBytes(s); var o = new byte[d.Length]; var t = new byte[16]; using var a = new AesGcm(key, 16); a.Encrypt(n, d, o, t); return Convert.ToBase64String([.. n, .. t, .. o]); }
string Unseal(string s) { var b = Convert.FromBase64String(s); var o = new byte[b.Length - 28]; using var a = new AesGcm(key, 16); a.Decrypt(b.AsSpan(0, 12), b.AsSpan(28), b.AsSpan(12, 16), o); return Encoding.UTF8.GetString(o); }
JsonElement? Smtp(SqliteConnection c) => Cmd(c, "SELECT V FROM Meta WHERE K='smtp'").ExecuteScalar() is string v ? JsonSerializer.Deserialize<JsonElement>(Unseal(v)) : null;
async Task Send(JsonElement s, string to, string subject, string text)
{
    var m = new MimeKit.MimeMessage(); m.From.Add(new MimeKit.MailboxAddress("منظم الطالب", Str(s, "from"))); m.To.Add(MimeKit.MailboxAddress.Parse(to)); m.Subject = subject; m.Body = new MimeKit.TextPart("plain") { Text = text };
    using var q = new MailKit.Net.Smtp.SmtpClient { Timeout = 20000, CheckCertificateRevocation = false }; var port = s.GetProperty("port").GetInt32();
    await q.ConnectAsync(Str(s, "host"), port, port == 465 ? MailKit.Security.SecureSocketOptions.SslOnConnect : MailKit.Security.SecureSocketOptions.StartTls);
    await q.AuthenticateAsync(Str(s, "user"), Str(s, "pass")); await q.SendAsync(new MailKit.SendRequest(m)); await q.DisconnectAsync(true);
}
static bool GoodMail(string e) => e.Length <= 120 && Regex.IsMatch(e, @"^[^\s@<>,;""]+@[^\s@<>,;""]+\.[A-Za-z]{2,}\z");
string? Tomorrow(SqliteConnection c, string parent, DateTime day)
{
    var b = new StringBuilder(); var kids = new List<(string id, string name)>();
    using (var r = Cmd(c, "SELECT u.Id,u.Name FROM Links l JOIN Users u ON u.Id=l.StudentId AND u.Active=1 WHERE l.ParentId=$p ORDER BY u.Name", ("$p", parent)).ExecuteReader()) while (r.Read()) kids.Add((r.GetString(0), r.GetString(1)));
    foreach (var k in kids)
    {
        var l = new List<string>(); var ex = new List<string>();
        using var r = Cmd(c, "SELECT Col,Data FROM Docs WHERE UserId=$s AND Col IN ('slots','upcoming')", ("$s", k.id)).ExecuteReader();
        while (r.Read())
        {
            var d = JsonSerializer.Deserialize<JsonElement>(r.GetString(1));
            if (r.GetString(0) == "upcoming") { if (Str(d, "date") == day.ToString("yyyy-MM-dd")) ex.Add("امتحان " + Str(d, "subject")); }
            else if (Str(d, "type") != "rest" && d.TryGetProperty("days", out var ds) && ds.ValueKind == JsonValueKind.Array && ds.EnumerateArray().Any(e => e.ValueKind == JsonValueKind.Number && e.GetInt32() == (int)day.DayOfWeek)) l.Add($"{Str(d, "from")} - {Str(d, "to")}  {Str(d, "title")}");
        }
        if (l.Count + ex.Count == 0) continue;
        l.Sort(StringComparer.Ordinal); b.Append(k.name).Append(":\n"); foreach (var e in ex.Concat(l)) b.Append("  • ").Append(e).Append('\n'); b.Append('\n');
    }
    return b.Length == 0 ? null : $"مساء الخير،\n\nده جدول بكرة {day:dd/MM/yyyy}:\n\n{b}عشان توقف الرسايل دي، افتح صفحتك في منظم الطالب واقفل «إيميل كل يوم».";
}
var mailLock = new SemaphoreSlim(1, 1);
async Task DailyMail()
{
    var now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, cairo); if (now.Hour < 21 || !await mailLock.WaitAsync(0)) return;
    try
    {
        using var c = Open(); if (Smtp(c) is not { } s) return; var day = now.ToString("yyyy-MM-dd"); var ps = new List<(string id, string mail)>();
        using (var r = Cmd(c, "SELECT Id,Email FROM Users WHERE Role='parent' AND Active=1 AND MailOn=1 AND Email IS NOT NULL AND Id NOT IN (SELECT UserId FROM MailLog WHERE Day=$d)", ("$d", day)).ExecuteReader()) while (r.Read()) ps.Add((r.GetString(0), r.GetString(1)));
        foreach (var p in ps)
            try { if (Tomorrow(c, p.id, now.Date.AddDays(1)) is { } t) await Send(s, p.mail, "جدول بكرة", t); Cmd(c, "INSERT OR IGNORE INTO MailLog VALUES($u,$d)", ("$u", p.id), ("$d", day)).ExecuteNonQuery(); }
            catch (Exception e) { app.Logger.LogError("Daily mail failed: {Type}", e.GetType().Name); }
    }
    finally { mailLock.Release(); }
}
_ = Task.Run(async () => { using var t = new PeriodicTimer(TimeSpan.FromMinutes(5)); do { try { await DailyMail(); } catch (Exception e) { app.Logger.LogError("Mail timer: {Type}", e.GetType().Name); } } while (await t.WaitForNextTickAsync(app.Lifetime.ApplicationStopping)); });
app.MapGet("/api/parents/smtp", () => { using var c = Open(); var s = Smtp(c); return Results.Json(new { ready = s is not null, host = s is { } v ? Str(v, "host") : "", port = s is { } w ? w.GetProperty("port").GetInt32() : 587, user = s is { } z ? Str(z, "user") : "" }); });
app.MapPost("/api/parents/smtp", async (JsonElement b) =>
{
    var port = b.TryGetProperty("port", out var pv) && pv.TryGetInt32(out var n) ? n : 0; var user = Str(b, "user").Trim(); var host = Str(b, "host").Trim(); var to = Str(b, "test").Trim(); var pass = Str(b, "pass");
    if (host.Length is 0 or > 200 || port is not (587 or 465)) return Err(400, "اكتب السيرفر، والبورت 587 أو 465.");
    if (!GoodMail(user)) return Err(400, "اليوزر لازم يكون إيميل كامل."); if (!GoodMail(to)) return Err(400, "اكتب إيميل صح نبعت له التجربة.");
    using var c = Open(); if (pass == "" && Smtp(c) is { } old && Str(old, "host") == host && Str(old, "user") == user) pass = Str(old, "pass"); if (pass == "") return Err(400, "اكتب كلمة سر الإيميل.");
    var j = JsonSerializer.SerializeToElement(new { host, port, user, pass, from = user });
    try { await Send(j, to, "تجربة من منظم الطالب", "الإيميل شغال. ولي الأمر يقدر دلوقتي يفعّل ملخص بكرة من صفحته."); }
    catch (Exception e) { return Err(400, e is MailKit.Security.AuthenticationException ? "الإيميل أو كلمة السر غلط. لو Gmail لازم App Password." : "الإيميل ما اتبعتش. راجع السيرفر والبورت وكلمة السر."); }
    Cmd(c, "INSERT INTO Meta VALUES('smtp',$v) ON CONFLICT(K) DO UPDATE SET V=$v", ("$v", Seal(j.GetRawText()))).ExecuteNonQuery();
    return Results.Json(new { ok = true });
});
app.MapGet("/api/children/mail", (HttpContext x) => { using var c = Open(); using var r = Cmd(c, "SELECT Email,MailOn FROM Users WHERE Id=$i", ("$i", Cur(x).Id)).ExecuteReader(); r.Read(); return Results.Json(new { email = r.IsDBNull(0) ? "" : r.GetString(0), on = r.GetInt64(1) == 1, ready = Smtp(c) is not null }); });
app.MapPost("/api/children/mail", (HttpContext x, JsonElement b) =>
{
    var on = b.TryGetProperty("on", out var o) && o.ValueKind == JsonValueKind.True; var e = Str(b, "email").Trim(); if (on && !GoodMail(e)) return Err(400, "اكتب إيميل صح.");
    using var c = Open(); Cmd(c, "UPDATE Users SET Email=$e,MailOn=$o WHERE Id=$i", ("$e", GoodMail(e) ? e : null), ("$o", on ? 1 : 0), ("$i", Cur(x).Id)).ExecuteNonQuery(); return Results.Json(new { ok = true });
});

// إدارة الطلبة وأولياء الأمور (المدير بس)
foreach (var (path, role) in new[] { ("/api/students", "student"), ("/api/parents", "parent") })
{
    app.MapGet(path, () =>
    {
        var l = new List<object>(); using var c = Open();
        using var r = Cmd(c, "SELECT Id,Username,Name,Active,LastLogin,(SELECT GROUP_CONCAT(StudentId) FROM Links WHERE ParentId=Users.Id) FROM Users WHERE Role=$r ORDER BY Name", ("$r", role)).ExecuteReader();
        while (r.Read()) l.Add(new { id = r.GetString(0), username = r.GetString(1), name = r.GetString(2), active = r.GetInt64(3) == 1, lastLogin = r.IsDBNull(4) ? null : r.GetString(4), children = r.IsDBNull(5) ? [] : r.GetString(5).Split(',') });
        return Results.Json(l);
    });
    app.MapPost(path, (JsonElement b) => Save(null, b, role));
    app.MapPut(path + "/{id}", (string id, JsonElement b) => Save(id, b, role));
    app.MapDelete(path + "/{id}", (string id) =>
    {
        using var c = Open();
        return Cmd(c, "DELETE FROM Users WHERE Id=$i AND Role=$r", ("$i", id), ("$r", role)).ExecuteNonQuery() == 0 ? Err(404, "الحساب ده مش موجود.") : Results.Json(new { ok = true });
    });
}
IResult Save(string? id, JsonElement b, string role)
{
    var name = Str(b, "name").Trim(); var u = Str(b, "username").Trim().ToLowerInvariant(); var p = Str(b, "password");
    var active = !(b.TryGetProperty("active", out var a) && a.ValueKind == JsonValueKind.False);
    if (name.Length is 0 or > 80) return Err(400, "اكتب الاسم.");
    if (!Regex.IsMatch(u, @"^[\p{L}\p{N}._-]{3,30}\z")) return Err(400, "اسم المستخدم من 3 إلى 30 حرف أو رقم، من غير مسافات.");
    if ((id is null || p != "") && !GoodPw(p)) return Err(400, "كلمة السر لازم تكون 8 حروف أو أكتر.");
    var kids = role == "parent" && b.TryGetProperty("children", out var k) && k.ValueKind == JsonValueKind.Array ? k.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).Distinct().Take(20).ToList() : [];
    if (role == "parent" && kids.Count == 0) return Err(400, "اختار الطالب اللي تبعه الحساب ده.");
    using var c = Open(); using var tx = c.BeginTransaction();
    int Run(string sql, params (string, object?)[] ps) { using var q = Cmd(c, sql, ps); q.Transaction = tx; return q.ExecuteNonQuery(); }
    try
    {
        if (id is null)
            Run("INSERT INTO Users(Id,Username,Name,Hash,Role,Active,Created) VALUES($i,$u,$n,$h,$r,$a,$t)", ("$i", id = NewId()), ("$u", u), ("$n", name), ("$h", HashPw(p)), ("$r", role), ("$a", active ? 1 : 0), ("$t", Now()));
        // تغيير كلمة السر أو الإيقاف بيخرّج صاحب الحساب من كل الأجهزة
        else if (Run("UPDATE Users SET Username=$u, Name=$n, Hash=COALESCE($h,Hash), Ver=Ver+CASE WHEN $h IS NOT NULL OR $a=0 THEN 1 ELSE 0 END, Active=$a WHERE Id=$i AND Role=$r",
            ("$i", id), ("$u", u), ("$n", name), ("$h", p == "" ? null : HashPw(p)), ("$a", active ? 1 : 0), ("$r", role)) == 0) return Err(404, "الحساب ده مش موجود.");
        if (role == "parent")
        {
            Run("DELETE FROM Links WHERE ParentId=$p", ("$p", id));
            foreach (var s in kids) Run("INSERT INTO Links SELECT $p,Id FROM Users WHERE Id=$s AND Role='student'", ("$p", id), ("$s", s));
        }
        tx.Commit();
    }
    catch (SqliteException e) when (e.SqliteErrorCode == 19) { return Err(409, "اسم المستخدم ده موجود قبل كده."); }
    return Results.Json(new { id });
}

// مكان الطالب: هو اللي بيبعته من جهازه، وبيتمسح بعد 7 أيام
app.MapPost("/api/loc", (HttpContext x, JsonElement b) =>
{
    var kind = Str(b, "kind"); var me = Cur(x);
    if (!kinds.Contains(kind)) return Err(400, "البيانات مش مظبوطة.");
    double? Num(string k, double max) => b.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && Math.Abs(d) <= max ? d : null;
    double? lat = Num("lat", 90), lng = Num("lng", 180);
    if (lat is null || lng is null) { lat = lng = null; if (kind is "track") return Err(400, "المكان ناقص."); }
    using var c = Open();
    if (kind != "sos" && (long)Cmd(c, "SELECT COUNT(*) FROM Locs WHERE UserId=$u AND At>$t", ("$u", me.Id), ("$t", DateTime.UtcNow.AddMinutes(-10).ToString("yyyy-MM-ddTHH:mm:ssZ"))).ExecuteScalar()! > 60) return Err(429, "استنى شوية وجرب تاني.");
    var id = (long)Cmd(c, "INSERT INTO Locs(UserId,At,Kind,Lat,Lng,Acc,Note) VALUES($u,$t,$k,$a,$o,$c,$n) RETURNING Id", ("$n", kind == "ride" && b.TryGetProperty("to", out var to) && to.ValueKind == JsonValueKind.Object && to.GetRawText().Length < 500 ? to.GetRawText() : null), ("$u", me.Id), ("$t", Now()), ("$k", kind), ("$a", lat), ("$o", lng), ("$c", Num("acc", 1e7))).ExecuteScalar()!;
    Cmd(c, "DELETE FROM Locs WHERE At<$t", ("$t", DateTime.UtcNow.AddDays(-7).ToString("yyyy-MM-ddTHH:mm:ssZ"))).ExecuteNonQuery();
    return Results.Json(new { id });
});
app.MapGet("/api/loc", (HttpContext x) => { using var c = Open(); return Results.Json(LocsOf(c, Cur(x).Id, 400)); });
List<object> LocsOf(SqliteConnection c, string id, int max)
{
    var l = new List<object>();
    using var r = Cmd(c, "SELECT Id,At,Kind,Lat,Lng,Acc,SeenBy,Note FROM Locs WHERE UserId=$s ORDER BY Id DESC LIMIT $m", ("$s", id), ("$m", max)).ExecuteReader();
    while (r.Read()) l.Add(new { id = r.GetInt64(0), at = r.GetString(1), kind = r.GetString(2), lat = r.IsDBNull(3) ? (double?)null : r.GetDouble(3), lng = r.IsDBNull(4) ? (double?)null : r.GetDouble(4), acc = r.IsDBNull(5) ? (double?)null : r.GetDouble(5), seenBy = r.IsDBNull(6) ? null : r.GetString(6), to = r.IsDBNull(7) ? (JsonElement?)null : JsonSerializer.Deserialize<JsonElement>(r.GetString(7)) });
    return l;
}
// الطالب يعرف مين يقدر يشوف مكانه، وهل حد شاف آخر استغاثة
app.MapGet("/api/family", (HttpContext x) =>
{
    var l = new List<string>(); using var c = Open();
    using (var r = Cmd(c, "SELECT u.Name FROM Links l JOIN Users u ON u.Id=l.ParentId AND u.Active=1 WHERE l.StudentId=$s ORDER BY u.Name", ("$s", Cur(x).Id)).ExecuteReader()) while (r.Read()) l.Add(r.GetString(0));
    var seen = Cmd(c, "SELECT SeenBy FROM Locs WHERE UserId=$s AND Kind='sos' ORDER BY Id DESC LIMIT 1", ("$s", Cur(x).Id)).ExecuteScalar() as string;
    var cheers = new List<object>(); var decisions = new Dictionary<string, object>();
    using (var r = Cmd(c, "SELECT n.Id,u.Name,n.Text,n.Stars,n.At FROM Notes n JOIN Users u ON u.Id=n.ParentId WHERE n.StudentId=$s ORDER BY n.Id DESC", ("$s", Cur(x).Id)).ExecuteReader()) while (r.Read()) cheers.Add(new { id = r.GetInt64(0), from = r.GetString(1), text = r.GetString(2), stars = r.GetInt64(3), at = r.GetString(4) });
    using (var r = Cmd(c, "SELECT Ref,Ok,ByName FROM Decisions WHERE StudentId=$s", ("$s", Cur(x).Id)).ExecuteReader()) while (r.Read()) decisions[r.GetString(0)] = new { ok = r.GetInt64(1) == 1, by = r.GetString(2) };
    return Results.Json(new { parents = l, sosSeen = seen, cheers, decisions });
});
// ولي الأمر: أولاده المربوطين بحسابه بس
app.MapGet("/api/children", (HttpContext x) =>
{
    var l = new List<object>(); using var c = Open(); var kids = new List<(string id, string name)>();
    using (var r = Cmd(c, "SELECT u.Id,u.Name FROM Links l JOIN Users u ON u.Id=l.StudentId WHERE l.ParentId=$p ORDER BY u.Name", ("$p", Cur(x).Id)).ExecuteReader()) while (r.Read()) kids.Add((r.GetString(0), r.GetString(1)));
    foreach (var k in kids)
    {
        var locs = LocsOf(c, k.id, 400); var friends = new List<JsonElement>(); var places = new List<JsonElement>(); JsonElement? av = null;
        using (var r = Cmd(c, "SELECT Col,Data FROM Docs WHERE UserId=$s AND (Col IN ('friends','places') OR (Col='profile' AND Id='me'))", ("$s", k.id)).ExecuteReader())
            while (r.Read()) { var d = JsonSerializer.Deserialize<JsonElement>(r.GetString(1)); if (r.GetString(0) == "friends") friends.Add(d); else if (r.GetString(0) == "places") places.Add(d); else av = d; }
        var claims = new List<object>();
        using (var r = Cmd(c, "SELECT Id,Data FROM Docs WHERE UserId=$s AND Col='claims' AND Id NOT IN (SELECT Ref FROM Decisions WHERE StudentId=$s) LIMIT 30", ("$s", k.id)).ExecuteReader())
            while (r.Read()) claims.Add(new { id = r.GetString(0), data = JsonSerializer.Deserialize<JsonElement>(r.GetString(1)) });
        var groups = new List<object>(); var off = (long)Cmd(c, "SELECT TalkOff FROM Users WHERE Id=$s", ("$s", k.id)).ExecuteScalar()! == 1;
        using (var r = Cmd(c, "SELECT h.Name,h.Pair,(SELECT GROUP_CONCAT(u.Name,'، ') FROM ChatMembers m JOIN Users u ON u.Id=m.UserId WHERE m.ChatId=h.Id AND m.UserId<>$s) FROM Chats h JOIN ChatMembers x ON x.ChatId=h.Id AND x.UserId=$s", ("$s", k.id)).ExecuteReader())
            while (r.Read()) groups.Add(new { name = r.GetInt64(1) == 1 ? "كلام خاص" : r.GetString(0), members = r.IsDBNull(2) ? "" : r.GetString(2) });
        l.Add(new { k.id, k.name, avatar = av, locs, friends, places, claims, groups, talkOff = off });
    }
    return Results.Json(l);
});
app.MapPost("/api/children/{id}/seen", (HttpContext x, string id) =>
{
    using var c = Open();
    Cmd(c, "UPDATE Locs SET SeenBy=$n WHERE UserId=$s AND Kind='sos' AND SeenBy IS NULL AND EXISTS(SELECT 1 FROM Links WHERE ParentId=$p AND StudentId=$s)", ("$n", Cur(x).Name), ("$s", id), ("$p", Cur(x).Id)).ExecuteNonQuery();
    return Results.Json(new { ok = true });
});

bool Mine(SqliteConnection c, HttpContext x, string id) => (long)Cmd(c, "SELECT COUNT(*) FROM Links WHERE ParentId=$p AND StudentId=$s", ("$p", Cur(x).Id), ("$s", id)).ExecuteScalar()! > 0;
// موافقة ولي الأمر على الجايزة
app.MapPost("/api/children/{id}/claim", (HttpContext x, string id, JsonElement b) =>
{
    using var c = Open(); var ok = b.TryGetProperty("ok", out var o) && o.ValueKind == JsonValueKind.True;
    if (!Mine(c, x, id) || (long)Cmd(c, "SELECT COUNT(*) FROM Docs WHERE UserId=$s AND Col='claims' AND Id=$r", ("$s", id), ("$r", Str(b, "ref"))).ExecuteScalar()! == 0) return Err(404, "الجايزة دي مش موجودة.");
    Cmd(c, "INSERT OR IGNORE INTO Decisions VALUES($s,$r,$o,$n)", ("$s", id), ("$r", Str(b, "ref")), ("$o", ok ? 1 : 0), ("$n", Cur(x).Name)).ExecuteNonQuery();
    return Results.Json(new { ok = true });
});
// رسالة تشجيع ومعاها نجوم، بحد أقصى 50 نجمة في اليوم لكل طالب
app.MapPost("/api/children/{id}/cheer", (HttpContext x, string id, JsonElement b) =>
{
    var t = Str(b, "text").Trim(); var stars = b.TryGetProperty("stars", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : -1;
    if (t.Length is 0 or > 200) return Err(400, "اكتب رسالة لحد 200 حرف.");
    if (stars is not (0 or 5 or 10 or 20)) return Err(400, "عدد النجوم مش مظبوط.");
    using var c = Open(); if (!Mine(c, x, id)) return Err(404, "الحساب ده مش موجود.");
    var day = DateTime.UtcNow.AddHours(-24).ToString("yyyy-MM-ddTHH:mm:ssZ");
    using var q = Cmd(c, "SELECT COALESCE(SUM(Stars),0),COUNT(*) FROM Notes WHERE StudentId=$s AND At>$t", ("$s", id), ("$t", day)).ExecuteReader(); q.Read();
    if (q.GetInt64(0) + stars > 50) return Err(400, "الحد 50 نجمة في اليوم، عشان النجوم تفضل ليها قيمة. ابعت الرسالة من غير نجوم.");
    if (q.GetInt64(1) >= 30) return Err(429, "كفاية رسايل النهارده.");
    Cmd(c, "INSERT INTO Notes(StudentId,ParentId,At,Text,Stars) VALUES($s,$p,$t,$x,$n)", ("$s", id), ("$p", Cur(x).Id), ("$t", Now()), ("$x", t), ("$n", stars)).ExecuteNonQuery();
    return Results.Json(new { ok = true });
});
app.MapGet("/api/children/{id}/report", (HttpContext x, string id) =>
{
    using var c = Open(); if (!Mine(c, x, id)) return Err(404, "الحساب ده مش موجود.");
    var d = new Dictionary<string, Dictionary<string, JsonElement>> { ["exams"] = [], ["done"] = [], ["upcoming"] = [] };
    using var r = Cmd(c, "SELECT Col,Id,Data FROM Docs WHERE UserId=$s AND (Col IN ('exams','upcoming') OR (Col='done' AND Id>=$f))", ("$s", id), ("$f", DateTime.UtcNow.AddDays(-65).ToString("yyyy-MM-dd"))).ExecuteReader();
    while (r.Read()) d[r.GetString(0)][r.GetString(1)] = JsonSerializer.Deserialize<JsonElement>(r.GetString(2));
    return Results.Json(d);
});
// التطبيق بيسأل هنا عن أي جديد عشان يطلّع إشعار لولي الأمر
app.MapGet("/api/alerts", async (HttpContext x, long? after, int? v, int? wait) =>
{
    // لو مفيش جديد بنستنى شوية قبل الرد، عشان الرن يوصل في ساعته
    if (Cur(x).Role == "student" && wait > 0 && after is not null)
    {
        var (sid, box) = Sub(Cur(x).Id);
        try
        {
            bool any; using (var w = Open()) any = (long)Cmd(w, "SELECT COUNT(*) FROM Msgs g JOIN ChatMembers m ON m.ChatId=g.ChatId AND m.UserId=$u WHERE g.Id>$a AND g.Id>m.Seen AND g.UserId<>$u", ("$u", Cur(x).Id), ("$a", after)).ExecuteScalar()! > 0;
            using var ct = CancellationTokenSource.CreateLinkedTokenSource(x.RequestAborted, app.Lifetime.ApplicationStopping); ct.CancelAfter(TimeSpan.FromSeconds(Math.Min(wait.Value, 25)));
            while (!any) any = (await box.Reader.ReadAsync(ct.Token)).StartsWith("{\"t\":\"m\"");
        }
        catch (Exception e) when (e is OperationCanceledException or ChannelClosedException) { }
        finally { Unsub(Cur(x).Id, sid); }
    }
    using var c = Open(); var l = new List<object>();
    if (Cur(x).Role == "student")
    {
        var top = (long)Cmd(c, "SELECT COALESCE(MAX(Id),0) FROM Msgs").ExecuteScalar()!;
        using var q = Cmd(c, "SELECT g.Id,u.Name,g.Kind,g.At FROM Msgs g JOIN ChatMembers m ON m.ChatId=g.ChatId AND m.UserId=$u JOIN Users u ON u.Id=g.UserId JOIN Users me ON me.Id=$u AND me.TalkOff=0 WHERE $a IS NOT NULL AND g.Id>$a AND g.Id>m.Seen AND g.UserId<>$u ORDER BY g.Id LIMIT 20", ("$u", Cur(x).Id), ("$a", after)).ExecuteReader();
        while (q.Read()) l.Add(new { id = q.GetInt64(0), name = q.GetString(1), kind = q.GetString(2), at = q.GetString(3) });
        return Results.Json(new { last = top, items = l });
    }
    if (Cur(x).Role == "admin")
    {
        var top = (long)Cmd(c, "SELECT COALESCE(MAX(Id),0) FROM Signups").ExecuteScalar()!;
        if ((v ?? 1) >= 3) { using var q = Cmd(c, "SELECT Id,Name,At FROM Signups WHERE Id>$a ORDER BY Id LIMIT 20", ("$a", after ?? 0)).ExecuteReader(); while (q.Read()) l.Add(new { id = q.GetInt64(0), name = q.GetString(1), kind = "signup", at = q.GetString(2) }); }
        return Results.Json(new { last = top, items = l });
    }
    var last = (long)Cmd(c, "SELECT COALESCE(MAX(Id),0) FROM Locs").ExecuteScalar()!;
    using var r = Cmd(c, "SELECT o.Id,u.Name,o.Kind,o.At FROM Locs o JOIN Links k ON k.StudentId=o.UserId AND k.ParentId=$p JOIN Users u ON u.Id=o.UserId WHERE o.Kind<>'track' AND (o.Kind<>'report' OR $v>=2) AND (($a IS NOT NULL AND o.Id>$a) OR ($a IS NULL AND o.Kind='sos' AND o.SeenBy IS NULL AND o.At>$t)) ORDER BY o.Id LIMIT 20",
        ("$p", Cur(x).Id), ("$v", v ?? 1), ("$a", after), ("$t", DateTime.UtcNow.AddHours(-2).ToString("yyyy-MM-ddTHH:mm:ssZ"))).ExecuteReader();
    while (r.Read()) l.Add(new { id = r.GetInt64(0), name = r.GetString(1), kind = r.GetString(2), at = r.GetString(3) });
    return Results.Json(new { last, items = l });
});
app.MapPost("/api/children/{id}/talk", (HttpContext x, string id, JsonElement b) =>
{
    using var c = Open(); if (!Mine(c, x, id)) return Err(404, "الحساب ده مش موجود.");
    Cmd(c, "UPDATE Users SET TalkOff=$o WHERE Id=$s", ("$o", b.TryGetProperty("off", out var o) && o.ValueKind == JsonValueKind.True ? 1 : 0), ("$s", id)).ExecuteNonQuery(); return Results.Json(new { ok = true });
});

// كلام الصحاب: الإضافة بكود مؤقت من موبايل صاحبه بس، والرسايل بتتمسح بعد 7 أيام
const string Letters = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
app.MapPost("/api/talk/code", (HttpContext x) =>
{
    using var c = Open(); var code = RandomNumberGenerator.GetString(Letters, 8);
    Cmd(c, "INSERT INTO Invites VALUES($c,$u,$e) ON CONFLICT(UserId) DO UPDATE SET Code=$c,Exp=$e", ("$c", code), ("$u", Cur(x).Id), ("$e", DateTime.UtcNow.AddMinutes(10).ToString("yyyy-MM-ddTHH:mm:ssZ"))).ExecuteNonQuery();
    return Results.Json(new { code });
});
app.MapPost("/api/talk/add", (HttpContext x, JsonElement b) =>
{
    var me = Cur(x).Id; var k = "add|" + me; if (Blocked(k, 10)) return Err(429, "جربت كتير. استنى 10 دقايق.");
    using var c = Open(); string? id = null, name = null, av = null;
    using (var r = Cmd(c, "SELECT u.Id,u.Name,(SELECT Data FROM Docs WHERE UserId=u.Id AND Col='profile' AND Id='me') FROM Invites i JOIN Users u ON u.Id=i.UserId AND u.Active=1 AND u.Role='student' AND u.TalkOff=0 WHERE i.Code=$c AND i.Exp>$n", ("$c", Str(b, "code").Trim().ToUpperInvariant()), ("$n", Now())).ExecuteReader())
        if (r.Read()) { id = r.GetString(0); name = r.GetString(1); av = r.IsDBNull(2) ? null : r.GetString(2); }
    if (id is null) { Fail(k); return Err(404, "الكود غلط أو خلص وقته. خلّي صاحبك يفتح كود جديد."); }
    if (id == me) return Err(400, "ده كودك انت يا معلم!");
    if (b.TryGetProperty("ok", out var o) && o.ValueKind == JsonValueKind.True) Cmd(c, "INSERT OR IGNORE INTO Buddies VALUES($a,$b); INSERT OR IGNORE INTO Buddies VALUES($b,$a)", ("$a", me), ("$b", id)).ExecuteNonQuery();
    return Results.Json(new { name, avatar = av is null ? (JsonElement?)null : JsonSerializer.Deserialize<JsonElement>(av) });
});
app.MapGet("/api/talk", (HttpContext x) =>
{
    var me = Cur(x).Id; using var c = Open(); var buddies = new List<object>(); var chats = new List<object>();
    using (var r = Cmd(c, "SELECT u.Id,u.Name,(SELECT Data FROM Docs WHERE UserId=u.Id AND Col='profile' AND Id='me') FROM Buddies b JOIN Users u ON u.Id=b.B AND u.Active=1 WHERE b.A=$m ORDER BY u.Name", ("$m", me)).ExecuteReader())
        while (r.Read()) buddies.Add(new { id = r.GetString(0), name = r.GetString(1), avatar = r.IsDBNull(2) ? (JsonElement?)null : JsonSerializer.Deserialize<JsonElement>(r.GetString(2)) });
    using (var r = Cmd(c, @"SELECT h.Id,h.Name,h.Pair,(SELECT GROUP_CONCAT(u.Name,'، ') FROM ChatMembers m JOIN Users u ON u.Id=m.UserId WHERE m.ChatId=h.Id AND m.UserId<>$m),
        (SELECT COUNT(*) FROM Msgs g WHERE g.ChatId=h.Id AND g.Id>x.Seen AND g.UserId<>$m),
        (SELECT MAX(g.Id) FROM Msgs g WHERE g.ChatId=h.Id AND g.Id>x.Seen AND g.UserId<>$m AND g.Kind='ring' AND g.At>$t), COALESCE((SELECT MAX(Id) FROM Msgs WHERE ChatId=h.Id),0) L,
        (SELECT Kind FROM Msgs WHERE ChatId=h.Id ORDER BY Id DESC LIMIT 1),(SELECT CASE WHEN Kind='text' THEN substr(Body,1,80) ELSE '' END FROM Msgs WHERE ChatId=h.Id ORDER BY Id DESC LIMIT 1)
        FROM Chats h JOIN ChatMembers x ON x.ChatId=h.Id AND x.UserId=$m ORDER BY L DESC", ("$m", me), ("$t", DateTime.UtcNow.AddMinutes(-2).ToString("yyyy-MM-ddTHH:mm:ssZ"))).ExecuteReader())
        while (r.Read()) { var pair = r.GetInt64(2) == 1; var who = r.IsDBNull(3) ? "" : r.GetString(3); chats.Add(new { id = r.GetString(0), name = pair ? who == "" ? "صاحبك خرج" : who : r.GetString(1), pair, members = who, unread = r.GetInt64(4), ring = r.IsDBNull(5) ? (long?)null : r.GetInt64(5), last = r.GetInt64(6), kind = r.IsDBNull(7) ? "" : r.GetString(7), text = r.IsDBNull(8) ? "" : r.GetString(8) }); }
    return Results.Json(new { buddies, chats });
});
// القناة المباشرة: كل موبايل فاتح البرنامج ليه صندوق في الذاكرة، والصوت المباشر بيعدّي منه من غير ما يتخزن
(Guid, Channel<string>) Sub(string u)
{
    var id = Guid.NewGuid(); var ch = Channel.CreateBounded<string>(new BoundedChannelOptions(200) { FullMode = BoundedChannelFullMode.DropOldest });
    hub.GetOrAdd(u, _ => new())[id] = ch; return (id, ch);
}
void Unsub(string u, Guid id) { if (hub.TryGetValue(u, out var m)) m.TryRemove(id, out _); }
int Push(SqliteConnection c, string chat, User me, Func<string, string> ev)
{
    var g = Cmd(c, "SELECT CASE WHEN Pair=1 THEN '' ELSE Name END FROM Chats WHERE Id=$c", ("$c", chat)).ExecuteScalar() as string ?? ""; string? text = null; var n = 0;
    using var r = Cmd(c, "SELECT u.Id FROM ChatMembers m JOIN Users u ON u.Id=m.UserId AND u.Active=1 AND u.TalkOff=0 WHERE m.ChatId=$c AND u.Id<>$u", ("$c", chat), ("$u", me.Id)).ExecuteReader();
    while (r.Read()) if (hub.TryGetValue(r.GetString(0), out var boxes) && !boxes.IsEmpty) { n++; text ??= ev(g); foreach (var b in boxes.Values) b.Writer.TryWrite(text); }
    return n;
}
app.MapGet("/api/talk/live", async (HttpContext x) =>
{
    var me = Cur(x).Id; if (hub.TryGetValue(me, out var have) && have.Count >= 8) { x.Response.StatusCode = 429; return; }
    x.Response.ContentType = "text/event-stream"; x.Response.Headers.CacheControl = "no-store, no-transform"; x.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
    var (id, box) = Sub(me);
    try
    {
        // كل 10 دقايق بيتصل من جديد، فلو الحساب اتقفل القناة بتقفل
        using var ct = CancellationTokenSource.CreateLinkedTokenSource(x.RequestAborted, app.Lifetime.ApplicationStopping); ct.CancelAfter(TimeSpan.FromMinutes(10));
        async Task Put(string s) { await x.Response.WriteAsync("data: " + s + "\n\n", ct.Token); await x.Response.Body.FlushAsync(ct.Token); }
        await Put("{\"t\":\"hi\"}"); var next = box.Reader.ReadAsync(ct.Token).AsTask();
        while (true)
            if (await Task.WhenAny(next, Task.Delay(15000, ct.Token)) == next) { await Put(await next); next = box.Reader.ReadAsync(ct.Token).AsTask(); }
            else { ct.Token.ThrowIfCancellationRequested(); await Put("{\"t\":\"p\"}"); }
    }
    catch (Exception e) when (e is OperationCanceledException or IOException) { }
    finally { Unsub(me, id); }
});
bool Buddy(SqliteConnection c, string a, string b) => (long)Cmd(c, "SELECT COUNT(*) FROM Buddies WHERE A=$a AND B=$b", ("$a", a), ("$b", b)).ExecuteScalar()! > 0;
bool InChat(SqliteConnection c, string chat, string u) => (long)Cmd(c, "SELECT COUNT(*) FROM ChatMembers WHERE ChatId=$c AND UserId=$u", ("$c", chat), ("$u", u)).ExecuteScalar()! > 0;
app.MapPost("/api/talk/chat", (HttpContext x, JsonElement b) =>
{
    var me = Cur(x).Id; var name = Str(b, "name").Trim(); using var c = Open();
    var ids = b.TryGetProperty("ids", out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).Distinct().Where(i => i != me).ToList() : [];
    if (ids.Count is 0 or > 11) return Err(400, "اختار من صاحب واحد لحد 11."); if (ids.Any(i => !Buddy(c, me, i))) return Err(400, "تقدر تضيف صحابك اللي مسحت كودهم بس.");
    var pair = name == ""; if (name.Length > 30) return Err(400, "اسم الجروب طويل."); if (pair && ids.Count > 1) return Err(400, "اكتب اسم الجروب.");
    if (pair && Cmd(c, "SELECT h.Id FROM Chats h JOIN ChatMembers a ON a.ChatId=h.Id AND a.UserId=$a JOIN ChatMembers b ON b.ChatId=h.Id AND b.UserId=$b WHERE h.Pair=1", ("$a", me), ("$b", ids[0])).ExecuteScalar() is string old) return Results.Json(new { id = old });
    if ((long)Cmd(c, "SELECT COUNT(*) FROM ChatMembers WHERE UserId=$u", ("$u", me)).ExecuteScalar()! >= 60) return Err(400, "عندك جروبات كتير، اخرج من واحد الأول.");
    var id = NewId(); using var tx = c.BeginTransaction();
    void Run(string s, params (string, object?)[] p) { using var q = Cmd(c, s, p); q.Transaction = tx; q.ExecuteNonQuery(); }
    Run("INSERT INTO Chats VALUES($i,$n,$p)", ("$i", id), ("$n", name), ("$p", pair ? 1 : 0)); foreach (var u in ids.Append(me)) Run("INSERT INTO ChatMembers(ChatId,UserId) VALUES($i,$u)", ("$i", id), ("$u", u)); tx.Commit();
    return Results.Json(new { id });
});
app.MapDelete("/api/talk/chat/{id}", (HttpContext x, string id) => { using var c = Open(); Cmd(c, "DELETE FROM ChatMembers WHERE ChatId=$c AND UserId=$u; DELETE FROM Chats WHERE Id NOT IN (SELECT ChatId FROM ChatMembers)", ("$c", id), ("$u", Cur(x).Id)).ExecuteNonQuery(); return Results.Json(new { ok = true }); });
app.MapDelete("/api/talk/buddy/{id}", (HttpContext x, string id) =>
{
    using var c = Open(); Cmd(c, "DELETE FROM Buddies WHERE (A=$a AND B=$b) OR (A=$b AND B=$a); DELETE FROM Chats WHERE Pair=1 AND Id IN (SELECT m.ChatId FROM ChatMembers m JOIN ChatMembers n ON n.ChatId=m.ChatId AND n.UserId=$b WHERE m.UserId=$a)", ("$a", Cur(x).Id), ("$b", id)).ExecuteNonQuery(); return Results.Json(new { ok = true });
});
app.MapGet("/api/talk/chat/{id}", (HttpContext x, string id, long? after) =>
{
    using var c = Open(); var me = Cur(x).Id; if (!InChat(c, id, me)) return Err(404, "الجروب ده مش موجود."); var l = new List<object>(); long last = after ?? 0;
    using (var r = Cmd(c, "SELECT * FROM (SELECT g.Id,g.At,g.Kind,g.Body,u.Name,g.UserId=$m,(SELECT Data FROM Docs WHERE UserId=u.Id AND Col='profile' AND Id='me') FROM Msgs g JOIN Users u ON u.Id=g.UserId WHERE g.ChatId=$c AND g.Id>$a ORDER BY g.Id DESC LIMIT 80) ORDER BY 1", ("$m", me), ("$c", id), ("$a", last)).ExecuteReader())
        while (r.Read()) { last = r.GetInt64(0); l.Add(new { id = last, at = r.GetString(1), kind = r.GetString(2), text = r.GetString(2) == "voice" ? "" : r.GetString(3), s = r.GetString(2) == "voice" && r.GetString(3).Split('|') is { Length: 2 } sp ? sp[1] : null, name = r.GetString(4).Split(' ')[0], me = r.GetInt64(5) == 1, avatar = r.IsDBNull(6) ? (JsonElement?)null : JsonSerializer.Deserialize<JsonElement>(r.GetString(6)) }); }
    if (l.Count > 0) Cmd(c, "UPDATE ChatMembers SET Seen=MAX(Seen,$l) WHERE ChatId=$c AND UserId=$u", ("$l", last), ("$c", id), ("$u", me)).ExecuteNonQuery();
    return Results.Json(l);
});
IResult Post(HttpContext x, string id, string kind, string body, byte[]? voice)
{
    using var c = Open(); var me = Cur(x).Id; if (!InChat(c, id, me)) return Err(404, "الجروب ده مش موجود."); string Ago(double s) => DateTime.UtcNow.AddSeconds(-s).ToString("yyyy-MM-ddTHH:mm:ssZ");
    if ((long)Cmd(c, "SELECT COUNT(*) FROM Msgs WHERE UserId=$u AND At>$t", ("$u", me), ("$t", Ago(60))).ExecuteScalar()! >= 30) return Err(429, "براحة شوية! استنى دقيقة.");
    if (kind == "ring")
    {
        var h = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, cairo).Hour; if (h is >= 22 or < 7) return Err(400, "الوقت متأخر وصحابك نايمين. ابعت رسالة أحسن.");
        if ((long)Cmd(c, "SELECT COUNT(*) FROM Msgs WHERE UserId=$u AND ChatId=$c AND Kind='ring' AND At>$t", ("$u", me), ("$c", id), ("$t", Ago(60))).ExecuteScalar()! > 0) return Err(429, "لسه رانن حالًا، استنى دقيقة.");
    }
    var n = (long)Cmd(c, "INSERT INTO Msgs(ChatId,UserId,At,Kind,Body,Voice) VALUES($c,$u,$t,$k,$b,$v) RETURNING Id", ("$c", id), ("$u", me), ("$t", Now()), ("$k", kind), ("$b", body), ("$v", voice)).ExecuteScalar()!;
    Cmd(c, "DELETE FROM Msgs WHERE At<$t", ("$t", Ago(7 * 86400))).ExecuteNonQuery();
    Push(c, id, Cur(x), g => JsonSerializer.Serialize(new { t = "m", c = id, id = n, k = kind, n = Cur(x).Name.Split(' ')[0], g, x = kind == "text" ? body.Length > 80 ? body[..80] : body : "", s = kind == "voice" && body.Split('|') is { Length: 2 } sp ? sp[1] : null }));
    return Results.Json(new { id = n });
}
app.MapPost("/api/talk/chat/{id}", (HttpContext x, string id, JsonElement b) =>
{
    if (Str(b, "kind") == "ring") return Post(x, id, "ring", "", null);
    var t = Str(b, "text").Trim(); return t.Length is 0 or > 1000 ? Err(400, "اكتب رسالة لحد 1000 حرف.") : Post(x, id, "text", t, null);
});
var flow = new ConcurrentDictionary<string, (long win, int n)>();
static bool Sid(string? s) => s is not null && Regex.IsMatch(s, @"^[a-z0-9]{6,30}\z");
app.MapPost("/api/talk/chat/{id}/live", async (HttpContext x, string id, string? s, int? i, int? e) =>
{
    var me = Cur(x); if (!Sid(s) || i is not (>= 0 and < 1000)) return Err(400, "الطلب ناقص.");
    var w = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 10; if (flow.AddOrUpdate(me.Id, (w, 1), (_, f) => f.win == w ? (w, f.n + 1) : (w, 1)).n > 70) return Err(429, "براحة شوية!");
    using var m = new MemoryStream(); await x.Request.Body.CopyToAsync(m); if (m.Length > 32000) return Err(400, "الصوت طويل زيادة.");
    using var c = Open(); if (!InChat(c, id, me.Id)) return Err(404, "الجروب ده مش موجود.");
    return Results.Json(new { n = Push(c, id, me, g => JsonSerializer.Serialize(new { t = "a", c = id, n = me.Name.Split(' ')[0], g, s, i, e = e == 1 ? 1 : 0, d = Convert.ToBase64String(m.ToArray()) })) });
});
app.MapPost("/api/talk/chat/{id}/voice", async (HttpContext x, string id, string? s) =>
{
    var type = (x.Request.ContentType ?? "").Split(';')[0].Trim(); if (!audio.Contains(type)) return Err(400, "نوع التسجيل مش مدعوم.");
    using var m = new MemoryStream(); await x.Request.Body.CopyToAsync(m); if (m.Length is < 200 or > 400 * 1024) return Err(400, "التسجيل قصير أو طويل زيادة."); return Post(x, id, "voice", Sid(s) ? type + "|" + s : type, m.ToArray());
});
app.MapGet("/api/talk/voice/{n:long}", (HttpContext x, long n) =>
{
    using var c = Open(); using var r = Cmd(c, "SELECT g.Body,g.Voice FROM Msgs g JOIN ChatMembers m ON m.ChatId=g.ChatId AND m.UserId=$u WHERE g.Id=$i AND g.Kind='voice'", ("$u", Cur(x).Id), ("$i", n)).ExecuteReader();
    return r.Read() ? Results.Bytes((byte[])r.GetValue(1), r.GetString(0).Split('|')[0], enableRangeProcessing: true) : Err(404, "التسجيل اتمسح.");
});
// البلاغ بيوصل لولي أمر الطالب نفسه
app.MapPost("/api/talk/report/{n:long}", (HttpContext x, long n) =>
{
    using var c = Open(); string? who = null, text = null;
    using (var r = Cmd(c, "SELECT u.Name,g.Kind,g.Body FROM Msgs g JOIN ChatMembers m ON m.ChatId=g.ChatId AND m.UserId=$u JOIN Users u ON u.Id=g.UserId WHERE g.Id=$i AND g.UserId<>$u", ("$u", Cur(x).Id), ("$i", n)).ExecuteReader()) if (r.Read()) { who = r.GetString(0); text = r.GetString(1) == "voice" ? "رسالة صوتية" : r.GetString(1) == "ring" ? "رن عليه" : r.GetString(2); }
    if (who is null) return Err(404, "الرسالة اتمسحت.");
    Cmd(c, "INSERT INTO Locs(UserId,At,Kind,Note) VALUES($u,$t,'report',$n)", ("$u", Cur(x).Id), ("$t", Now()), ("$n", JsonSerializer.Serialize(new { name = who, text }))).ExecuteNonQuery(); return Results.Json(new { ok = true });
});

// فريق الصحاب: بيظهر الاسم الأول والشخصية ونجوم الأسبوع بس
app.MapGet("/api/team", (HttpContext x) =>
{
    using var c = Open(); string? code = null, name = null;
    using (var r = Cmd(c, "SELECT t.Code,t.Name FROM Members m JOIN Teams t ON t.Code=m.Code WHERE m.UserId=$u", ("$u", Cur(x).Id)).ExecuteReader()) if (r.Read()) { code = r.GetString(0); name = r.GetString(1); }
    if (code is null) return Results.Json(new { code });
    var now = DateTime.UtcNow.AddHours(2); var sat = now.AddDays(-(((int)now.DayOfWeek + 1) % 7)).ToString("yyyy-MM-dd"); var l = new List<object>();
    using var q = Cmd(c, @"SELECT u.Id,u.Name,(SELECT Data FROM Docs WHERE UserId=u.Id AND Col='profile' AND Id='me'),
        (SELECT COALESCE(SUM(MIN(COALESCE(json_extract(Data,'$.pts'),0),10)),0) FROM Docs WHERE UserId=u.Id AND Col='done' AND Id>=$d) S
        FROM Members m JOIN Users u ON u.Id=m.UserId AND u.Active=1 WHERE m.Code=$c ORDER BY S DESC,u.Name", ("$d", sat), ("$c", code)).ExecuteReader();
    while (q.Read()) l.Add(new { me = q.GetString(0) == Cur(x).Id, name = q.GetString(1).Split(' ')[0], avatar = q.IsDBNull(2) ? (JsonElement?)null : JsonSerializer.Deserialize<JsonElement>(q.GetString(2)), stars = Convert.ToInt64(q.GetValue(3)) });
    return Results.Json(new { code, name, members = l });
});
app.MapPost("/api/team", (HttpContext x, JsonElement b) =>
{
    var k = "team|" + Cur(x).Id; if (Blocked(k, 15)) return Err(429, "جربت كتير. استنى 10 دقايق.");
    var name = Str(b, "name").Trim(); var code = Str(b, "code").Trim().ToUpperInvariant();
    using var c = Open();
    if (code == "")
    {
        if (name.Length is 0 or > 30) return Err(400, "اكتب اسم الفريق.");
        const string A = "ABCDEFGHJKMNPQRSTUVWXYZ23456789"; code = RandomNumberGenerator.GetString(A, 8);
        Cmd(c, "INSERT INTO Teams VALUES($c,$n)", ("$c", code), ("$n", name)).ExecuteNonQuery();
    }
    else if ((long)Cmd(c, "SELECT COUNT(*) FROM Teams WHERE Code=$c", ("$c", code)).ExecuteScalar()! == 0) { Fail(k); return Err(404, "الكود ده غلط. راجعه مع صاحبك."); }
    if ((long)Cmd(c, "SELECT COUNT(*) FROM Members WHERE Code=$c", ("$c", code)).ExecuteScalar()! >= 12) return Err(400, "الفريق كومبليه، 12 بس.");
    Cmd(c, "INSERT INTO Members VALUES($u,$c) ON CONFLICT(UserId) DO UPDATE SET Code=$c", ("$u", Cur(x).Id), ("$c", code)).ExecuteNonQuery();
    return Results.Json(new { code });
});
app.MapDelete("/api/team", (HttpContext x) => { using var c = Open(); Cmd(c, "DELETE FROM Members WHERE UserId=$u; DELETE FROM Teams WHERE Code NOT IN (SELECT Code FROM Members)", ("$u", Cur(x).Id)).ExecuteNonQuery(); return Results.Json(new { ok = true }); });

// بيانات الطالب نفسه: رقم الحساب بييجي من الجلسة، مش من الطلب
app.MapGet("/api/data", (HttpContext x) =>
{
    var d = cols.ToDictionary(k => k, _ => new Dictionary<string, JsonElement>()); using var c = Open();
    using var r = Cmd(c, "SELECT Col,Id,Data FROM Docs WHERE UserId=$u", ("$u", Cur(x).Id)).ExecuteReader();
    while (r.Read()) d[r.GetString(0)][r.GetString(1)] = JsonSerializer.Deserialize<JsonElement>(r.GetString(2));
    return Results.Json(d);
});
bool GoodDoc(string col, string id) => cols.Contains(col) && Regex.IsMatch(id, @"^[A-Za-z0-9_-]{1,80}\z");
app.MapPut("/api/data/{col}/{id}", (HttpContext x, string col, string id, JsonElement b) =>
{
    var s = b.GetRawText(); if (col == "spots" && b.ValueKind == JsonValueKind.Object && Str(b, "src") != "")
    {
        // صورة مطعم أو كافيه: صغيرة، ولحد 30 مكان
        if (!GoodDoc(col, id) || s.Length > 45_000 || Str(b, "name").Length is 0 or > 60 || !Regex.IsMatch(Str(b, "src"), @"^data:image/jpeg;base64,[A-Za-z0-9+/=]+\z")) return Err(400, "البيانات مش مظبوطة.");
    }
    var photo = col == "profile" && (id is "photo" or "car1" or "car2" or "car3" or "car4" or "car5" or "car6");
    if (!GoodDoc(col, id) || b.ValueKind != JsonValueKind.Object || s.Length > (photo ? 130_000 : col == "spots" ? 45_000 : 4000) || (photo && !Regex.IsMatch(Str(b, "src"), @"^data:image/jpeg;base64,[A-Za-z0-9+/=]+\z"))) return Err(400, "البيانات مش مظبوطة.");
    using var c = Open();
    Cmd(c, "INSERT INTO Docs VALUES($u,$c,$i,$d) ON CONFLICT DO UPDATE SET Data=$d", ("$u", Cur(x).Id), ("$c", col), ("$i", id), ("$d", s)).ExecuteNonQuery();
    return Results.Json(new { ok = true });
});
app.MapDelete("/api/data/{col}/{id}", (HttpContext x, string col, string id) =>
{
    using var c = Open();
    Cmd(c, "DELETE FROM Docs WHERE UserId=$u AND Col=$c AND Id=$i", ("$u", Cur(x).Id), ("$c", col), ("$i", id)).ExecuteNonQuery();
    return Results.Json(new { ok = true });
});
app.Run();

record User(string Id, string Username, string Name, string Role, long Ver);
