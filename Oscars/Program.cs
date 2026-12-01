using Blazored.SessionStorage;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Oscars.Components;
using Oscars.Data;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddScoped<Database>();
builder.Services.AddSingleton<ChangeNotifier>();
builder.Services.AddBlazoredSessionStorage();

// Reads ceremonies from Wikipedia (admin import page). Wikimedia asks API users to send a
// User-Agent that says who they are.
builder.Services.AddHttpClient<WikipediaImporter>(client =>
{
  client.DefaultRequestHeaders.UserAgent.ParseAdd("OscarsWatchList/1.0 (+https://github.com/Partybwal/Oscars)");
  client.Timeout = TimeSpan.FromSeconds(30);
});
// Our Plex server's movie library, for the Plex buttons. Needs the settings Plex:Url and Plex:Token
// (user secrets locally; environment variables Plex__Url and Plex__Token in Docker). Without them
// there are no Plex buttons.
builder.Services.AddHttpClient<PlexService>(client =>
{
  client.Timeout = TimeSpan.FromSeconds(30);
});
// Radarr, for the "Add to Radarr" buttons. Needs Radarr:Url and Radarr:ApiKey, plus Radarr:QualityProfile
// and Radarr:RootFolder (see RadarrService). Without the first two there are no Radarr buttons.
builder.Services.AddHttpClient<RadarrService>(client =>
{
  client.Timeout = TimeSpan.FromSeconds(60);
});
// Facts about a movie (runtime, director...) from Wikidata, for the movie page.
builder.Services.AddHttpClient<MovieInfoService>(client =>
{
  client.DefaultRequestHeaders.UserAgent.ParseAdd("OscarsWatchList/1.0 (+https://github.com/Partybwal/Oscars)");
  client.Timeout = TimeSpan.FromSeconds(15);
});

// The whole site is behind one shared password (configuration key "SitePassword").
// After logging in, the browser keeps a login cookie for a year, renewed on each visit,
// so everyone only has to enter the password once per browser.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
  .AddCookie(options =>
  {
    options.LoginPath = "/login";
    options.Cookie.Name = "Oscars.Auth";
    options.ExpireTimeSpan = TimeSpan.FromDays(365);
    options.SlidingExpiration = true;
  });
builder.Services.AddAuthorization(options =>
{
  // Every page requires login, except pages marked [AllowAnonymous] (only the login page).
  options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});

// The login cookie is encrypted with keys that must survive restarts and new container versions,
// otherwise everyone has to log in again after each deploy. The Dockerfile sets this to /keys,
// which should be a mounted volume.
var keysPath = builder.Configuration["DataProtectionKeysPath"];
if (!string.IsNullOrEmpty(keysPath))
  builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keysPath));

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
  app.UseExceptionHandler("/Error", createScopeForErrors: true);
  // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
  app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
