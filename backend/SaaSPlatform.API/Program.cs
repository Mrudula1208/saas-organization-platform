
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SaaSPlatform.Application.Interfaces;
using SaaSPlatform.Application.Services;
using SaaSPlatform.Infrastructure.Data;
using SaaSPlatform.Infrastructure.Repositories;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using SaaSPlatform.API.Middleware;
using FluentValidation;
using SaaSPlatform.API.Configurations;
using Microsoft.Extensions.Options;
using System.IO;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using SaaSPlatform.API.HealthChecks;

namespace SaaSPlatform.API
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.

            builder.Services.AddControllers()
                .AddJsonOptions(options =>
                {
                    options.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
                });
            builder.Services.Configure<StorageSettings>(builder.Configuration.GetSection("StorageSettings"));
            builder.Services.Configure<SaaSPlatform.Application.DTOS.Email.EmailSettings>(builder.Configuration.GetSection("EmailSettings"));
            builder.Services.AddScoped<IEmailService, EmailService>();
            builder.Services.AddScoped<IUserRepository, UserRepository>();
            builder.Services.AddScoped<IUserService, UserService>();

            builder.Services.AddScoped<ITenantRepository, TenantRepository>();
            builder.Services.AddScoped<ITenantService, TenantService>();

            builder.Services.AddScoped<ISubscriptionPlanService, SubscriptionPlanService>();
            builder.Services.AddScoped<ISubscriptionPlanRepository, SubscriptionPlanRepository>();

            builder.Services.AddScoped<ITaskRepository, TaskRepository>();
            builder.Services.AddScoped<ITaskService, TaskService>();

            builder.Services.AddScoped<IPaymentService, PaymentService>();
            builder.Services.AddScoped<IPaymentRepository, PaymentRepository>();

            builder.Services.AddScoped<IBillingService, BillingService>();

            builder.Services.AddScoped<IReportService, ReportService>();
            builder.Services.AddScoped<IReportRepository, ReportRepository>();

            builder.Services.AddScoped<IProjectMemberRepository, ProjectMemberRepository>();
            builder.Services.AddScoped<IProjectMemberService, ProjectMemberService>();

            builder.Services.AddScoped<IProjectRepository, ProjectRepository>();
            builder.Services.AddScoped<IProjectService, ProjectService>();

            // 🔐 Register New Services
            builder.Services.AddMemoryCache();
            builder.Services.AddSingleton<ITokenBlacklistService, TokenBlacklistService>();
            builder.Services.AddScoped<IAuthService, AuthService>();
            builder.Services.AddScoped<ISystemLogRepository, SystemLogRepository>();

            builder.Services.AddScoped<INotificationRepository, NotificationRepository>();
            builder.Services.AddScoped<INotificationService, NotificationService>();

            builder.Services.AddScoped<IPlatformSettingsRepository, PlatformSettingsRepository>();
            builder.Services.AddScoped<IPlatformSettingsService, PlatformSettingsService>();

            builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();

            // 🔄 FluentValidation
            builder.Services.AddValidatorsFromAssembly(typeof(Program).Assembly);

            // 🌐 CORS: Restrict to confirmed Netlify production, staging, and local dev origins
            var corsOriginsConfig = builder.Configuration["Cors:AllowedOrigins"]
                ?? builder.Configuration["Cors__AllowedOrigins"]
                ?? Environment.GetEnvironmentVariable("Cors__AllowedOrigins");

            var allowedOrigins = (corsOriginsConfig ?? "")
                .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(o => o.Trim())
                .Where(o => !string.IsNullOrEmpty(o))
                .ToList();

            if (allowedOrigins.Count == 0)
            {
                allowedOrigins.Add("https://saas-platform-app.netlify.app");
                allowedOrigins.Add("http://localhost:4200");
            }

            builder.Services.AddCors(options =>
            {
                options.AddPolicy("AllowAngular", policy =>
                {
                    policy.SetIsOriginAllowed(origin =>
                    {
                        if (string.IsNullOrWhiteSpace(origin)) return false;
                        return allowedOrigins.Any(allowed =>
                        {
                            if (allowed.Contains("*"))
                            {
                                var pattern = "^" + System.Text.RegularExpressions.Regex.Escape(allowed).Replace("\\*", ".*") + "$";
                                return System.Text.RegularExpressions.Regex.IsMatch(origin, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                            }
                            return string.Equals(origin.TrimEnd('/'), allowed.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
                        });
                    })
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials()
                    .WithExposedHeaders("Content-Disposition");
                });
            });

            // 🔑 Read production secrets from environment variables or configuration
            var jwtKey = builder.Configuration["Jwt:Key"]
                ?? builder.Configuration["Jwt__Key"]
                ?? Environment.GetEnvironmentVariable("Jwt__Key");

            if (string.IsNullOrEmpty(jwtKey) || jwtKey.Length < 32)
            {
                throw new InvalidOperationException("Jwt:Key is not configured or is less than 32 characters. Ensure Jwt:Key or environment variable Jwt__Key is set.");
            }

            var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
                ?? builder.Configuration["ConnectionStrings__DefaultConnection"]
                ?? Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured. Ensure ConnectionStrings:DefaultConnection or environment variable ConnectionStrings__DefaultConnection is set.");
            }

            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        ValidIssuer = builder.Configuration["Jwt:Issuer"],
                        ValidAudience = builder.Configuration["Jwt:Audience"],
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
                    };
                    options.Events = new JwtBearerEvents
                    {
                        OnMessageReceived = context =>
                        {
                            var accessToken = context.Request.Query["access_token"].FirstOrDefault()
                                           ?? context.Request.Query["token"].FirstOrDefault();
                            if (!string.IsNullOrEmpty(accessToken))
                            {
                                context.Token = accessToken;
                            }
                            return Task.CompletedTask;
                        },
                        OnTokenValidated = context =>
                        {
                            var blacklistService = context.HttpContext.RequestServices.GetService<ITokenBlacklistService>();
                            if (blacklistService != null)
                            {
                                var authHeader = context.Request.Headers["Authorization"].FirstOrDefault();
                                var rawToken = authHeader?.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) == true
                                    ? authHeader.Substring(7).Trim()
                                    : context.Request.Query["access_token"].FirstOrDefault() ?? context.Request.Query["token"].FirstOrDefault();

                                if (!string.IsNullOrEmpty(rawToken) && blacklistService.IsTokenBlacklisted(rawToken))
                                {
                                    context.Fail("This token has been revoked.");
                                }
                            }
                            return Task.CompletedTask;
                        }
                    };
                });

            // Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen(c =>
            {
                c.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo { Title = "SaaS Platform API", Version = "v1" });
                // Configure JWT Authentication in Swagger
                c.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
                {
                    Description = "JWT Authorization header using the Bearer scheme. Example: \"Authorization: Bearer {token}\"",
                    Name = "Authorization",
                    In = Microsoft.OpenApi.Models.ParameterLocation.Header,
                    Type = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
                    Scheme = "Bearer"
                });
                c.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
                {
                    {
                        new Microsoft.OpenApi.Models.OpenApiSecurityScheme
                        {
                            Reference = new Microsoft.OpenApi.Models.OpenApiReference
                            {
                                Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                                Id = "Bearer"
                            }
                        },
                        new string[] {}
                    }
                });
            });

            builder.Services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlServer(connectionString));
            
            // 🩺 Health Checks for container orchestrators (Docker, Kubernetes) and load balancers
            builder.Services.AddHealthChecks()
                .AddCheck<DatabaseHealthCheck>("Database");

            // 🛡️ Rate Limiting to protect sensitive auth endpoints and prevent API abuse
            builder.Services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = async (context, token) =>
                {
                    context.HttpContext.Response.ContentType = "application/json";
                    await context.HttpContext.Response.WriteAsync(
                        "{\"success\":false,\"message\":\"Too many requests. Please slow down and try again later.\"}",
                        cancellationToken: token);
                };

                options.AddFixedWindowLimiter("auth-policy", opt =>
                {
                    opt.PermitLimit = 10;
                    opt.Window = TimeSpan.FromMinutes(1);
                    opt.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
                    opt.QueueLimit = 0;
                });

                options.AddSlidingWindowLimiter("general-policy", opt =>
                {
                    opt.PermitLimit = 120;
                    opt.Window = TimeSpan.FromMinutes(1);
                    opt.SegmentsPerWindow = 4;
                    opt.QueueLimit = 0;
                });
            });
            
            var app = builder.Build();

            // Create the uploads folder on startup so it works in local and production environments.
            try
            {
                var storageSettings = app.Services.GetRequiredService<IOptions<StorageSettings>>().Value;
                var uploadsPath = Path.Combine(app.Environment.ContentRootPath, storageSettings.UploadsPath);
                Directory.CreateDirectory(uploadsPath);
            }
            catch
            {
                // Startup must not fail if the uploads folder cannot be created up-front.
                // The upload endpoint creates it again on demand.
            }

            // Automatically apply EF Core migrations on startup
            using (var scope = app.Services.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                try
                {
                    dbContext.Database.Migrate();
                    SaaSPlatform.Infrastructure.SeedData.Initialize(dbContext, builder.Configuration, app.Environment.IsDevelopment()).GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Database Migration at startup skipped/failed: {ex.Message}");
                }
            }

            // Configure the HTTP request pipeline.
            // The exception middleware runs first so that every later failure
            // (static files, CORS, authentication, endpoints) returns a clean JSON error.
            app.UseMiddleware<ExceptionMiddleware>();

            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }
            app.UseHttpsRedirection();
            app.UseStaticFiles();
            app.UseCors("AllowAngular");
            app.UseRateLimiter();
            app.UseAuthentication();
            app.UseAuthorization();

            app.MapControllers();
            app.MapHealthChecks("/health", new HealthCheckOptions
            {
                ResponseWriter = async (context, report) =>
                {
                    context.Response.ContentType = "application/json";
                    var response = new
                    {
                        status = report.Status.ToString(),
                        totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
                        timestamp = DateTime.UtcNow,
                        checks = report.Entries.Select(e => new
                        {
                            name = e.Key,
                            status = e.Value.Status.ToString(),
                            description = e.Value.Description,
                            durationMs = Math.Round(e.Value.Duration.TotalMilliseconds, 2)
                        })
                    };
                    await context.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(response));
                }
            });
            app.MapHealthChecks("/health/live", new HealthCheckOptions
            {
                Predicate = _ => false
            });

            app.Run();
        }
    }
}
