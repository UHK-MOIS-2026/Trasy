using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Trasy.Web;
using Trasy.Web.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });

// Backend API client – sends the auth cookie with every request (README 6.4).
// Usage in components: @inject IHttpClientFactory Http  →  var api = Http.CreateClient("Api");
builder.Services.AddTransient<CookieHandler>();
builder.Services.AddHttpClient("Api", c => c.BaseAddress = new Uri(builder.Configuration["ApiBaseUrl"] ?? "http://localhost:5073"))
    .AddHttpMessageHandler<CookieHandler>();

await builder.Build().RunAsync();
