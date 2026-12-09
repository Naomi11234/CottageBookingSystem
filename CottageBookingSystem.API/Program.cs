using CottageBookingSystem.API;
using CottageBookingSystem.API.Middleware;
using CottageBookingSystem.Core.Entities;
using CottageBookingSystem.Core.Repositories;
using CottageBookingSystem.Core.Security;
using CottageBookingSystem.Data;
using CottageBookingSystem.Data.PostgreSql;
using CottageBookingSystem.Data.Repositories;
using CottageBookingSystem.Service;
using CottageBookingSystem.Service.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using System.Text;
var builder = WebApplication.CreateBuilder(args);

// äâãøú çéáåø ìîñã äðúåðéí (SQL Server LocalDB)
// áçéøú ñåâ îñã äðúåðéí ìôé ääâãøåú
var databaseProvider = builder.Configuration["DatabaseProvider"];

if (databaseProvider == "PostgreSql")
{
    builder.Services.AddDbContext<PostgresDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("PostgresConnection"),
        npgsql => npgsql.MigrationsHistoryTable(
            "__EFMigrationsHistory_PostgreSql")));
    builder.Services.AddScoped<AppDbContext>(services =>
        services.GetRequiredService<PostgresDbContext>());
}
else
{
    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseSqlServer(
            builder.Configuration.GetConnectionString("DefaultConnection")));
}
// äâãøú CORS ìàôùø ú÷ùåøú çì÷ä òí öã äì÷åç (Frontend)
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

// èòéðú äâãøåú JWT
var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtSettings = new JwtSettings(
    jwtSection["Issuer"] ?? string.Empty,
    jwtSection["Audience"] ?? string.Empty,
    jwtSection["SigningKey"] ?? string.Empty
);
builder.Services.AddSingleton(jwtSettings);

// äâãøú àéîåú JWT
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        RoleClaimType = "Role",
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtSettings.Issuer,
        ValidAudience = jwtSettings.Audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.SigningKey))
    };
});

// øéùåí ùéøåúéí åÎRepositories áÎDI (Dependency Injection)
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<ICottageRepository, CottageRepository>();
builder.Services.AddScoped<IBookingRepository, BookingRepository>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<ICottageService, CottageService>();
builder.Services.AddScoped<IBookingService, BookingService>();
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

builder.Services.AddControllers();

// äâãøú Swagger åúîéëä áèå÷ðéí ùì JWT áîîù÷ äúéòåã
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "CottageBookingSystem.API", Version = "v1" });

    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "äëðñ èå÷ï JWT òí äøååç ìôðéå áöåøä äáàä: Bearer {token}",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});
builder.Services.AddAutoMapper(cfg => { }, AppDomain.CurrentDomain.GetAssemblies());
var app = builder.Build();

// Add the new optional catalog fields without dropping or recreating existing data.
using (var schemaScope = app.Services.CreateScope())
{
    var database = schemaScope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (databaseProvider == "PostgreSql")
    {
        // Opt in for databases managed by EF, including a new empty database.
        if (app.Configuration.GetValue<bool>("ApplyPostgresMigrations"))
        {
            await database.Database.MigrateAsync();
        }

        await database.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "Cottages" ADD COLUMN IF NOT EXISTS "Region" character varying(20) NOT NULL DEFAULT 'Center';
            ALTER TABLE "Cottages" ADD COLUMN IF NOT EXISTS "ImageUrl" character varying(1000);
            UPDATE "Cottages" SET "Region" = 'North'
              WHERE "Location" ILIKE '%Galilee%' OR "Location" ILIKE '%Golan%' OR "Location" ILIKE '%Carmel%' OR "Location" ILIKE '%North%' OR "Location" ILIKE '%צפון%';
            UPDATE "Cottages" SET "Region" = 'South'
              WHERE "Location" ILIKE '%Negev%' OR "Location" ILIKE '%Eilat%' OR "Location" ILIKE '%Arava%' OR "Location" ILIKE '%South%' OR "Location" ILIKE '%דרום%';
            """);
    }
    else
    {
        await database.Database.ExecuteSqlRawAsync("""
            IF COL_LENGTH('Cottages', 'Region') IS NULL
                ALTER TABLE [Cottages] ADD [Region] nvarchar(20) NOT NULL CONSTRAINT [DF_Cottages_Region] DEFAULT 'Center';
            IF COL_LENGTH('Cottages', 'ImageUrl') IS NULL
                ALTER TABLE [Cottages] ADD [ImageUrl] nvarchar(1000) NULL;
            UPDATE [Cottages] SET [Region] = 'North'
              WHERE [Location] LIKE '%Galilee%' OR [Location] LIKE '%Golan%' OR [Location] LIKE '%Carmel%' OR [Location] LIKE '%North%' OR [Location] LIKE N'%צפון%';
            UPDATE [Cottages] SET [Region] = 'South'
              WHERE [Location] LIKE '%Negev%' OR [Location] LIKE '%Eilat%' OR [Location] LIKE '%Arava%' OR [Location] LIKE '%South%' OR [Location] LIKE N'%דרום%';
            """);
    }
}


// äâãøú äÎMiddleware
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseMiddleware<BookingConflictExceptionMiddleware>();
app.UseHttpsRedirection();

// äôòìú îãéðéåú äÎCORS
app.UseCors("AllowAll");

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

Console.WriteLine("STARTUP: AdminSeeder starting");
await AdminSeeder.SeedAsync(app.Services, app.Configuration);
Console.WriteLine("STARTUP: AdminSeeder completed");

Console.WriteLine("STARTUP: DemoDataSeeder starting");
await DemoDataSeeder.SeedAsync(app.Services, app.Configuration);
Console.WriteLine("STARTUP: DemoDataSeeder completed");

Console.WriteLine("STARTUP: Starting HTTP server");
app.Run();