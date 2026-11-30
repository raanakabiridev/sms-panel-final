using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Serilog;
using SmsPanel.Api;
using SmsPanel.Application;
using SmsPanel.Domain;
using SmsPanel.Infrastructure;
using SmsPanel.Persistence;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
var sql = config.GetConnectionString("Panel") ?? throw new InvalidOperationException("ConnectionStrings:Panel is required.");
var signing = config["Auth:SigningKey"] ?? "";
if (Encoding.UTF8.GetByteCount(signing) < 32) throw new InvalidOperationException("Auth:SigningKey must contain at least 32 bytes.");

builder.Host.UseSerilog((_, services, log) => log.ReadFrom.Services(services).Enrich.FromLogContext()
    .WriteTo.Console().MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command",Serilog.Events.LogEventLevel.Warning));
builder.Services.AddLocalization(o => o.ResourcesPath = "Resources");
builder.Services.AddControllers().ConfigureApiBehaviorOptions(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var strings = context.HttpContext.RequestServices.GetRequiredService<IStringLocalizer<PanelErrors>>();
        return new BadRequestObjectResult(new ProblemDetails
        {
            Status = 400, Title = strings["InvalidInput"], Type = "urn:sms-panel:InvalidInput",
            Extensions = { ["invalidFields"] = context.ModelState.Keys, ["traceId"] = context.HttpContext.TraceIdentifier }
        });
    };
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddExceptionHandler<PanelErrors>();
builder.Services.AddProblemDetails();
builder.Services.AddCors(p => p.AddDefaultPolicy(policy =>
    policy.WithOrigins(config.GetSection("Web:Origins").Get<string[]>() ?? ["http://localhost:5173"])
        .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("auth",context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 40,Window = TimeSpan.FromMinutes(1) }));
});
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = "sms-panel", ValidAudience = "sms-panel-web", ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signing)),
        NameClaimType = "sub", RoleClaimType = "role", ClockSkew = TimeSpan.FromSeconds(20)
    };
});
builder.Services.AddAuthorization();
builder.Services.AddMediatR(c =>
{
    c.RegisterServicesFromAssemblyContaining<PanelHandlers>();
    c.AddOpenBehavior(typeof(RequestMetrics<,>));
});
var workers = config.GetValue("Jobs:Enabled",true);
builder.Services.AddPanelInfrastructure(config,sql,workers);
builder.Services.AddOpenTelemetry().WithTracing(t =>
{
    t.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation(options =>
        options.FilterHttpRequestMessage = _ => false).AddSource("MassTransit","SmsPanel.Providers");
    if (config["OTEL_EXPORTER_OTLP_ENDPOINT"] is not null) t.AddOtlpExporter();
}).WithMetrics(m =>
{
    m.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddMeter("SmsPanel.Application");
    if (config["OTEL_EXPORTER_OTLP_ENDPOINT"] is not null) m.AddOtlpExporter();
});

var app = builder.Build();
if (config.GetValue<bool>("Database:Migrate") || args.Contains("--migrate-only"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<PanelDb>();
    await db.Database.MigrateAsync();
    if (config["Bootstrap:AdminPhone"] is { } phone && PanelRules.Mobile.IsMatch(phone) && !await db.Users.AnyAsync())
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var department = new Department { Title = "باشگاه مشتریان" };
        db.Departments.Add(department);
        await db.SaveChangesAsync();
        db.Users.Add(new User { Name = "مدیر سامانه", DepartmentId = department.Id, Phone = phone, Role = "Admin" });
        db.Catalog.AddRange(new CatalogEntry { DepartmentId = department.Id, Title = "خدماتی", Kind = "message-types", Nature = "Transactional" },
            new CatalogEntry { DepartmentId = department.Id, Title = "تبلیغاتی", Kind = "message-types", Nature = "Promotional" });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }
}
if (args.Contains("--migrate-only")) return;

app.UseRequestLocalization(new RequestLocalizationOptions().SetDefaultCulture("fa-IR")
    .AddSupportedCultures("fa-IR").AddSupportedUICultures("fa-IR"));
app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapControllers();
if (workers) app.Services.RegisterPanelJobs();
await app.RunAsync();
