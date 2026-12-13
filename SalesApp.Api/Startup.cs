using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using SalesApp.Data;
using SalesApp.Repositories;
using SalesApp.Services;
using SalesApp.Authorization;
using SalesApp.Middleware;
using Microsoft.AspNetCore.Authorization;
using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Amazon;
using Amazon.DynamoDBv2;
using Amazon.SQS;
using Amazon.S3;
using SalesApp.ReportFilters.Repositories;
using SalesApp.ReportFilters.Services;
using SalesApp.ReportFilters.Settings;
using SalesApp.ReportViews.Repositories;
using SalesApp.ReportViews.Services;
using SalesApp.CareerPlan;

namespace SalesApp
{
    public class Startup
    {
        public IConfiguration Configuration { get; }

        public Startup(IConfiguration configuration)
        {
            Configuration = configuration;
        }

        public void ConfigureServices(IServiceCollection services)
        {
            services.AddHttpContextAccessor();
            services.AddHealthChecks();

            
            // Database (SQLite)
            services.AddDbContext<AppDbContext>(options =>
            {
                var connectionString = Configuration.GetConnectionString("DefaultConnection");
                if (Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == "E2E")
                {
                    connectionString = connectionString? .Replace("SalesApp.db", "SalesApp.E2E.db");
                }
                options.UseSqlite(connectionString, b => b.CommandTimeout(15));
            });

            // Data Protection (fix encryption warning)
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(Directory.GetCurrentDirectory(), "keys")))
                .SetApplicationName("SalesApp");

            // Services
            services.AddScoped<IJwtService, JwtService>();
            services.AddScoped<IUserRepository, UserRepository>();
            services.AddScoped<ITeamRepository, TeamRepository>();
            services.AddScoped<IClassificationLevelRepository, ClassificationLevelRepository>();
            services.AddScoped<IUserClassificationRepository, UserClassificationRepository>();
            services.AddScoped<IGroupRepository, GroupRepository>();
            services.AddScoped<IContractRepository, ContractRepository>();
            services.AddScoped<IRoleRepository, RoleRepository>();
            services.AddScoped<IPVRepository, PVRepository>();
            services.AddScoped<IUserHierarchyService, UserHierarchyService>();
            services.AddScoped<IUserScopeService, UserScopeService>();
            services.AddScoped<IMatriculaRepository, MatriculaRepository>();
            services.AddScoped<IStoreRepository, StoreRepository>();
            services.AddScoped<IPendingContractClaimRepository, PendingContractClaimRepository>();
            
            // Production-Grade RBAC
            services.AddSingleton<IRbacCache, RbacCache>();
            services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
            services.AddScoped<IAuthorizationHandler, PermissionHandler>();
            
            // Import repositories
            services.AddScoped<IImportTemplateRepository, ImportTemplateRepository>();
            services.AddScoped<IImportSessionRepository, ImportSessionRepository>();
            services.AddScoped<IImportColumnMappingRepository, ImportColumnMappingRepository>();
            
            // Import services
            services.AddScoped<IFileParserService, FileParserService>();
            services.AddScoped<IAutoMappingService, AutoMappingService>();
            services.AddScoped<IImportValidationService, ImportValidationService>();
            services.AddScoped<IImportExecutionService, ImportExecutionService>();
            services.AddScoped<IContractAggregationService, ContractAggregationService>();
            services.AddScoped<IUserMatriculaRepository, UserMatriculaRepository>();
            services.AddScoped<IContractMetadataRepository, ContractMetadataRepository>();
            services.AddScoped<IUserMetadataRepository, UserMetadataRepository>();
            services.AddScoped<IWizardService, WizardService>();
            services.AddScoped<IWizardHeaderValidator, WizardHeaderValidator>();
            services.AddScoped<IPendingClaimService, PendingClaimService>();
            services.AddScoped<IApprovalService, ApprovalService>();
            services.AddScoped<IRetentionFilterService, RetentionFilterService>();
            services.AddScoped<ISurveyRepository, SurveyRepository>();
            services.AddScoped<ISurveyService, SurveyService>();
            services.AddScoped<ILateChecklistService, LateChecklistService>();
            services.AddSingleton<ICustomerDataProtector, CustomerDataProtector>();

            // Monitoring & Notifications
            services.AddScoped<IMonitoringRepository, MonitoringRepository>();
            services.AddScoped<IMonitoringService, MonitoringService>();
            services.AddSingleton<INotificationService, LoggingNotificationService>();
            services.AddScoped<IContractStatusService, ContractStatusService>();
            
            // Export service (singleton — holds in-memory export jobs)
            services.AddSingleton<IExportService, ExportService>();
            
            // Message service for translations
            services.AddScoped<IMessageService, MessageService>();

            // Career Plan services
            services.AddSingleton<ICareerPlanConfigProvider, CareerPlanConfigProvider>();
            services.AddScoped<ICareerPlanService, CareerPlanService>();
            
            // Email services
            services.AddScoped<IEmailSender, SesEmailSender>();
            services.AddScoped<IEmailService, EmailService>();

            // Contract Status Aliases Mapping
            services.Configure<Models.Configuration.ContractStatusOptions>(Configuration.GetSection("ContractStatusMappings"));
            services.AddSingleton<IContractStatusMapper, ContractStatusMapper>();

            // Scraper Column Mappings
            services.Configure<Models.Configuration.ScrapeImportOptions>(Configuration.GetSection("ScrapeImportMappings"));

            // Admin Info Configuration
            services.Configure<Models.Configuration.AdminInfoOptions>(Configuration.GetSection("AdminInfo"));

            // Licensing Configuration
            services.Configure<Models.Configuration.LicensingOptions>(Configuration.GetSection("Licensing"));

            // AWS DynamoDB
            services.AddSingleton<IAmazonDynamoDB>(sp => {
                var config = sp.GetRequiredService<IConfiguration>();
                var region = RegionEndpoint.GetBySystemName(config["AWS:Region"] ?? "us-east-1");
                var accessKey = config["AWS:AccessKeyId"] ?? Environment.GetEnvironmentVariable("AWS_ACCESS_KEY_ID");
                var secretKey = config["AWS:SecretAccessKey"] ?? Environment.GetEnvironmentVariable("AWS_SECRET_ACCESS_KEY");
                if (!string.IsNullOrEmpty(accessKey) && !string.IsNullOrEmpty(secretKey))
                {
                    return new AmazonDynamoDBClient(accessKey, secretKey, region);
                }
                return new AmazonDynamoDBClient(new AmazonDynamoDBConfig { RegionEndpoint = region });
            });

            // AWS SQS
            services.AddSingleton<IAmazonSQS>(sp => {
                var config = sp.GetRequiredService<IConfiguration>();
                var region = RegionEndpoint.GetBySystemName(config["AWS:Region"] ?? "us-east-1");
                var accessKey = config["AWS:AccessKeyId"] ?? Environment.GetEnvironmentVariable("AWS_ACCESS_KEY_ID");
                var secretKey = config["AWS:SecretAccessKey"] ?? Environment.GetEnvironmentVariable("AWS_SECRET_ACCESS_KEY");
                if (!string.IsNullOrEmpty(accessKey) && !string.IsNullOrEmpty(secretKey))
                {
                    return new AmazonSQSClient(accessKey, secretKey, region);
                }
                return new AmazonSQSClient(new AmazonSQSConfig { RegionEndpoint = region });
            });

            // AWS S3
            services.AddSingleton<IAmazonS3>(sp => {
                var config = sp.GetRequiredService<IConfiguration>();
                var region = RegionEndpoint.GetBySystemName(config["AWS:Region"] ?? "us-east-1");
                var accessKey = config["AWS:AccessKeyId"] ?? Environment.GetEnvironmentVariable("AWS_ACCESS_KEY_ID");
                var secretKey = config["AWS:SecretAccessKey"] ?? Environment.GetEnvironmentVariable("AWS_SECRET_ACCESS_KEY");
                if (!string.IsNullOrEmpty(accessKey) && !string.IsNullOrEmpty(secretKey))
                {
                    return new AmazonS3Client(accessKey, secretKey, region);
                }
                return new AmazonS3Client(new AmazonS3Config { RegionEndpoint = region });
            });

            // DynamoDb typed settings
            services.Configure<DynamoDbSettings>(Configuration.GetSection("AWS"));

            // Report Filters feature
            services.AddScoped<IReportFilterRepository, DynamoDbReportFilterRepository>();
            services.AddScoped<IReportFilterService, ReportFilterService>();

            // Report Views feature
            services.AddScoped<IReportViewRepository, DynamoDbReportViewRepository>();
            services.AddScoped<IReportViewService, ReportViewService>();

            // Helpdesk (Private FAQ) feature
            services.AddScoped<SalesApp.Helpdesk.Repositories.IHelpdeskRepository, SalesApp.Helpdesk.Repositories.DynamoDbHelpdeskRepository>();
            services.AddScoped<SalesApp.Helpdesk.Repositories.IKnowledgeBaseRepository, SalesApp.Helpdesk.Repositories.DynamoDbKnowledgeBaseRepository>();
            services.AddHttpClient<SalesApp.Helpdesk.Services.IGeminiLlmService, SalesApp.Helpdesk.Services.GeminiLlmService>();
            services.AddScoped<SalesApp.Helpdesk.Services.IHelpdeskService, SalesApp.Helpdesk.Services.HelpdeskService>();

            // Career Plan snapshot and evaluation cache repositories (DynamoDB with in-memory fallback)
            services.AddSingleton<SalesApp.CareerPlan.Repositories.ICareerPlanSnapshotRepository, SalesApp.CareerPlan.Repositories.DynamoDbCareerPlanSnapshotRepository>();
            services.AddSingleton<SalesApp.CareerPlan.Repositories.ICareerPlanEvaluationCacheRepository, SalesApp.CareerPlan.Repositories.DynamoDbCareerPlanEvaluationCacheRepository>();
            services.AddSingleton<IFileHashCacheService, DynamoDbFileHashCacheService>();

            // Scraping and Error Services
            services.AddScoped<IScrapeDynamoLogService, ScrapeDynamoLogService>();
            services.AddScoped<IImportErrorService, ImportErrorService>();
            services.AddScoped<IScrapeImportService, ScrapeImportService>();
            services.AddScoped<IScrapeOrchestrator, ScrapeOrchestrator>();
            services.AddHostedService<SqsResultBackgroundConsumerService>();
            services.AddHostedService<ScrapeSchedulerService>();

            // Typed HttpClient for pbi-scraper
            services.AddHttpClient<PbiScraperClient>(client =>
            {
                client.BaseAddress = new Uri(Configuration["PbiScraper:BaseUrl"] ?? "http://pbi-scraper:3001");
                client.Timeout = TimeSpan.FromMinutes(5);
            });

            
            // CORS
            services.AddCors(options =>
            {
                options.AddPolicy("AllowAll", builder =>
                {
                    builder.AllowAnyOrigin()
                           .AllowAnyMethod()
                           .AllowAnyHeader()
                           .WithExposedHeaders("WWW-Authenticate"); // Expose authentication error header
                });
            });
            
            // Controllers with security configurations
            services.AddControllers(options =>
            {
                // Suppress automatic 400 responses to allow custom error handling
                options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = false;
            })
            .AddJsonOptions(options =>
            {
                // Security: Reject unknown JSON properties to prevent mass assignment/property pollution
                options.JsonSerializerOptions.UnmappedMemberHandling = 
                    System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow;
            });

            // JWT Authentication
            var jwtKey = Configuration["Jwt:Key"] ?? throw new InvalidOperationException("JWT Key not configured");
            var key = Encoding.ASCII.GetBytes(jwtKey);

            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.RequireHttpsMetadata = false;
                options.SaveToken = true;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(key),
                    ValidateIssuer = false,
                    ValidateAudience = false,
                    ClockSkew = TimeSpan.Zero,
                };

                // Support token in query string for file downloads
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var accessToken = context.Request.Query["token"];
                        var path = context.HttpContext.Request.Path;
                        if (!string.IsNullOrEmpty(accessToken) &&
                            (path.StartsWithSegments("/api/contracts/export") ||
                             path.StartsWithSegments("/api/users/me/contracts/export") ||
                             path.StartsWithSegments("/api/report-filters/export")))
                        {
                            context.Token = accessToken;
                        }
                        return Task.CompletedTask;
                    }
                };
            });

            
            services.AddAuthorization();

            // Swagger
            services.AddEndpointsApiExplorer();
            services.AddSwaggerGen(c =>
            {
                c.SwaggerDoc("v1", new() { Title = "SalesApp API", Version = "v1" });
                
                // Bearer Token authentication
                c.AddSecurityDefinition("Bearer", new()
                {
                    Name = "Authorization",
                    Type = SecuritySchemeType.Http,
                    Scheme = "Bearer",
                    BearerFormat = "JWT",
                    In = ParameterLocation.Header,
                    Description = "Enter JWT Bearer token"
                });
                
                c.AddSecurityRequirement(new()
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
                
                // Support for file uploads - must come before OperationFilter
                c.MapType<IFormFile>(() => new OpenApiSchema
                {
                    Type = "string",
                    Format = "binary"
                });
                
                // Custom operation filter for file uploads
                c.OperationFilter<FileUploadOperationFilter>();
            });
        }

        public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
        {
            if (env.IsDevelopment())
            {
                app.UseDeveloperExceptionPage();
                app.UseSwagger();
                app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "SalesApp API v1"));
            }
            // Removed app.UseHttpsRedirection() as it's handled by Nginx proxy

            app.UseRouting();
            
            // Apply SQLite Performance PRAGMAs
            using (var scope = app.ApplicationServices.CreateScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                try
                {
                    var dbConnection = dbContext.Database.GetDbConnection();
                    dbConnection.Open();
                    using (var command = dbConnection.CreateCommand())
                    {
                        command.CommandText = "PRAGMA journal_mode=WAL; PRAGMA cache_size=-100000; PRAGMA busy_timeout=10000;";
                        command.ExecuteNonQuery();
                    }
                }
                catch (Exception ex)
                {
                    // Log error but don't crash startup at this point
                    Console.WriteLine($"[Startup] Failed to apply SQLite PRAGMAs: {ex.Message}");
                }
            }
            
            app.UseCors("AllowAll");

            app.UseAuthentication();
            app.UseAuthorization();
            app.UseUserAccessTracking();

            app.UseEndpoints(endpoints =>
            {
                endpoints.MapControllers();
                endpoints.MapHealthChecks("/health");
            });
        }
    }
}
