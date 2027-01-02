using DMS_BAPL_Api;
using DMS_BAPL_Api.Helpers;
using DMS_BAPL_Data.Configurations;
using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.Helpers;
using DMS_BAPL_Data.Middleware;
using DMS_BAPL_Data.Repositories.DeletedInvoicesRepo;
using DMS_BAPL_Data.Repositories.EbwInvoiceRepo;
using DMS_BAPL_Data.Repositories.JobCardRepo;
using DMS_BAPL_Data.Repositories.MenuRightsRepo;
using DMS_BAPL_Data.Repositories.PartDispatchRepo;
using DMS_BAPL_Data.Repositories.PartDispWarrantyRepo;
using DMS_BAPL_Data.Repositories.PartsAgingRepo;
using DMS_BAPL_Data.Repositories.PartsDispatchRepo;
using DMS_BAPL_Data.Services.ApplicationPermissions;
using DMS_BAPL_Data.Services.EbwInvoiceService;
using DMS_BAPL_Data.Services.MenuRightsService;
using DMS_BAPL_Data.Services.PartDispatchService;
using DMS_BAPL_Data.Services.PartDispWarrantyService;
using DMS_BAPL_Data.Services.PartsAgingService;
using DMS_BAPL_Data.Services.PartsDispatchService;
using DMS_BAPL_Data.Services.SupportTickets;
using DMS_BAPL_Utils.Helpers;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using QuestPDF.Infrastructure;
using System.Text;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddMemoryCache();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IDealerDataScope, HttpDealerDataScope>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAngularApp",
        policy =>
        {
            //policy.WithOrigins("http://localhost:4200", "https://bapldmssite-emfwfqb7dqe8hwa9.centralindia-01.azurewebsites.net")
            //       .AllowAnyHeader()
            //       .AllowAnyMethod();
            policy.AllowAnyOrigin()
                  .AllowAnyHeader()
                  .AllowAnyMethod();

        });
});


// Add services to the container.
// 25.12.2026 action rights checked on every API call (DMS_BAPL\Helpers\MenuRightsFilter.cs)
builder.Services.AddControllers(o => o.Filters.Add<DMS_BAPL_Api.Security.MenuRightsFilter>()).AddJsonOptions(options =>
{
    options.JsonSerializerOptions.Converters.Add(new TimeOnlyJsonConverter());
    options.JsonSerializerOptions.Converters.Add(new DateOnlyJsonConverter());
    options.JsonSerializerOptions.Converters.Add(new FlexibleDateTimeConverter());
});

builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = 268435456; // 256 MB
    options.ValueLengthLimit = int.MaxValue;
    options.MultipartHeadersLengthLimit = int.MaxValue;
});

builder.WebHost.ConfigureKestrel(serverOptions =>
{
    serverOptions.Limits.MaxRequestBodySize = 268435456; // 256 MB
    // 03.12.2026 BG employees mapped to hundreds of dealers send long dealer lists in report URLs
    serverOptions.Limits.MaxRequestLineSize = 65536;
    serverOptions.Limits.MaxRequestHeadersTotalSize = 65536;
    serverOptions.Limits.KeepAliveTimeout = TimeSpan.FromMinutes(5);
    serverOptions.Limits.RequestHeadersTimeout = TimeSpan.FromMinutes(2);
});
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(c =>
{
    // Use the full namespace-qualified name for schema IDs instead of the bare
    // class name. Without this, two different classes that share a short name
    // (e.g. two "DealerImportRowError" types in different namespaces) make
    // Swashbuckle throw a "Conflicting schemaIds" exception while building
    // swagger.json, which is what causes Swagger UI's "Failed to load API
    // definition" / 500 error.
    c.CustomSchemaIds(type => type.FullName);

    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "My API",
        Version = "v1"
    });

    // Add JWT Authorization Header
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT Authorization header using the Bearer scheme. Example: \"Bearer {token}\"",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT"
    });

    c.AddSecurityDefinition("ApiKey", new OpenApiSecurityScheme
    {
        Description = "API Key header. Example: 'abc123'",
        Name = "x-api-key",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        },
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "ApiKey" }
            },
            Array.Empty<string>()
        }
    });
});
QuestPDF.Settings.License = LicenseType.Community;
builder.Services.AddDbContext<BapldmsvadContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"), sql => sql.CommandTimeout(180)));

builder.Services.AddDbContext<BAPLdbIdentityContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// B2B Job Card (24.11.2026): JobCardScanner database - separate context, own connection string (password kept in
// user secrets / environment / deployment config, never in source). DefaultConnection above is unchanged.
builder.Services.AddDbContext<DMS_BAPL_Data.JobCardScanner.JobCardScannerDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("JobCardScannerDb")));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>()
    .AddEntityFrameworkStores<BAPLdbIdentityContext>()
    .AddDefaultTokenProviders();
builder.Services.AddScoped<ISupportTicketRepository, SupportTicketRepository>();
builder.Services.AddScoped<ISupportTicketService, SupportTicketService>();
builder.Services.AddScoped<IApplicationPermissionService, ApplicationPermissionService>();
builder.Services.AddScoped<IPartsDispatchRepo, PartsDispatchRepo>();
builder.Services.AddScoped<IPartsAgingRepo, PartsAgingRepo>();
builder.Services.AddScoped<IPartsAgingService, PartsAgingService>();
builder.Services.AddScoped<IPartsDispatchService, PartsDispatchService>();
builder.Services.AddScoped<IPartDispWarrantyRepo, PartDispWarrantyRepo>();
builder.Services.AddScoped<IDeletedInvoicesRepo, DeletedInvoicesRepo>();
builder.Services.AddScoped<IPartDispWarrantyService, PartDispWarrantyService>();
builder.Services.AddScoped<IPartDispatchRepo, PartDispatchRepo>();
builder.Services.AddScoped<IPartDispatchService, PartDispatchService>();
builder.Services.AddScoped<IEbwInvoiceRepo, EbwInvoiceRepo>();
builder.Services.AddScoped<IEbwInvoiceService, EbwInvoiceService>();
builder.Services.AddScoped<IMenuRightsRepo, MenuRightsRepo>();
builder.Services.AddScoped<IMenuRightsService, MenuRightsService>();
builder.Services.AddScoped<DMS_BAPL_Data.Services.MenuRightsService.IMenuPermissionResolver, DMS_BAPL_Data.Services.MenuRightsService.MenuPermissionResolver>();

var jwtSettings = builder.Configuration.GetSection("Jwt");
var key = Encoding.UTF8.GetBytes(jwtSettings["Key"] ?? "Your_Default_Very_Long_Secret_Key_Here");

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
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtSettings["Issuer"],
        ValidAudience = jwtSettings["Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(key)
    };

    // Diagnostics: log WHY a bearer token is rejected (expired, bad signature,
    // wrong issuer/audience...). Without this the request silently continues
    // as anonymous. Logs the reason only - never the token itself.
    options.Events = new JwtBearerEvents
    {
        OnAuthenticationFailed = ctx =>
        {
            var log = ctx.HttpContext.RequestServices
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger("JwtAuth");
            log.LogWarning("JWT rejected for {Path}: {Error} - {Message}",
                ctx.Request.Path, ctx.Exception.GetType().Name, ctx.Exception.Message);
            return Task.CompletedTask;
        }
    };
});

builder.Services.AddHttpClient("TsmApi", client =>
{
    client.BaseAddress = new Uri("https://bapldmsai-e6f0hzhmg4achue9.centralindia-01.azurewebsites.net/");
    client.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services.AddHttpClient("ErpApi", client =>
{
    client.BaseAddress = new Uri("https://bapldmsai-e6f0hzhmg4achue9.centralindia-01.azurewebsites.net/");
    client.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services.AddProjectServices();
builder.Services.AddHttpClient();

var app = builder.Build();

// Configure the HTTP request pipeline.
app.UseSwagger();
app.UseSwaggerUI();

app.UseHttpsRedirection();

app.UseCors("AllowAngularApp");

// 25.11.2026 job card photos (B2C + B2B) on this server's disk - same folder layout as JobCardScanner
// (wwwroot/uploads/jobcard-photos); file names are random GUIDs. Served before the auth middleware so <img> tags work.
var jobCardPhotoRoot = DMS_BAPL_Api.Helpers.JobCardPhotoStorage.Root(app.Environment.ContentRootPath);
Directory.CreateDirectory(jobCardPhotoRoot);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(jobCardPhotoRoot),
    RequestPath = DMS_BAPL_Api.Helpers.JobCardPhotoStorage.RequestPath,
    ServeUnknownFileTypes = false
});

app.UseMiddleware<AuthorizationMiddleware>();
app.UseMiddleware<ApiAuditMiddleware>();
app.UseMiddleware<ExceptionMiddleware>();


app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();