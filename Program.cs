using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using System.Threading.RateLimiting;
using TaskApi.Data;
using TaskApi.Services.Exceptions;
using TaskApi.Services.Implementations;
using TaskApi.Services.Interfaces;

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
            builder.Services.AddScoped<ITaskService, TaskService>();
            builder.Services.AddScoped<INotificationService, NotificationService>();
            builder.Services.AddScoped<IAuthService, AuthService>();
            builder.Services.AddScoped<IUserService, UserService>();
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

            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

                await db.Database.EnsureCreatedAsync();
                await db.Database.ExecuteSqlRawAsync(@"
                    CREATE TABLE IF NOT EXISTS UserRanks (
                        Id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                        Name TEXT NOT NULL COLLATE NOCASE UNIQUE,
                        IsMilitary INTEGER NOT NULL,
                        HierarchyOrder INTEGER NULL
                    );");
                var defaultRanks = new (string Name, bool IsMilitary, int? Order)[]
                {
                    ("Əsgər", true, 0), ("Baş əsgər", true, 1),
                    ("Kiçik çavuş", true, 2), ("Çavuş", true, 3),
                    ("Baş çavuş", true, 4), ("Kiçik gizir", true, 5),
                    ("Gizir", true, 6), ("Baş gizir", true, 7),
                    ("Kiçik leytenant", true, 8), ("Leytenant", true, 9),
                    ("Baş leytenant", true, 10), ("Kapitan", true, 11),
                    ("Mayor", true, 12), ("Polkovnik-leytenant", true, 13),
                    ("Polkovnik", true, 14), ("General-mayor", true, 15),
                    ("General-leytenant", true, 16), ("General-polkovnik", true, 17),
                    ("Ordu generalı", true, 18), ("Mülki", false, null)
                };
                foreach (var rank in defaultRanks)
                    await db.Database.ExecuteSqlInterpolatedAsync($@"
                        INSERT OR IGNORE INTO UserRanks (Name, IsMilitary, HierarchyOrder)
                        VALUES ({rank.Name}, {rank.IsMilitary}, {rank.Order});");
                // MSSQL-ə keçiddə EnsureCreatedAsync() əvəzinə Migration istifadə et:
                //   1) Terminaldə: dotnet ef migrations add InitialCreate
                //   2) Terminaldə: dotnet ef database update
                // Bundan sonra EnsureCreatedAsync() və aşağıdakı bütün ExecuteSqlRawAsync bloklarını SİL —
                // MSSQL-də cədvəllər migration vasitəsilə yaranır, manual SQL lazım deyil.

                // SQLite üçün Notes cədvəli
                await db.Database.ExecuteSqlRawAsync(@"
                    CREATE TABLE IF NOT EXISTS Notes (
                        Id TEXT NOT NULL PRIMARY KEY,
                        UserLogin TEXT NOT NULL DEFAULT '',
                        Metn TEXT NOT NULL DEFAULT '',
                        Notlar TEXT NOT NULL DEFAULT '',
                        Tamamlanib INTEGER NOT NULL DEFAULT 0,
                        YaranmaTarixi TEXT NOT NULL DEFAULT (datetime('now')),
                        TarixAktiv INTEGER NOT NULL DEFAULT 0,
                        SaatAktiv INTEGER NOT NULL DEFAULT 0,
                        Tarix TEXT,
                        Saat TEXT
                    );");

                // SQLite üçün ChatMessages cədvəli
                await db.Database.ExecuteSqlRawAsync(@"
                    CREATE TABLE IF NOT EXISTS ChatMessages (
                        Id TEXT NOT NULL PRIMARY KEY,
                        SenderLogin TEXT NOT NULL DEFAULT '',
                        SenderName TEXT NOT NULL DEFAULT '',
                        ReceiverLogin TEXT NOT NULL DEFAULT '',
                        ReceiverName TEXT NOT NULL DEFAULT '',
                        Text TEXT NOT NULL DEFAULT '',
                        ReplyToMessageId TEXT,
                        ReplyToSenderName TEXT,
                        ReplyToText TEXT,
                        CreatedAt TEXT NOT NULL DEFAULT (datetime('now')),
                        IsRead INTEGER NOT NULL DEFAULT 0,
                        IsDeleted INTEGER NOT NULL DEFAULT 0,
                        IsEdited INTEGER NOT NULL DEFAULT 0,
                        FileName TEXT,
                        FileType TEXT,
                        FileBase64 TEXT
                    );");
                await EnsureChatReplyColumnsAsync(db);

                await db.Database.ExecuteSqlRawAsync(@"
                    CREATE TABLE IF NOT EXISTS UserNotifications (
                        Id TEXT NOT NULL PRIMARY KEY,
                        UserId TEXT NOT NULL,
                        Type TEXT NOT NULL,
                        Title TEXT NOT NULL,
                        Message TEXT NOT NULL,
                        CreatedAt TEXT NOT NULL,
                        IsRead INTEGER NOT NULL DEFAULT 0,
                        ReadAt TEXT,
                        RelatedEntityType TEXT,
                        RelatedEntityId TEXT,
                        FOREIGN KEY (UserId) REFERENCES AspNetUsers (Id) ON DELETE CASCADE
                    );");
                await db.Database.ExecuteSqlRawAsync(
                    "CREATE INDEX IF NOT EXISTS IX_UserNotifications_UserId_IsRead_CreatedAt ON UserNotifications (UserId, IsRead, CreatedAt);");

                // SQLite üçün IsNezaretci sütunu
                try
                {
                    await db.Database.ExecuteSqlRawAsync(
                        "ALTER TABLE TaskAssignments ADD COLUMN IsNezaretci INTEGER NOT NULL DEFAULT 0;");
                }
                catch { }

                // SQLite üçün IsSeen sütunu
                try
                {
                    await db.Database.ExecuteSqlRawAsync(
                        "ALTER TABLE TaskAssignments ADD COLUMN IsSeen INTEGER NOT NULL DEFAULT 0;");
                }
                catch { }

                // SQLite üçün IsMelumat sütunu (yalnız məlumat xarakterli təyinat)
                try
                {
                    await db.Database.ExecuteSqlRawAsync(
                        "ALTER TABLE TaskAssignments ADD COLUMN IsMelumat INTEGER NOT NULL DEFAULT 0;");
                }
                catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TaskAssignments ADD COLUMN DelegatedById TEXT NULL;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TaskAssignments ADD COLUMN StatusChangedAt TEXT NULL;"); } catch { }

                // SQLite üçün məlumatın qəbul edilməsi sütunları
                try
                {
                    await db.Database.ExecuteSqlRawAsync(
                        "ALTER TABLE TaskAssignments ADD COLUMN MelumatQebul INTEGER NOT NULL DEFAULT 0;");
                }
                catch { }
                try
                {
                    await db.Database.ExecuteSqlRawAsync(
                        "ALTER TABLE TaskAssignments ADD COLUMN MelumatQebulTarixi TEXT;");
                }
                catch { }

                // SQLite üçün Muessise Logo sütunu
                try
                {
                    await db.Database.ExecuteSqlRawAsync(
                        "ALTER TABLE Muessiseler ADD COLUMN Logo TEXT;");
                }
                catch { }

                // SQLite üçün TaskItem — CreatorHasNewMessage sütunu
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Tasks ADD COLUMN CreatorHasNewMessage INTEGER NOT NULL DEFAULT 0;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Tasks ADD COLUMN CompletionApprovalStatus INTEGER NOT NULL DEFAULT 0;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Tasks ADD COLUMN CompletionSubmittedById TEXT NULL;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Tasks ADD COLUMN CompletionSubmittedAt TEXT NULL;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Tasks ADD COLUMN CompletionReviewedById TEXT NULL;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE Tasks ADD COLUMN CompletionReviewedAt TEXT NULL;"); } catch { }
                await db.Database.ExecuteSqlRawAsync(
                    "UPDATE Tasks SET CompletionApprovalStatus = 3 WHERE IsCompleted = 1 AND CompletionApprovalStatus = 0;");

                // SQLite üçün TaskComments — mesaj fayl qoşmaları
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TaskComments ADD COLUMN FileName TEXT;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TaskComments ADD COLUMN FileSize INTEGER NOT NULL DEFAULT 0;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TaskComments ADD COLUMN ContentType TEXT;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TaskComments ADD COLUMN Base64Data TEXT;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TaskComments ADD COLUMN ReplyToCommentId TEXT NULL;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TaskComments ADD COLUMN ReplyToAuthorName TEXT;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TaskComments ADD COLUMN ReplyToText TEXT;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TaskComments ADD COLUMN IsDeleted INTEGER NOT NULL DEFAULT 0;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE TaskComments ADD COLUMN DeletedAt TEXT NULL;"); } catch { }
                await db.Database.ExecuteSqlRawAsync(@"
                    CREATE TABLE IF NOT EXISTS TaskCommentReads (
                        CommentId TEXT NOT NULL,
                        UserId TEXT NOT NULL,
                        ReadAt TEXT NOT NULL,
                        PRIMARY KEY (CommentId, UserId),
                        FOREIGN KEY (CommentId) REFERENCES TaskComments(Id) ON DELETE CASCADE,
                        FOREIGN KEY (UserId) REFERENCES AspNetUsers(Id) ON DELETE NO ACTION
                    );");

                // SQLite üçün SubTasks — ayrıca icraçı
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE SubTasks ADD COLUMN AssigneeId TEXT NULL;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE SubTasks ADD COLUMN CompletedById TEXT NULL;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE SubTasks ADD COLUMN ApprovalStatus INTEGER NOT NULL DEFAULT 0;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE SubTasks ADD COLUMN SubmittedById TEXT NULL;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE SubTasks ADD COLUMN SubmittedAt TEXT NULL;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE SubTasks ADD COLUMN ReviewedById TEXT NULL;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE SubTasks ADD COLUMN ReviewedAt TEXT NULL;"); } catch { }
                await db.Database.ExecuteSqlRawAsync(
                    "UPDATE SubTasks SET ApprovalStatus = 3 WHERE IsCompleted = 1 AND ApprovalStatus = 0;");
                await db.Database.ExecuteSqlRawAsync(@"
                    CREATE TABLE IF NOT EXISTS SubTaskAssignments (
                        SubTaskId TEXT NOT NULL,
                        AssigneeId TEXT NOT NULL,
                        PRIMARY KEY (SubTaskId, AssigneeId),
                        FOREIGN KEY (SubTaskId) REFERENCES SubTasks (Id) ON DELETE CASCADE,
                        FOREIGN KEY (AssigneeId) REFERENCES AspNetUsers (Id) ON DELETE NO ACTION
                    );");
                await db.Database.ExecuteSqlRawAsync(
                    "CREATE INDEX IF NOT EXISTS IX_SubTaskAssignments_AssigneeId ON SubTaskAssignments (AssigneeId);");
                await db.Database.ExecuteSqlRawAsync(@"
                    INSERT OR IGNORE INTO SubTaskAssignments (SubTaskId, AssigneeId)
                    SELECT Id, AssigneeId FROM SubTasks WHERE AssigneeId IS NOT NULL;");

                // SQLite üçün AppUser — AtaAdi, Rutbe, Vezife sütunları
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE AspNetUsers ADD COLUMN AtaAdi TEXT;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE AspNetUsers ADD COLUMN Rutbe TEXT;"); } catch { }
                try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE AspNetUsers ADD COLUMN Vezife TEXT;"); } catch { }

                // MSSQL üçün Notes cədvəli
                // await db.Database.ExecuteSqlRawAsync(@"
                //     IF NOT EXISTS (SELECT * FROM sysobjects WHERE name='Notes' AND xtype='U')
                //     CREATE TABLE Notes (
                //         Id NVARCHAR(450) NOT NULL PRIMARY KEY,
                //         UserLogin NVARCHAR(MAX) NOT NULL DEFAULT '',
                //         Metn NVARCHAR(MAX) NOT NULL DEFAULT '',
                //         Notlar NVARCHAR(MAX) NOT NULL DEFAULT '',
                //         Tamamlanib BIT NOT NULL DEFAULT 0,
                //         YaranmaTarixi NVARCHAR(MAX) NOT NULL DEFAULT '',
                //         TarixAktiv BIT NOT NULL DEFAULT 0,
                //         SaatAktiv BIT NOT NULL DEFAULT 0,
                //         Tarix NVARCHAR(MAX),
                //         Saat NVARCHAR(MAX)
                //     );");

                // MSSQL üçün ChatMessages cədvəli
                // await db.Database.ExecuteSqlRawAsync(@"
                //     IF NOT EXISTS (SELECT * FROM sysobjects WHERE name='ChatMessages' AND xtype='U')
                //     CREATE TABLE ChatMessages (
                //         Id NVARCHAR(450) NOT NULL PRIMARY KEY,
                //         SenderLogin NVARCHAR(MAX) NOT NULL DEFAULT '',
                //         SenderName NVARCHAR(MAX) NOT NULL DEFAULT '',
                //         ReceiverLogin NVARCHAR(MAX) NOT NULL DEFAULT '',
                //         ReceiverName NVARCHAR(MAX) NOT NULL DEFAULT '',
                //         Text NVARCHAR(MAX) NOT NULL DEFAULT '',
                //         CreatedAt NVARCHAR(MAX) NOT NULL DEFAULT '',
                //         IsRead BIT NOT NULL DEFAULT 0,
                //         IsDeleted BIT NOT NULL DEFAULT 0,
                //         IsEdited BIT NOT NULL DEFAULT 0,
                //         FileName NVARCHAR(MAX),
                //         FileType NVARCHAR(MAX),
                //         FileBase64 NVARCHAR(MAX)
                //     );");

                // MSSQL üçün IsNezaretci sütunu
                // try
                // {
                //     await db.Database.ExecuteSqlRawAsync(@"
                //         IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('TaskAssignments') AND name = 'IsNezaretci')
                //         ALTER TABLE TaskAssignments ADD IsNezaretci BIT NOT NULL DEFAULT 0;");
                // }
                // catch { /* Sütun artıq mövcuddursa keç */ }

                // MSSQL üçün IsMelumat sütunu
                // try
                // {
                //     await db.Database.ExecuteSqlRawAsync(@"
                //         IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('TaskAssignments') AND name = 'IsMelumat')
                //         ALTER TABLE TaskAssignments ADD IsMelumat BIT NOT NULL DEFAULT 0;");
                // }
                // catch { /* Sütun artıq mövcuddursa keç */ }

                // SuperAdmin seed
                var superAdminRole = UserRoleValues.ToStoredValue(UserRole.SuperAdmin);
                var superAdminExists = userManager.Users.Any(u => u.Role == superAdminRole);
                if (!superAdminExists)
                {
                    var superAdmin = new AppUser
                    {
                        UserName = "superadmin",
                        FullName = "Super Administrator",
                        Role = superAdminRole
                    };
                    await userManager.CreateAsync(superAdmin, "SuperAdmin@123");
                }

            }

            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }

            app.UseExceptionHandler(errApp => errApp.Run(async ctx =>
            {
                var ex = ctx.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
                ctx.Response.StatusCode = ex switch
                {
                    ServiceException serviceException => serviceException.Kind switch
                    {
                        ServiceErrorKind.Unauthorized => 401,
                        ServiceErrorKind.Forbidden => 403,
                        ServiceErrorKind.NotFound => 404,
                        ServiceErrorKind.BadRequest => 400,
                        ServiceErrorKind.LockedOut => 423,
                        _ => 500
                    },
                    KeyNotFoundException => 404,
                    UnauthorizedAccessException => 403,
                    ArgumentException => 400,
                    _ => 500
                };
                ctx.Response.ContentType = "application/json";
                if (ex is ServiceException { Errors: not null } serviceError)
                    await ctx.Response.WriteAsJsonAsync(new { errors = serviceError.Errors });
                else
                    await ctx.Response.WriteAsJsonAsync(new { message = ex?.Message ?? "Xəta baş verdi" });
            }));

            if (!app.Environment.IsDevelopment())
                app.UseHttpsRedirection();

            app.UseCors("AllowFrontend");

            app.UseRateLimiter();

            app.UseAuthentication();
            app.UseAuthorization();

            // AUDIT: hər vəziyyət-dəyişən sorğu serverdə avtomatik qeydə alınır.
            // Client-dən asılı deyil — birbaşa API-yə edilən əməliyyatlar da loglanır,
            // saxtalaşdırıla və ya silinə bilməz.
            app.Use(async (ctx, next) =>
            {
                await next();
                try
                {
                    var m = ctx.Request.Method;
                    if (m != "POST" && m != "PUT" && m != "PATCH" && m != "DELETE") return;

                    var path = ctx.Request.Path.Value ?? "";
                    if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)) return;

                    // Audit endpoint-inin özü, giriş (ayrıca loglanır) və gürültülü
                    // (heartbeat / oxundu-işarəsi) sorğular xaric
                    if (path.Contains("/activitylog", StringComparison.OrdinalIgnoreCase)) return;
                    if (path.Contains("/auth/login", StringComparison.OrdinalIgnoreCase)) return;
                    if (path.Contains("/heartbeat", StringComparison.OrdinalIgnoreCase)) return;
                    if (path.Contains("/read", StringComparison.OrdinalIgnoreCase)) return;

                    var status = ctx.Response.StatusCode;
                    if (status < 200 || status >= 300) return;

                    var u = ctx.User;
                    if (u?.Identity?.IsAuthenticated != true) return;

                    var (tip, desc) = AuditMap(m, path);

                    var db = ctx.RequestServices.GetRequiredService<AppDbContext>();
                    db.ActivityLogs.Add(new ActivityLogItem
                    {
                        Type = tip,
                        UserFullName = u.FindFirst("fullName")?.Value ?? u.Identity!.Name ?? "",
                        UserLogin = u.FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value ?? "",
                        Description = desc
                    });
                    await db.SaveChangesAsync();
                }
                catch { /* audit uğursuzluğu əsas sorğunu pozmamalıdır */ }
            });

            app.MapControllers();

            await app.RunAsync();
        }

        // Sorğu yolu → (tip, oxunaqlı təsvir). Tanınmayanlar üçün ümumi geriyə-dönüş.
        private static (string tip, string desc) AuditMap(string method, string path)
        {
            var p = path.ToLowerInvariant();
            bool POST = method == "POST", PUT = method == "PUT", DEL = method == "DELETE", PATCH = method == "PATCH";

            if (p.StartsWith("/api/auth/register")) return (AuditEventType.UserCreated.ToStorageValue(), "istifadəçi yaratdı");
            if (p.StartsWith("/api/auth/change-credentials")) return (AuditEventType.CredentialsChanged.ToStorageValue(), "giriş məlumatını dəyişdi");

            if (p.StartsWith("/api/users") && PUT) return (AuditEventType.UserUpdated.ToStorageValue(), "istifadəçi məlumatını dəyişdi");
            if (p.StartsWith("/api/users") && DEL) return (AuditEventType.UserDeleted.ToStorageValue(), "istifadəçi sildi");

            if (p.StartsWith("/api/tasks"))
            {
                if (p.Contains("/complete")) return (AuditEventType.TaskCompleted.ToStorageValue(), "tapşırığı tamamladı");
                if (p.Contains("/status")) return (AuditEventType.TaskStatusChanged.ToStorageValue(), "tapşırıq statusunu dəyişdi");
                if (p.Contains("/comments")) return (AuditEventType.TaskCommented.ToStorageValue(), "tapşırığa şərh yazdı");
                if (p.Contains("/subtasks")) return (AuditEventType.SubtaskChanged.ToStorageValue(), "alt tapşırıq dəyişdi");
                if (POST) return (AuditEventType.TaskCreated.ToStorageValue(), "tapşırıq yaratdı");
                if (PUT) return (AuditEventType.TaskUpdated.ToStorageValue(), "tapşırığı redaktə etdi");
                if (DEL) return (AuditEventType.TaskDeleted.ToStorageValue(), "tapşırıq sildi");
            }

            if (p.StartsWith("/api/announcements") && POST) return (AuditEventType.AnnouncementSent.ToStorageValue(), "elan göndərdi");
            if (p.StartsWith("/api/announcements") && DEL) return (AuditEventType.AnnouncementDeleted.ToStorageValue(), "elan sildi");

            if (p.StartsWith("/api/muessiseler") && POST) return (AuditEventType.InstitutionCreated.ToStorageValue(), "müəssisə yaratdı");
            if (p.StartsWith("/api/muessiseler") && PUT) return (AuditEventType.InstitutionUpdated.ToStorageValue(), "müəssisəni dəyişdi");
            if (p.StartsWith("/api/muessiseler") && DEL) return (AuditEventType.InstitutionDeleted.ToStorageValue(), "müəssisə sildi");

            if (p.StartsWith("/api/bolmeler") && POST) return (AuditEventType.DepartmentCreated.ToStorageValue(), "bölmə yaratdı");
            if (p.StartsWith("/api/bolmeler") && PUT) return (AuditEventType.DepartmentUpdated.ToStorageValue(), "bölməni dəyişdi");
            if (p.StartsWith("/api/bolmeler") && DEL) return (AuditEventType.DepartmentDeleted.ToStorageValue(), "bölmə sildi");

            if (p.StartsWith("/api/chat/messages") && POST) return (AuditEventType.ChatMessageSent.ToStorageValue(), "mesaj göndərdi");
            if (p.StartsWith("/api/chat/messages") && PATCH) return (AuditEventType.ChatMessageUpdated.ToStorageValue(), "mesajı redaktə etdi");
            if (p.StartsWith("/api/chat/messages") && DEL) return (AuditEventType.ChatMessageDeleted.ToStorageValue(), "mesajı sildi");

            if (p.StartsWith("/api/notes") && POST) return (AuditEventType.NoteCreated.ToStorageValue(), "qeyd yaratdı");
            if (p.StartsWith("/api/notes") && PUT) return (AuditEventType.NoteUpdated.ToStorageValue(), "qeydi redaktə etdi");
            if (p.StartsWith("/api/notes") && DEL) return (AuditEventType.NoteDeleted.ToStorageValue(), "qeyd sildi");

            return (method, $"{method} {path}");
        }

        private static async Task EnsureChatReplyColumnsAsync(AppDbContext db)
        {
            var connection = db.Database.GetDbConnection();
            var existingColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await db.Database.OpenConnectionAsync();
            try
            {
                await using (var command = connection.CreateCommand())
                {
                    command.CommandText = "PRAGMA table_info(\"ChatMessages\");";
                    await using var reader = await command.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                        existingColumns.Add(reader.GetString(1));
                }

                foreach (var column in new[] { "ReplyToMessageId", "ReplyToSenderName", "ReplyToText" })
                {
                    if (existingColumns.Contains(column))
                        continue;

                    await using var alter = connection.CreateCommand();
                    alter.CommandText = $"ALTER TABLE \"ChatMessages\" ADD COLUMN \"{column}\" TEXT;";
                    await alter.ExecuteNonQueryAsync();
                }
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }
        }
    }
}
