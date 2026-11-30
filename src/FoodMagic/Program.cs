using FoodMagic.Components;
using FoodMagic.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Supabase
builder.Services.Configure<SupabaseSettings>(builder.Configuration.GetSection("Supabase"));
builder.Services.AddSingleton<SupabaseFactory>();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<HouseholdService>();
builder.Services.AddScoped<FridgeService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IngredientCatalog>(); // shared ingredient list, cached for 10 minutes
builder.Services.AddScoped<RecipeService>();
builder.Services.AddScoped<PriceService>();
builder.Services.AddScoped<GroceryService>();
builder.Services.AddSingleton<RecipeCache>();
builder.Services.AddMemoryCache();

// Spoonacular is only called from the server; the key never reaches the browser.
builder.Services.Configure<SpoonacularSettings>(builder.Configuration.GetSection("Spoonacular"));
builder.Services.AddHttpClient<SpoonacularClient>((sp, http) =>
{
    var settings = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<SpoonacularSettings>>().Value;
    http.BaseAddress = new Uri(settings.BaseUrl);
    http.Timeout = TimeSpan.FromSeconds(12);
});

// Auth: the Supabase session lives in an encrypted, HttpOnly cookie. See SessionRefresher.
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "fm_auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromDays(30);
        options.SlidingExpiration = true;
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/login";
        options.Events.OnValidatePrincipal = SessionRefresher.ValidateAsync;
    });
builder.Services.AddAuthorization();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// Log out is a POST so a link or image on another site can't log people out.
app.MapPost("/logout", async (HttpContext http, IAntiforgery antiforgery, AuthService auth) =>
{
    await antiforgery.ValidateRequestAsync(http);
    if (UserSession.FromPrincipal(http.User) is { } session) await auth.LogOutAsync(session);
    await AuthCookie.SignOutAsync(http);
    return Results.LocalRedirect("/login?loggedout=1");
}).DisableAntiforgery(); // validated explicitly above

app.Run();
