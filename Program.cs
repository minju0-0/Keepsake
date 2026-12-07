using Microsoft.AspNetCore.Components.Authorization;
using Keepsake.Components;
using Keepsake.Services;
using QuestPDF.Infrastructure;
using Supabase;
using Supabase.Extensions.DependencyInjection;

QuestPDF.Settings.License = LicenseType.Community;
QuestPDF.Settings.UseSystemFonts = true;
QuestPDF.Settings.ThrowOnMissingFontFamilies = false;

var builder = WebApplication.CreateBuilder(args);

var supabaseUrl = builder.Configuration["Supabase:Url"];
var supabaseAnonKey = builder.Configuration["Supabase:AnonKey"];

if (string.IsNullOrWhiteSpace(supabaseUrl) || string.IsNullOrWhiteSpace(supabaseAnonKey))
{
    throw new InvalidOperationException(
        "Missing Supabase configuration. Copy appsettings.Example.json to appsettings.Development.json (or use dotnet user-secrets) and set Supabase:Url and Supabase:AnonKey.");
}

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Register a per-circuit (Scoped) Supabase client so concurrent users never share sessions or RLS tokens.
builder.Services.AddSupabase(supabaseUrl, supabaseAnonKey, options =>
{
    options.AutoRefreshToken = true;
    options.AutoConnectRealtime = false;
});

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthorizationCore();
builder.Services.AddScoped<SupabaseAuthStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<SupabaseAuthStateProvider>());
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IJournalService, JournalService>();
builder.Services.AddScoped<IEntryService, EntryService>();
builder.Services.AddScoped<IPhotoService, PhotoService>();
builder.Services.AddScoped<IStreakService, StreakService>();
builder.Services.AddScoped<IExportService, ExportService>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found");
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
