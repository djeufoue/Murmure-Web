using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Murmure.Api;

var builder = WebApplication.CreateBuilder(args);

// Production secrets are mounted at runtime, never included in the image.
var settingsFile = Environment.GetEnvironmentVariable("MURMURE_SETTINGS_FILE");

if (!string.IsNullOrWhiteSpace(settingsFile))
{
    builder.Configuration.AddJsonFile(settingsFile, optional: false, reloadOnChange: false);
    builder.Configuration.AddEnvironmentVariables();
    builder.Configuration.AddCommandLine(args);
}

if (!builder.Environment.IsDevelopment() && !builder.Environment.IsProduction())
{
    throw new InvalidOperationException("Environnement Development ou Production attendu.");
}

var productionHosting = builder.Environment.IsProduction()
    ? new ProductionHosting(builder.Configuration)
    : null;

if (productionHosting is not null)
{
    builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(
        productionHosting.ConfigureForwarding
    );
    builder.Services.AddHsts(options =>
    {
        options.MaxAge = TimeSpan.FromDays(30);
        options.IncludeSubDomains = false;
    });
}

builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 128 * 1024);

var dataDirectory = Path.GetFullPath(
    builder.Configuration["DataDirectory"]
        ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data")
);
Directory.CreateDirectory(dataDirectory);
builder.Services.AddSingleton(new OtpHasher(dataDirectory));
builder.Services.AddSingleton(new EncryptedFileStorage(dataDirectory));
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connexion DefaultConnection manquante.")
    )
);
builder.Services.AddControllers();
builder.Services.AddSingleton<AccountPasswords>();
builder.Services.AddSingleton<DevInbox>();
builder.Services.AddSingleton<VerificationEmail>();
builder.Services.AddSingleton<Connections>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<CallRegistry>();
builder.Services.AddSingleton<CallIce>();
builder.Services.AddSingleton(new CallPushStore(dataDirectory));
builder.Services.AddSingleton<CallPush>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<CallPush>());
builder.Services.AddSingleton<CallEvents>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<CallEvents>());
builder.Services.AddHostedService<ConnectionJanitor>();
builder.Services.AddHostedService<UnreadReminders>();
builder.Services.AddSignalR(options =>
{
    // Background timers on phones can be delayed for more than a minute.
    options.ClientTimeoutInterval = TimeSpan.FromSeconds(120);
    options.EnableDetailedErrors = false;
    options.MaximumReceiveMessageSize = 64 * 1024;
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.AddPolicy("password-login", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            }
        )
    );
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 240,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            }
        )
    );
});

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    if (
        builder.Environment.IsDevelopment()
        || builder.Configuration.GetValue<bool>("Database:MigrateOnly")
    )
    {
        database.Database.Migrate();
    }
    else if (database.Database.GetPendingMigrations().Any())
    {
        throw new InvalidOperationException("Migrations Murmure requises avant le démarrage.");
    }
}

if (builder.Configuration.GetValue<bool>("Database:MigrateOnly"))
{
    return;
}

if (productionHosting is not null)
{
    // Check the physical peer before trusting any forwarded header.
    app.Use(
        async (httpContext, next) =>
        {
            if (!productionHosting.IsTrustedProxy(httpContext.Connection.RemoteIpAddress))
            {
                httpContext.Response.StatusCode = 403;
                return;
            }

            await next();
        }
    );
    app.UseForwardedHeaders();
    app.Use(
        async (httpContext, next) =>
        {
            if (!productionHosting.IsPublicRequest(httpContext.Request))
            {
                httpContext.Response.StatusCode = 400;
                return;
            }

            if (httpContext.Request.Path.StartsWithSegments("/api/dev"))
            {
                httpContext.Response.StatusCode = 404;
                return;
            }

            await next();
        }
    );
    app.UseHsts();
}

var writeLock = new SemaphoreSlim(1, 1);
app.Use(
    async (httpContext, next) =>
    {
        var remoteAddress = httpContext.Connection.RemoteIpAddress;

        if (
            productionHosting is null
            && (remoteAddress is null || !IPAddress.IsLoopback(remoteAddress))
        )
        {
            httpContext.Response.StatusCode = 403;
            return;
        }

        httpContext.Response.Headers["X-Content-Type-Options"] = "nosniff";
        httpContext.Response.Headers["Referrer-Policy"] = "no-referrer";
        httpContext.Response.Headers["Permissions-Policy"] =
            "camera=(self), microphone=(self), geolocation=()";
        var websocketOrigin =
            (httpContext.Request.IsHttps ? "wss://" : "ws://") + httpContext.Request.Host;
        httpContext.Response.Headers["Content-Security-Policy"] =
            $"default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; connect-src 'self' blob: {websocketOrigin}; font-src 'self'; media-src 'self' blob:; object-src 'none'; base-uri 'self'; frame-ancestors 'none'; form-action 'self'";

        var isApiRequest = httpContext.Request.Path.StartsWithSegments("/api");

        var isHubRequest = httpContext.Request.Path.StartsWithSegments("/hubs");

        if (isApiRequest || isHubRequest)
        {
            httpContext.Response.Headers.CacheControl = "no-store";
        }

        if (isApiRequest || isHubRequest)
        {
            var origin = httpContext.Request.Headers.Origin.ToString();

            var expected = httpContext.Request.Scheme + "://" + httpContext.Request.Host;

            if (
                origin.Length > 0
                && !string.Equals(origin, expected, StringComparison.OrdinalIgnoreCase)
            )
            {
                httpContext.Response.StatusCode = 403;
                return;
            }

            if (httpContext.Request.Headers["Sec-Fetch-Site"] == "cross-site")
            {
                httpContext.Response.StatusCode = 403;
                return;
            }

            if (
                isApiRequest
                && !HttpMethods.IsGet(httpContext.Request.Method)
                && httpContext.Request.Headers["X-Murmure"] != "1"
            )
            {
                httpContext.Response.StatusCode = 403;
                return;
            }
        }

        await next();
    }
);
app.UseRouting();
app.UseRateLimiter();
app.Use(
    async (httpContext, next) =>
    {
        var isWriteRequest =
            httpContext.Request.Path.StartsWithSegments("/api")
            && !HttpMethods.IsGet(httpContext.Request.Method);

        if (isWriteRequest)
        {
            await writeLock.WaitAsync(httpContext.RequestAborted);
        }

        try
        {
            var database = httpContext.RequestServices.GetRequiredService<ApplicationDbContext>();

            if (httpContext.Request.Cookies.TryGetValue(Security.Cookie, out var token))
            {
                var hash = Security.Hash(token);

                var session = await database.Sessions.SingleOrDefaultAsync(x =>
                    x.TokenHash == hash
                );

                if (session is not null && session.ExpiresAt > Security.UtcNow)
                {
                    httpContext.Items["userId"] = session.UserId;
                    httpContext.Items["sessionId"] = session.Id;
                }
            }

            var requestPath = httpContext.Request.Path;

            var allowsAnonymousAccess =
                requestPath.StartsWithSegments("/api/auth")
                || requestPath == "/api/health"
                || requestPath.StartsWithSegments("/api/dev");

            if (
                (requestPath.StartsWithSegments("/api") || requestPath.StartsWithSegments("/hubs"))
                && !allowsAnonymousAccess
                && !httpContext.Items.ContainsKey("userId")
            )
            {
                httpContext.Response.StatusCode = 401;
                return;
            }

            await next();
        }
        catch (BadHttpRequestException)
        {
            if (!httpContext.Response.HasStarted)
            {
                httpContext.Response.StatusCode = 400;
                await httpContext.Response.WriteAsJsonAsync(new { error = "Requête invalide." });
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            if (!httpContext.Response.HasStarted)
            {
                httpContext.Response.StatusCode = 409;
                await httpContext.Response.WriteAsJsonAsync(
                    new { error = "Le message a changé. Rechargez la conversation." }
                );
            }
        }
        catch (DbUpdateException)
        {
            if (!httpContext.Response.HasStarted)
            {
                httpContext.Response.StatusCode = 409;
                await httpContext.Response.WriteAsJsonAsync(
                    new { error = "Cette opération entre en conflit avec des données existantes." }
                );
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            app.Logger.LogError(
                "Erreur interne Murmure ({Type}). Aucun contenu de requête journalisé.",
                exception.GetType().Name
            );

            if (!httpContext.Response.HasStarted)
            {
                httpContext.Response.StatusCode = 500;
                await httpContext.Response.WriteAsJsonAsync(
                    new { error = "Erreur interne. Réessayez." }
                );
            }
        }
        finally
        {
            if (isWriteRequest)
            {
                writeLock.Release();
            }
        }
    }
);
app.MapControllers();
app.MapHub<ChatHub>("/hubs/chat", options => options.AllowStatefulReconnects = true);
app.UseDefaultFiles();
app.UseStaticFiles(
    new StaticFileOptions
    {
        OnPrepareResponse = httpContext =>
        {
            if (httpContext.File.Name.EndsWith(".html"))
            {
                httpContext.Context.Response.Headers.CacheControl = "no-store";
            }
        },
    }
);
app.Map("/api/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html");
app.Run();
