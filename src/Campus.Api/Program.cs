using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Campus.Domain;
using Campus.Front.Components;
using Campus.Infrastructure;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseStaticWebAssets();
if (string.IsNullOrEmpty(builder.Configuration["urls"])) builder.WebHost.UseUrls("http://127.0.0.1:5080");
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 262144);
var dataDirectory = Environment.GetEnvironmentVariable("MTO_DATA_DIR") ?? Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "../../data"));
Directory.CreateDirectory(dataDirectory);
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDirectory, "keys")));
builder.Services.AddDbContextFactory<CampusDbContext>(o => o.UseSqlite($"Data Source={Path.Combine(dataDirectory, "campus.db")};Foreign Keys=True"));
builder.Services.AddScoped<IInventoryRepository, InventoryRepository>();
builder.Services.AddSingleton<ISessionRegistry, SessionRegistry>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = "Campus.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.LoginPath = "/login";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = false;
    options.Events.OnValidatePrincipal = context =>
    {
        if (!context.HttpContext.RequestServices.GetRequiredService<ISessionRegistry>().IsValid(context.Principal?.FindFirstValue("session"))) context.RejectPrincipal();
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToLogin = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api")) context.Response.StatusCode = 401;
        else context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddControllers();
builder.Services.AddRateLimiter(o => o.AddFixedWindowLimiter("login", options =>
{
    options.PermitLimit = 15; options.Window = TimeSpan.FromMinutes(1); options.QueueLimit = 0;
}));
var app = builder.Build();
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "same-origin";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/auth")) context.Response.Headers.CacheControl = "no-store";
    if (context.Request.Path.StartsWithSegments("/api") && context.Request.Method is not ("GET" or "HEAD"))
    {
        string origin = context.Request.Headers.Origin.ToString();
        if (context.Request.Headers["X-MTO-Client"] != "1" || (origin.Length > 0 && origin != $"{context.Request.Scheme}://{context.Request.Host}"))
        { context.Response.StatusCode = 403; await context.Response.WriteAsJsonAsync(new { error = "Запрос должен быть отправлен из интерфейса приложения" }); return; }
    }
    try { await next(); }
    catch (DomainException e) { context.Response.StatusCode = 400; await context.Response.WriteAsJsonAsync(new { error = e.Message }); }
    catch (AntiforgeryValidationException) { context.Response.StatusCode = 400; await context.Response.WriteAsync("Сессия формы устарела. Обновите страницу."); }
    catch (Exception e)
    {
        app.Logger.LogError(e, "Ошибка обработки запроса");
        if (!context.Response.HasStarted) { context.Response.StatusCode = 500; await context.Response.WriteAsJsonAsync(new { error = "Ошибка сервера. Подробности в журнале запуска." }); }
    }
});
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.MapStaticAssets();

async Task<bool> SignIn(HttpContext context, string? role, string? secret)
{
    if (role is not ("admin" or "viewer")) return false;
    string expected = Environment.GetEnvironmentVariable(role == "admin" ? "MTO_ADMIN_PASSWORD" : "MTO_VIEWER_PASSWORD") ?? (role == "admin" ? "admin123" : "viewer123");
    if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(secret ?? "")), SHA256.HashData(Encoding.UTF8.GetBytes(expected)))) return false;
    var registry = context.RequestServices.GetRequiredService<ISessionRegistry>();
    registry.Revoke(context.User.FindFirstValue("session"));
    var principal = new ClaimsPrincipal(new ClaimsIdentity(new[] {
        new Claim(ClaimTypes.Name, role == "admin" ? "Сотрудник МТО" : "Преподаватель"),
        new Claim(ClaimTypes.Role, role), new Claim("session", registry.Create())
    }, CookieAuthenticationDefaults.AuthenticationScheme));
    await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);
    return true;
}
app.MapPost("/auth/login", async (HttpContext context, IAntiforgery antiforgery) =>
{
    await antiforgery.ValidateRequestAsync(context);
    var form = await context.Request.ReadFormAsync();
    return await SignIn(context, form["role"], form["password"]) ? Results.LocalRedirect("/") : Results.LocalRedirect("/login?error=1");
}).RequireRateLimiting("login");
app.MapPost("/api/login", async (HttpContext context, LoginInput input) =>
    await SignIn(context, input.Role, input.Password) ? Results.Ok(new { role = input.Role }) : Results.Json(new { error = "Неверный пароль" }, statusCode:401)
).RequireRateLimiting("login");
app.MapPost("/auth/logout", async (HttpContext context, IAntiforgery antiforgery, ISessionRegistry sessions) =>
{
    await antiforgery.ValidateRequestAsync(context);
    sessions.Revoke(context.User.FindFirstValue("session"));
    await context.SignOutAsync();
    return Results.LocalRedirect("/login");
});
app.MapPost("/api/logout", async (HttpContext context, ISessionRegistry sessions) =>
{
    sessions.Revoke(context.User.FindFirstValue("session"));
    await context.SignOutAsync(); return Results.Ok(new { ok = true });
}).RequireAuthorization();
app.MapGet("/api/session", (HttpContext context) => Results.Ok(new { role = context.User.Identity?.IsAuthenticated == true ? context.User.FindFirstValue(ClaimTypes.Role) : null }));
app.MapControllers();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
await DemoData.InitializeAsync(app.Services.GetRequiredService<IDbContextFactory<CampusDbContext>>(), Environment.GetEnvironmentVariable("MTO_EMPTY") != "1");
await app.RunAsync();

public sealed record LoginInput(string Role, string Password);
