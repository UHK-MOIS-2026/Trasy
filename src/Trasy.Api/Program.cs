using System.Text.Json.Serialization;
using Microsoft.OpenApi.Models;
using Trasy.Api.Infrastructure.Persistence;
using Trasy.Api.Modules.Community;
using Trasy.Api.Modules.Identity;
using Trasy.Api.Modules.Places;
using Trasy.Api.Modules.RoutePlanning;
using Trasy.Api.Modules.Ai;
using Trasy.Api.Shared;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddPersistence(builder.Configuration)
    .AddIdentityModule()
    .AddPlacesModule()
    .AddCommunityModule()
    .AddRoutePlanningModule(builder.Configuration)
    .AddAiModule(builder.Configuration);

builder.Services
    .AddFrontendCors(builder.Configuration)
    .AddPersistentDataProtection(builder.Configuration)
    .AddProductionSecurity(builder.Configuration, builder.Environment);

builder.Services.AddExceptionHandler<AppExceptionHandler>();
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ProblemTitles.UseCzechTitle);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
// Swashbuckle reads the MVC JSON options when generating schemas, so enums must be strings there too.
builder.Services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(o =>
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.OperationFilter<IdentityConfirmationResponseFilter>();
    o.OperationFilter<PublicRouteQueryDefaultsFilter>();
    o.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Trasy API",
        Version = "v1",
        Description = "Browser clients: POST /api/auth/login?useCookies=true sets an HttpOnly auth cookie "
                      + "(send requests with credentials included). Other clients: use the accessToken as a Bearer token.",
    });
    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        Description = "accessToken from POST /api/auth/login (without useCookies)",
    });
    o.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = [],
    });
});

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    app.Logger.LogInformation("Route generator: {Generator}",
        scope.ServiceProvider.GetRequiredService<IRouteGenerator>().GetType().Name);
}

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Configuration.GetValue("Swagger:Enabled", app.Environment.IsDevelopment()))
{
    app.UseSwagger();
    app.UseSwaggerUI();
    app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
}

if (app.Environment.IsProduction()) app.UseRateLimiter();

app.UseMcpSharedSecret();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

await app.InitializeDatabaseAsync();

app.MapHealthChecks("/health");
app.MapIdentityEndpoints();
app.MapCommunityEndpoints();
app.MapRoutePlanningEndpoints();
app.MapAiEndpoints();
app.MapPlacesEndpoints();

app.Run();

public partial class Program;
