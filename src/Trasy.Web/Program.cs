using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.AspNetCore.Components.Authorization;
using Trasy.Web;
using Trasy.Web.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Trip wizard state shared by its pages.
builder.Services.AddScoped<PlanState>();

// Backend API client – sends the auth cookie with every request (README 6.4).
// Usage in components: @inject IHttpClientFactory Http  →  var api = Http.CreateClient("Api");
builder.Services.AddTransient<CookieHandler>();
builder.Services.AddHttpClient("Api", c => c.BaseAddress = new Uri(new Uri(builder.HostEnvironment.BaseAddress), builder.Configuration["ApiBaseUrl"] ?? "/"))
    .AddHttpMessageHandler<CookieHandler>();
builder.Services.AddAuthorizationCore();
builder.Services.AddScoped<AuthStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(services => services.GetRequiredService<AuthStateProvider>());
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<RouteApi>();

await builder.Build().RunAsync();
