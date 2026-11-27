using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

const string UserName = "developer";
const string Password = "developer";

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://onlinetest.local:5088");
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/";
        options.Cookie.Name = "OnlineTestAuth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
    });
builder.Services.AddAuthorization();
builder.Services.AddAntiforgery();

var app = builder.Build();
var store = new NoteStore(Path.Combine(app.Environment.ContentRootPath, "records.json"));

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Text("ok", "text/plain; charset=utf-8"));

app.MapGet("/login", (HttpContext http, IAntiforgery antiforgery) =>
{
    if (http.User.Identity?.IsAuthenticated == true)
        return Results.Redirect("/");

    return Html(LoginPage(antiforgery.GetAndStoreTokens(http), wrongPassword: false, username: ""));
});

app.MapPost("/login", async (HttpContext http, IAntiforgery antiforgery) =>
{
    await antiforgery.ValidateRequestAsync(http);
    var form = await http.Request.ReadFormAsync();
    var username = form["username"].ToString();
    var password = form["password"].ToString();

    if (!string.Equals(username, UserName, StringComparison.Ordinal) ||
        !string.Equals(password, Password, StringComparison.Ordinal))
    {
        return Html(LoginPage(antiforgery.GetAndStoreTokens(http), wrongPassword: true, username));
    }

    var identity = new ClaimsIdentity(
        [new Claim(ClaimTypes.Name, UserName)],
        CookieAuthenticationDefaults.AuthenticationScheme);
    await http.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        new ClaimsPrincipal(identity));
    return Results.Redirect("/");
}).DisableAntiforgery();

app.MapGet("/", (HttpContext http, IAntiforgery antiforgery) =>
{
    if (http.User.Identity?.IsAuthenticated != true)
        return Html(LoginPage(antiforgery.GetAndStoreTokens(http), wrongPassword: false, username: ""));

    var items = store.Read();
    var editId = http.Request.Query["edit"].ToString();
    var editing = items.FirstOrDefault(item => item.Id == editId);
    return Html(TablePage(
        antiforgery.GetAndStoreTokens(http),
        items,
        editing?.Name ?? "",
        editing?.Note ?? "",
        editing?.Id ?? "",
        nameError: null));
});

app.MapGet("/picture.png", (IWebHostEnvironment env) =>
{
    var path = Path.Combine(env.ContentRootPath, "picture.png");
    if (!File.Exists(path))
        path = Path.Combine(AppContext.BaseDirectory, "picture.png");

    return File.Exists(path)
        ? Results.File(path, "image/png")
        : Results.NotFound();
}).RequireAuthorization();

app.MapPost("/save", async (HttpContext http, IAntiforgery antiforgery) =>
{
    await antiforgery.ValidateRequestAsync(http);
    var form = await http.Request.ReadFormAsync();
    var id = form["id"].ToString();
    var name = Clip(form["name"].ToString().Trim(), 120);
    var note = Clip(form["note"].ToString().Trim(), 500);

    if (name.Length == 0)
    {
        return Html(TablePage(
            antiforgery.GetAndStoreTokens(http),
            store.Read(),
            name,
            note,
            id,
            "أدخل الاسم"));
    }

    store.Upsert(id, name, note);
    return Results.Redirect("/");
}).RequireAuthorization().DisableAntiforgery();

app.MapPost("/delete", async (HttpContext http, IAntiforgery antiforgery) =>
{
    await antiforgery.ValidateRequestAsync(http);
    var form = await http.Request.ReadFormAsync();
    store.Delete(form["id"].ToString());
    return Results.Redirect("/");
}).RequireAuthorization().DisableAntiforgery();

app.MapPost("/logout", async (HttpContext http, IAntiforgery antiforgery) =>
{
    await antiforgery.ValidateRequestAsync(http);
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
}).RequireAuthorization().DisableAntiforgery();

app.Run();

static IResult Html(string html) => Results.Content(html, "text/html; charset=utf-8");

static string Clip(string value, int max) => value.Length <= max ? value : value[..max];

static string E(string? value) => WebUtility.HtmlEncode(value ?? "");

static string Hidden(AntiforgeryTokenSet tokens) =>
    $"""<input type="hidden" name="{E(tokens.FormFieldName)}" value="{E(tokens.RequestToken)}">""";

static string LoginPage(AntiforgeryTokenSet tokens, bool wrongPassword, string username)
{
    var error = wrongPassword
        ? """<p class="error">كلمة المرور غير صحيحة</p>"""
        : "";

    return $"""
        <!DOCTYPE html>
        <html lang="ar" dir="rtl">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <title>تسجيل الدخول</title>
          {PageCss.Styles}
        </head>
        <body>
          <main class="page">
            <p class="subtitle">الموقع شغال</p>
            <p class="lead" dir="ltr">The site is online.</p>
            <section class="card">
              <h1>تسجيل الدخول</h1>
              <form class="transition" method="post" action="/login" accept-charset="utf-8">
                {Hidden(tokens)}
                <div class="field">
                  <div class="pair">
                    <label for="username">اسم المستخدم</label>
                    <input id="username" name="username" type="text" maxlength="64" autocomplete="username" value="{E(username)}">
                  </div>
                </div>
                <div class="field">
                  <div class="pair">
                    <label for="password">كلمة المرور</label>
                    <input id="password" name="password" type="password" maxlength="64" autocomplete="current-password">
                  </div>
                  {error}
                </div>
                <div class="pair">
                  <button class="btn btn-primary" type="submit">دخول</button>
                </div>
              </form>
            </section>
          </main>
          {PageCss.Motion}
        </body>
        </html>
        """;
}

static string TablePage(
    AntiforgeryTokenSet tokens,
    IReadOnlyList<NoteItem> items,
    string name,
    string note,
    string editId,
    string? nameError)
{
    var token = Hidden(tokens);
    var rows = new StringBuilder();
    if (items.Count == 0)
    {
        rows.Append("""<tr><td colspan="3">لا توجد صفوف بعد</td></tr>""");
    }
    else
    {
        foreach (var item in items)
        {
            rows.Append($"""
                <tr>
                  <td>{E(item.Name)}</td>
                  <td>{E(item.Note)}</td>
                  <td class="actions">
                    <form method="get" action="/">
                      <input type="hidden" name="edit" value="{E(item.Id)}">
                      <div class="pair">
                        <button class="btn btn-quiet" type="submit">تعديل</button>
                      </div>
                    </form>
                    <form method="post" action="/delete">
                      {token}
                      <input type="hidden" name="id" value="{E(item.Id)}">
                      <div class="pair">
                        <button class="btn btn-danger" type="submit">حذف</button>
                      </div>
                    </form>
                  </td>
                </tr>
                """);
        }
    }

    var nameErrorHtml = string.IsNullOrEmpty(nameError)
        ? ""
        : $"""<p class="error">{E(nameError)}</p>""";

    return $"""
        <!DOCTYPE html>
        <html lang="ar" dir="rtl">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <title>السجلات</title>
          {PageCss.Styles}
        </head>
        <body>
          <main class="page">
            <p class="subtitle">الموقع شغال</p>
            <p class="lead" dir="ltr">The site is online.</p>
            <section class="card">
              <h1>السجلات</h1>
              <img class="photo" src="/picture.png" alt="صورة الموقع">
              <form class="transition" method="post" action="/logout" accept-charset="utf-8">
                {token}
                <div class="pair">
                  <button class="btn btn-quiet" type="submit">تسجيل الخروج</button>
                </div>
              </form>
              <form method="post" action="/save" accept-charset="utf-8">
                {token}
                <input type="hidden" name="id" value="{E(editId)}">
                <div class="field">
                  <div class="pair">
                    <label for="name">الاسم</label>
                    <input id="name" name="name" type="text" maxlength="120" value="{E(name)}">
                  </div>
                  {nameErrorHtml}
                </div>
                <div class="field">
                  <div class="pair">
                    <label for="note">الملاحظة</label>
                    <input id="note" name="note" type="text" maxlength="500" value="{E(note)}">
                  </div>
                </div>
                <div class="pair">
                  <button class="btn btn-primary" type="submit">حفظ</button>
                </div>
              </form>
              <div class="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>الاسم</th>
                      <th>الملاحظة</th>
                      <th>إجراءات</th>
                    </tr>
                  </thead>
                  <tbody>
                    {rows}
                  </tbody>
                </table>
              </div>
            </section>
          </main>
          {PageCss.Motion}
        </body>
        </html>
        """;
}

static class PageCss
{
    public const string Styles = """
    <style>
      * { box-sizing: border-box; }
      body {
        margin: 0;
        min-height: 100vh;
        color: #24312e;
        background: #eef2f1;
        font-family: "Segoe UI", Tahoma, sans-serif;
        font-size: 1.05rem;
        line-height: 1.7;
      }
      .page {
        width: min(44rem, calc(100% - 2rem));
        margin: 2rem auto;
        transition: opacity 0.4s ease, transform 0.4s ease;
      }
      body { animation: enter 0.45s ease; }
      body.leaving .page { opacity: 0; transform: translateY(8px); }
      @keyframes enter {
        from { opacity: 0; }
        to { opacity: 1; }
      }
      .subtitle { margin: 0; font-size: 1.5rem; font-weight: 650; }
      .lead { margin: 0.2rem 0 1rem; color: #5c6b66; }
      .card {
        background: #fff;
        border: 1px solid #d5dedb;
        border-radius: 14px;
        padding: 1.5rem;
        box-shadow: 0 8px 24px rgba(36, 49, 46, 0.05);
      }
      h1 { margin: 0 0 1rem; font-size: 1.25rem; font-weight: 650; }
      .field { margin: 0 0 1rem; }
      .pair { display: flex; flex-wrap: nowrap; align-items: center; gap: 0.75rem; }
      label { flex: 0 0 7.5rem; white-space: nowrap; }
      input[type="text"], input[type="password"] {
        flex: 1 1 auto;
        min-width: 0;
        width: 100%;
        font: inherit;
        line-height: 1.5;
        padding: 0.45rem 0.7rem;
        color: #24312e;
        background: #fff;
        border: 1px solid #c5d2ce;
        border-radius: 8px;
      }
      .btn {
        font: inherit;
        line-height: 1.4;
        padding: 0.45rem 1rem;
        border-radius: 8px;
        border: 1px solid transparent;
        cursor: pointer;
        white-space: nowrap;
      }
      .btn-primary { background: #3d6b62; color: #fff; border-color: #3d6b62; }
      .btn-quiet { background: #fff; color: #3d6b62; border-color: #b7c9c4; }
      .btn-danger { background: #fff; color: #8d4a46; border-color: #e2c8c6; }
      .error { color: #8d1d1d; font-weight: 650; margin: 0.4rem 0 0; }
      .photo {
        display: block;
        width: 100%;
        max-height: 200px;
        object-fit: cover;
        object-position: center;
        margin: 0 0 1.25rem;
        border-radius: 12px;
      }
      .table-wrap { overflow-x: auto; margin-top: 1.25rem; }
      table { border-collapse: collapse; width: 100%; }
      th, td { border-bottom: 1px solid #e1e8e6; padding: 0.7rem 0.5rem; text-align: right; vertical-align: middle; }
      th { color: #5c6b66; font-weight: 650; }
      td.actions { white-space: nowrap; }
      td.actions form { display: inline-block; }
      td.actions .pair { display: inline-flex; margin-inline-start: 0.4rem; }
      .loading[hidden] { display: none !important; }
      .loading {
        position: fixed;
        inset: 0;
        z-index: 5;
        display: grid;
        place-items: center;
        background: rgba(238, 242, 241, 0.9);
      }
      .loading-card {
        display: flex;
        align-items: center;
        gap: 0.75rem;
        padding: 0.9rem 1.1rem;
        background: #fff;
        border: 1px solid #d5dedb;
        border-radius: 12px;
      }
      .loading-card p { margin: 0; }
      .spinner {
        width: 1.15rem;
        height: 1.15rem;
        border: 3px solid #d5dedb;
        border-top-color: #3d6b62;
        border-radius: 50%;
        animation: spin 0.7s linear infinite;
      }
      @keyframes spin { to { transform: rotate(360deg); } }
      @media (prefers-reduced-motion: reduce) {
        body, .page, .spinner { animation: none; transition: none; }
      }
    </style>
    """;

    public const string Motion = """
    <div class="loading" id="loading" hidden>
      <div class="loading-card">
        <span class="spinner" aria-hidden="true"></span>
        <p>لحظات...</p>
      </div>
    </div>
    <script>
      document.querySelectorAll("form.transition").forEach(function (form) {
        form.addEventListener("submit", function (event) {
          if (form.getAttribute("data-leaving") === "1") return;
          event.preventDefault();
          form.setAttribute("data-leaving", "1");
          var loading = document.getElementById("loading");
          if (loading) loading.hidden = false;
          document.body.classList.add("leaving");
          var delay = window.matchMedia("(prefers-reduced-motion: reduce)").matches ? 160 : 450;
          window.setTimeout(function () { form.submit(); }, delay);
        });
      });
    </script>
    """;
}

sealed class NoteItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Note { get; set; } = "";
}

sealed class NoteStore
{
    private readonly string _path;
    private readonly object _gate = new();
    private readonly JsonSerializerOptions _json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    public NoteStore(string path) => _path = path;

    public List<NoteItem> Read()
    {
        lock (_gate)
            return ReadUnlocked();
    }

    public void Upsert(string? id, string name, string note)
    {
        lock (_gate)
        {
            var items = ReadUnlocked();
            var existing = string.IsNullOrEmpty(id) ? null : items.FirstOrDefault(item => item.Id == id);
            if (existing is null)
            {
                items.Add(new NoteItem
                {
                    Id = Guid.NewGuid().ToString("n"),
                    Name = name,
                    Note = note
                });
            }
            else
            {
                existing.Name = name;
                existing.Note = note;
            }

            WriteUnlocked(items);
        }
    }

    public void Delete(string id)
    {
        lock (_gate)
        {
            var items = ReadUnlocked();
            items.RemoveAll(item => item.Id == id);
            WriteUnlocked(items);
        }
    }

    private List<NoteItem> ReadUnlocked()
    {
        if (!File.Exists(_path))
            return [];

        try
        {
            var text = File.ReadAllText(_path);
            if (string.IsNullOrWhiteSpace(text))
                return [];

            return JsonSerializer.Deserialize<List<NoteItem>>(text, _json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private void WriteUnlocked(List<NoteItem> items)
    {
        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(items, _json));
        File.Move(temp, _path, overwrite: true);
    }
}
