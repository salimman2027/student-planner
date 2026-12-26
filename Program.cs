using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 160 * 1024);
var app = builder.Build();

const string Cookie = "sp_session";
string[] cols = ["slots", "done", "exams", "rewards", "claims", "profile", "money", "friends", "upcoming", "vault", "places"];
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

void SetSession(HttpContext x, string id, long ver)
{
    var p = $"{id}.{ver}.{DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeSeconds()}";
    x.Response.Cookies.Append(Cookie, p + "." + Sign(p), new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = x.Request.IsHttps, MaxAge = TimeSpan.FromDays(30), Path = "/" });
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
        if (x.Request.Path != "/api/login" && x.Request.Path != "/api/setup")
        {
            var me = Me(x);
            if (me is null) { await Err(401, "سجّل دخولك الأول.").ExecuteAsync(x); return; }
            var need = x.Request.Path.StartsWithSegments("/api/students") || x.Request.Path.StartsWithSegments("/api/parents") ? "admin"
                : x.Request.Path.StartsWithSegments("/api/children") || x.Request.Path.StartsWithSegments("/api/alerts") ? "parent"
                : x.Request.Path.StartsWithSegments("/api/data") || x.Request.Path.StartsWithSegments("/api/loc") || x.Request.Path.StartsWithSegments("/api/family") || x.Request.Path.StartsWithSegments("/api/team") ? "student" : null;
            if (need is not null && me.Role != need) { await Err(403, "الصفحة دي مش لحسابك.").ExecuteAsync(x); return; }
            x.Items["me"] = me;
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
    var ok = CheckPw(p, hash ?? dummy) && id is not null;
    if (!ok) { Fail(k); Fail(ip); return Err(401, "اسم المستخدم أو كلمة السر غلط."); }
    if (active == 0) return Err(403, "الحساب موقوف. كلّم المدير.");
    fails.TryRemove(k, out _);
    Cmd(c, "UPDATE Users SET LastLogin=$t WHERE Id=$i", ("$t", Now()), ("$i", id)).ExecuteNonQuery();
    SetSession(x, id!, ver);
    return Results.Json(new { role });
});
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
    SetSession(x, m.Id, ver);
    return Results.Json(new { ok = true });
});

app.MapPost("/api/verify", (HttpContext x, JsonElement b) =>
{
    var k = "pw|" + Cur(x).Id; if (Blocked(k, 8)) return Err(429, "محاولات كتير غلط. جرب بعد 10 دقايق.");
    using var c = Open();
    if (!CheckPw(Str(b, "password"), (string)Cmd(c, "SELECT Hash FROM Users WHERE Id=$i", ("$i", Cur(x).Id)).ExecuteScalar()!)) { Fail(k); return Err(400, "باسورد الدخول غلط."); }
    return Results.Json(new { ok = true });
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
        l.Add(new { k.id, k.name, avatar = av, locs, friends, places, claims });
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
app.MapGet("/api/alerts", (HttpContext x, long? after) =>
{
    using var c = Open(); var l = new List<object>();
    var last = (long)Cmd(c, "SELECT COALESCE(MAX(Id),0) FROM Locs").ExecuteScalar()!;
    using var r = Cmd(c, "SELECT o.Id,u.Name,o.Kind,o.At FROM Locs o JOIN Links k ON k.StudentId=o.UserId AND k.ParentId=$p JOIN Users u ON u.Id=o.UserId WHERE o.Kind<>'track' AND (($a IS NOT NULL AND o.Id>$a) OR ($a IS NULL AND o.Kind='sos' AND o.SeenBy IS NULL AND o.At>$t)) ORDER BY o.Id LIMIT 20",
        ("$p", Cur(x).Id), ("$a", after), ("$t", DateTime.UtcNow.AddHours(-2).ToString("yyyy-MM-ddTHH:mm:ssZ"))).ExecuteReader();
    while (r.Read()) l.Add(new { id = r.GetInt64(0), name = r.GetString(1), kind = r.GetString(2), at = r.GetString(3) });
    return Results.Json(new { last, items = l });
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
    var s = b.GetRawText(); var photo = col == "profile" && id == "photo";
    if (!GoodDoc(col, id) || b.ValueKind != JsonValueKind.Object || s.Length > (photo ? 130_000 : 4000) || (photo && !Regex.IsMatch(Str(b, "src"), @"^data:image/jpeg;base64,[A-Za-z0-9+/=]+\z"))) return Err(400, "البيانات مش مظبوطة.");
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
