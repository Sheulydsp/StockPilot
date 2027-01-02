using StockPilot.Application.StockAlerts.Interfaces;
using StockPilot.Application.StockAlerts.Services;
using Microsoft.AspNetCore.SignalR;
using StockPilot.Application.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using System.Threading.RateLimiting;
using StockPilot.Api.Services;
using StockPilot.Application.Products;
using StockPilot.Application.Sales;
using StockPilot.Application.Purchasing;
using StockPilot.Infrastructure.Persistence;
using StockPilot.Application.Finance.Commands;
using StockPilot.Application.Finance.Interfaces;
using StockPilot.Application.Finance.Queries;
using StockPilot.Application.Coupons;
using StockPilot.Application.Shipping;
using StockPilot.Application.Categories;

var builder = WebApplication.CreateBuilder(args);
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
builder.Services.AddSingleton<SalesPdf>();

builder.Services.AddControllers();
builder.Services.AddSingleton<ITestGateway, TestGateway>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddHostedService<PaymentWorker>();
builder.Services.AddSignalR();
builder.Services.AddSingleton<ICustomerUpdates, CustomerUpdates>();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        await context.HttpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Too many requests",
            Detail = "Please wait before trying again."
        }, options: null, contentType: "application/problem+json", cancellationToken);
    };

    options.AddPolicy("auth-factor", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 8, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy("auth-login", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy("auth-email", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(15), QueueLimit = 0 }));
    options.AddPolicy("auth-token", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddHealthChecks().AddCheck<DatabaseReadinessHealthCheck>("databases", tags: ["ready"]);
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection("Email"));
builder.Services.AddSingleton<IEmailSender, EmailSender>();
builder.Services.AddHostedService<EmailOutboxWorker>();
builder.Services.AddAuthorization();
var connection = builder.Configuration.GetConnectionString("StockPilotDb")
    ?? throw new InvalidOperationException("Configure ConnectionStrings:StockPilotDb.");
var demo = builder.Configuration.GetValue<bool>("Demo:Enabled");
if (demo && (!builder.Environment.IsDevelopment() ||
    new Npgsql.NpgsqlConnectionStringBuilder(connection).Database != "StockPilotDemo"))
    throw new InvalidOperationException("Demo data requires Development and the StockPilotDemo database.");

builder.Services.AddDbContext<AuthDbContext>(options =>
    options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", "auth")));
builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedAccount = true;
        options.SignIn.RequireConfirmedEmail = true;
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = false;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
    })
    .AddEntityFrameworkStores<AuthDbContext>()
    .AddDefaultTokenProviders();
builder.Services.ConfigureApplicationCookie(options =>
{
    // Check the stamp on every request so enabling a factor invalidates older sessions.
    var validate = options.Events.OnValidatePrincipal;
    options.Events.OnValidatePrincipal = async context =>
    {
        if (context.Principal is { } principal)
        {
            var signIn = context.HttpContext.RequestServices.GetRequiredService<SignInManager<IdentityUser>>();
            if (await signIn.ValidateSecurityStampAsync(principal) == null)
            {
                context.RejectPrincipal();
                return;
            }
        }
        await validate(context);
    };
    options.Cookie.Name = "StockPilot.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});
builder.Services.AddCors(options => options.AddPolicy("frontend", policy =>
    policy.WithOrigins("http://localhost:5173").AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddDbContext<InventoryDbContext>(options =>
    options.UseNpgsql(connection, pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", "inventory")));

// Category management
builder.Services.AddScoped<
    ICategoryRepository,
    CategoryRepository>();

builder.Services.AddScoped<
    ICategoryService,
    CategoryService>();

// Product photo retrieval
builder.Services.AddScoped<
    IProductPhotoQuery,
    ProductPhotoQuery>();
builder.Services.AddScoped<ProductRepository>();

builder.Services.AddScoped<IProductRepository>(
    sp => sp.GetRequiredService<ProductRepository>());

builder.Services.AddScoped<ISaleProductLookup>(
    sp => sp.GetRequiredService<ProductRepository>());
builder.Services.AddScoped<IInventoryService, InventoryService>();
builder.Services.AddScoped<IStockAlertRepository, StockAlertRepository>();
builder.Services.AddScoped<IStockAlertService, StockAlertService>();
// Finance - Queries
builder.Services.AddScoped<IProfitReadRepository, ProfitReadRepository>();
builder.Services.AddScoped<IProfitQueryService, ProfitQueryService>();

// Finance - Commands
builder.Services.AddScoped<IProfitWriteRepository, ProfitWriteRepository>();
builder.Services.AddScoped<IProfitCommandService, ProfitCommandService>();
builder.Services.AddScoped<ISaleRepository, SaleRepository>();
builder.Services.AddScoped<OrderSettingsRepository>();

builder.Services.AddScoped<IOrderSettingsRepository>(
    sp => sp.GetRequiredService<OrderSettingsRepository>());

builder.Services.AddScoped<IShippingRepository>(
    sp => sp.GetRequiredService<OrderSettingsRepository>());

builder.Services.AddScoped<IShippingService, ShippingService>();
builder.Services.AddScoped<ICouponRepository, CouponRepository>();
builder.Services.AddScoped<ICouponService, CouponService>();
builder.Services.AddScoped<IReturnRepository, ReturnRepository>();
builder.Services.AddScoped<IReturnRequests, ReturnRepository>();
builder.Services.AddScoped<ISalesService, SalesService>();
builder.Services.AddScoped<IPurchasingRepository, PurchasingRepository>();
builder.Services.AddScoped<IPurchasingService, PurchasingService>();

var app = builder.Build();

app.UseExceptionHandler();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors("frontend");
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.Use(async (context, next) =>
{
    await next();
    var request = context.Request;
    if (context.Response.StatusCode is >= 200 and < 300 &&
        request.Method is "POST" or "PUT" or "PATCH" or "DELETE" &&
        request.Path.StartsWithSegments("/api") &&
        !request.Path.StartsWithSegments("/api/auth") &&
        !request.Path.Value!.Contains("notification", StringComparison.OrdinalIgnoreCase))
    {
        try
        {
            var inventory = context.RequestServices.GetRequiredService<InventoryDbContext>();
            foreach (var recipient in inventory.RestockRecipients)
                await context.RequestServices.GetRequiredService<ICustomerUpdates>().NotifyAsync(recipient);
            var hub = context.RequestServices.GetRequiredService<IHubContext<AdminNotificationHub>>();
            await hub.Clients.All.SendAsync("OverviewChanged");
        }
        catch (Exception ex) { app.Logger.LogWarning(ex, "Overview refresh failed"); }
    }
});
app.MapControllers();
app.MapHub<CustomerNotificationHub>("/api/customer/notification-hub");
app.MapHub<AdminNotificationHub>("/api/admin/notification-hub");
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });
app.MapFallbackToFile("index.html");

await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
    if (database.Database.IsNpgsql())
        await database.Database.MigrateAsync();
    else
        await database.Database.EnsureCreatedAsync();

    if (!demo && !await database.Products.AnyAsync())
    {
        database.Products.AddRange(
            new StockPilot.Domain.Products.Product("COF-001", "House Blend Coffee", 12.50m, 24, 5, "Medium roast, 1 lb bag"),
            new StockPilot.Domain.Products.Product("TEA-014", "Earl Grey Tea", 8.75m, 18, 4, "Loose leaf, 100 g tin"),
            new StockPilot.Domain.Products.Product("MUG-020", "Ceramic Travel Mug", 16.00m, 3, 6, "12 oz, insulated"));
        await database.SaveChangesAsync();
    }

    var authDatabase = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
    if (authDatabase.Database.IsNpgsql())
        await authDatabase.Database.MigrateAsync();
    else
        await authDatabase.Database.EnsureCreatedAsync();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("AuthSeeder");
    await AuthSeeder.SeedAsync(scope.ServiceProvider, builder.Configuration, logger);
    if (demo) await DemoSeeder.SeedAsync(database);
}

app.Run();

public partial class Program;
