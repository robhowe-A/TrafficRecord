//--Copyright (c) 2025-2026 Robert A. Howell

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using TrafficRecord.Models;

namespace TrafficRecord.Data
{
    public class UserDataContext : DbContext
    {
        private const string TrafficRecordSchemaName = "TrafficRecord";
        private static string SiteName { get; set; } = TrafficRecordSchemaName;

        public static void ConfigureDatabaseThreadContext(string siteName)
        {
            if (string.IsNullOrWhiteSpace(siteName) || string.Equals(siteName, TrafficRecordSchemaName))
                throw new ArgumentException("Site name cannot be null or empty.");

            SiteName = siteName;

            try
            {
                Thread UserDataThread = new Thread(new ThreadStart(new Record(CreateRecordLogger()).AwaitRecordDatabase));

                //UserDataThread.SetApartmentState(ApartmentState.STA); //Confirmed, Linux with error.

                UserDataThread.Priority = ThreadPriority.Normal;
                UserDataThread.IsBackground = true;
                UserDataThread.Name = "DatabaseContext";

                UserDataThread.Start();
                Console.WriteLine($"IsPrivilegedProcess: {System.Environment.IsPrivilegedProcess}");
                Console.WriteLine($"ProcessId: {System.Environment.ProcessId}");
                Console.WriteLine($"Is64BitProcess: {Environment.Is64BitProcess}");
                Console.WriteLine($"New database thread started: {UserDataThread.Name} with ManagedThreadId {UserDataThread.ManagedThreadId}");

            }
            catch (Exception e)
            {
                Console.WriteLine($"DatabaseContext encountered an error: {e.Message}\n{e.StackTrace}");
            }


            ILogger<Record> CreateRecordLogger()
            {
                return LoggerFactory.Create(logger =>
                {
                    logger.AddConsole();
                    logger.SetMinimumLevel(LogLevel.Information);
                    logger.AddDebug();
                }).CreateLogger<Record>();
            }
        }


        public DbSet<Models.User_Agent> User_Agent { get; set; }
        public DbSet<Models.Anonymous_User> Anonymous_User { get; set; }
        public DbSet<Models.Accessed_By> Access_Record { get; set; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            optionsBuilder.ConfigureWarnings(warnings => {
                warnings.Log(
                    (RelationalEventId.ConnectionOpened, LogLevel.Information),
                    (RelationalEventId.ConnectionClosed, LogLevel.Information));
                warnings.Throw(RelationalEventId.MultipleCollectionIncludeWarning);
                })
            .LogTo(Console.WriteLine, LogLevel.Information, 
            DbContextLoggerOptions.DefaultWithLocalTime | DbContextLoggerOptions.SingleLine)
            .EnableDetailedErrors();


            //optionsBuilder.UseEnvironmentContext();
            //NO: RWBDotnetTypeScript.Extensions.ProjectExtensions.optionsBuilder.UseEnvironmentContext();
            //NO: optionsBuilder.UseMySQL(ProjectConfigurationBuilder.GetDebugConnectionString(nameof(ProjectEnvironment.DEBUG)));
            optionsBuilder.UseMySQL(GetEnvironmentVariables(nameof(ProjectEnvironment.DEBUG)));
        }

        private static string GetEnvironmentVariables(string environment)
        {
            IConfiguration iConfig;

            switch (environment)
            {
                case nameof(ProjectEnvironment.DEBUG):
                    iConfig = new ConfigurationBuilder().AddEnvironmentVariables().AddUserSecrets(System.Reflection.Assembly.GetExecutingAssembly()).Build();

                    break;
                case nameof(ProjectEnvironment.PRODUCTION):
                    iConfig = new ConfigurationBuilder().AddEnvironmentVariables().Build();

                    break;
                default:
                    throw new PlatformNotSupportedException();
            }

            return iConfig.GetConnectionString("AZURE_MYSQL_CONNECTIONSTRING")
                ??
                throw new NullReferenceException("A connection string is null or missing.");
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<User_Agent>(entity =>
            {
                entity.HasKey(e =>  new { e.AgentId, e.UserAgentFull });
                entity.Property(e => e.UserAgentFull).IsRequired();
                entity.Property(e => e.Browser);
                entity.Property(e => e.BrowserVersion);
            });

            modelBuilder.Entity<Anonymous_User>(entity =>
            {
                entity.HasKey(e => new { e.AnonymousUserId, e.IpAddrHash });
                entity.Property(e => e.IpAddrHash).IsRequired();
                entity.Property(e => e.CreatedDate).IsRequired();
                entity.Property(e => e.LastAccessed).IsRequired();
            });

            // Relationship to User_Agent
            modelBuilder.Entity<Accessed_By>()
                .HasKey(e => new { e.AnonymousUserId, e.UserAgentId });
            modelBuilder.Entity<Accessed_By>().Property(e => e.LastAccessed);
            modelBuilder.Entity<Accessed_By>().Property(e => e.AnonymousUserId);
            modelBuilder.Entity<Accessed_By>().Property(e => e.UserAgentId);
        }

        public enum ProjectEnvironment
        {
            DEBUG,
            PRODUCTION
        }
    }
}
