using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using System.Threading.RateLimiting;
using TaskApi.Business.Services.Implementations;
using TaskApi.Business.Services.Interfaces;
using TaskApi.DataAccess;
using TaskApi.DataAccess.Repositories.Implementations;
using TaskApi.DataAccess.Repositories.Interfaces;
using TaskApi.Presentation.Middleware;

namespace TaskApi
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // JWT imza açarı: repo-da SAXLANMIR — user-secrets (dev) və ya
            // Jwt__Key mühit dəyişəni (prod) ilə verilməlidir. Açar zəif/yoxdursa
            // proqram başlamır ki, təhlükəsiz olmayan default-a heç vaxt qayıtmasın.
            var jwtKey = builder.Configuration["Jwt:Key"];
            const string oldPlaceholder = "CHANGE_THIS_TO_A_LONG_RANDOM_SECRET_KEY_MIN_32_CHARS";
            if (string.IsNullOrWhiteSpace(jwtKey)
                || jwtKey == oldPlaceholder
                || Encoding.UTF8.GetByteCount(jwtKey) < 32)
            {
                throw new InvalidOperationException(
                    "JWT imza açarı (Jwt:Key) təyin olunmayıb və ya çox zəifdir (min 32 bayt). " +
                    "Development üçün: dotnet user-secrets set \"Jwt:Key\" \"<güclü təsadüfi açar>\". " +
                    "Production üçün: Jwt__Key mühit dəyişənini təyin edin.");
            }

            builder.Services.AddDbContext<AppDbContext>(opt =>
                opt.UseSqlite("Data Source=taskapi.db"));
            // builder.Services.AddDbContext<AppDbContext>(opt =>
            //     opt.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

            builder.Services.AddIdentity<AppUser, IdentityRole<Guid>>(options =>
            {
                options.User.RequireUniqueEmail = false;

                // Parol siyasəti — mövcud avtomatik parollar (Soyad+123) bu şərtləri
                // ödəyir, ona görə cari axın sınmır.
                options.Password.RequireDigit = true;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = false;
                options.Password.RequiredLength = 6;

                // Brute-force müdafiəsi: 5 səhv cəhddən sonra hesab 15 dəqiqə kilidlənir
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
                .AddEntityFrameworkStores<AppDbContext>()
                .AddDefaultTokenProviders();

            builder.Services.ConfigureApplicationCookie(options =>
            {
                options.Events.OnRedirectToLogin = ctx =>
                {
                    ctx.Response.StatusCode = 401;
                    return Task.CompletedTask;
                };
                options.Events.OnRedirectToAccessDenied = ctx =>
                {
                    ctx.Response.StatusCode = 403;
                    return Task.CompletedTask;
                };
            });

            builder.Services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(opt =>
            {
                opt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = builder.Configuration["Jwt:Issuer"],
                    ValidAudience = builder.Configuration["Jwt:Audience"],
                    IssuerSigningKey = new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(jwtKey))
                };
            });

            builder.Services.AddAuthorization();

            // Brute-force müdafiəsi: login endpoint-inə IP başına sürət limiti
            // (dəqiqədə 10 cəhd). Hesab kilidi ilə birlikdə işləyir.
            builder.Services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = 429;
                options.AddPolicy("login", httpContext =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "naməlum",
                        factory: _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 20,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0
                        }));
            });

            builder.Services.AddControllers();

            // Data Access
            builder.Services.AddScoped<ITaskRepository, TaskRepository>();
            builder.Services.AddScoped<INotificationRepository, NotificationRepository>();
            builder.Services.AddScoped<IUserRepository, UserRepository>();
            builder.Services.AddScoped<IUserRankRepository, UserRankRepository>();
            builder.Services.AddScoped<IInstitutionRepository, InstitutionRepository>();
            builder.Services.AddScoped<IDepartmentRepository, DepartmentRepository>();
            builder.Services.AddScoped<IAnnouncementRepository, AnnouncementRepository>();
            builder.Services.AddScoped<IChatRepository, ChatRepository>();
            builder.Services.AddScoped<IActivityLogRepository, ActivityLogRepository>();
            builder.Services.AddScoped<INoteRepository, NoteRepository>();

            // Business
            builder.Services.AddScoped<ITaskService, TaskService>();
            builder.Services.AddScoped<INotificationService, NotificationService>();
            builder.Services.AddScoped<IAuthService, AuthService>();
            builder.Services.AddScoped<IUserService, UserService>();
            builder.Services.AddScoped<IRankService, RankService>();
            builder.Services.AddScoped<IInstitutionService, InstitutionService>();
            builder.Services.AddScoped<IDepartmentService, DepartmentService>();
            builder.Services.AddScoped<IAnnouncementService, AnnouncementService>();
            builder.Services.AddScoped<IChatService, ChatService>();
            builder.Services.AddScoped<IActivityLogService, ActivityLogService>();
            builder.Services.AddScoped<INoteService, NoteService>();

            var allowedOrigins = builder.Environment.IsDevelopment()
                ? new[] { "http://localhost:5173", "http://127.0.0.1:5173" }
                : (builder.Configuration["Cors:AllowedOrigins"] ?? string.Empty)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (allowedOrigins.Length == 0)
                throw new InvalidOperationException(
                    "Production üçün Cors:AllowedOrigins dəyərində frontend origin-i təyin edin.");

            builder.Services.AddCors(options =>
            {
                options.AddPolicy("AllowFrontend", policy =>
                {
                    policy.WithOrigins(allowedOrigins)
                          .AllowAnyMethod()
                          .AllowAnyHeader();
                });
            });

            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen();

            var app = builder.Build();

            await DbInitializer.InitializeAsync(app.Services);

            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }

            app.UseApiExceptionHandling();

            if (!app.Environment.IsDevelopment())
                app.UseHttpsRedirection();

            app.UseCors("AllowFrontend");

            app.UseRateLimiter();

            app.UseAuthentication();
            app.UseAuthorization();

            app.UseAuditLogging();

            app.MapControllers();

            await app.RunAsync();
        }
    }
}
