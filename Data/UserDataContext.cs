//--Copyright (c) 2025-2026 Robert A. Howell

using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TrafficRecord.Models;

namespace TrafficRecord.Data
{
    public class UserDataContext : DbContext
    {
        public UserDataContext()
        {
        }

        public UserDataContext(DbContextOptions<UserDataContext> options)
                : base(options)
        {
        }

        private enum ProjectEnvironment
        {
            Debug,
            Production
        }

        private const string TrafficRecordSchemaName = "TrafficRecord";
        public static string SiteName { get; set; } = TrafficRecordSchemaName;


        public DbSet<User_Agent> User_Agent { get; set; }
        public DbSet<Anonymous_User> Anonymous_User { get; set; }
        public DbSet<Access_Record> Access_Record { get; set; }
        public DbSet<Access_Record_Transaction> Access_Record_Transaction { get; set; }

        public static void StartDatabaseRecordingThread(string siteName)
        {
            if (string.IsNullOrWhiteSpace(siteName) || string.Equals(siteName, TrafficRecordSchemaName))
                throw new ArgumentException("Site name cannot be null or empty.");

            SiteName = siteName;

            try
            {
                Thread userDataThread = new Thread(new ThreadStart(RunDatabaseThread));

                userDataThread.Priority = ThreadPriority.Normal;
                userDataThread.IsBackground = true;
                userDataThread.Name = "DatabaseContext";
                userDataThread.Start();

                Console.WriteLine($"IsPrivilegedProcess: {Environment.IsPrivilegedProcess}");
                Console.WriteLine($"ProcessId: {Environment.ProcessId}");
                Console.WriteLine($"Is64BitProcess: {Environment.Is64BitProcess}");
                Console.WriteLine($"New database thread started: {userDataThread.Name} with ManagedThreadId {userDataThread.ManagedThreadId}");

                void RunDatabaseThread()
                {
                    using var serviceProvider = BuildDatabaseServices();

                    IDbContextFactory<UserDataContext> contextFactory =
                        serviceProvider.GetRequiredService<IDbContextFactory<UserDataContext>>();

                    var trafficRecordQueue = new TrafficRecordQueue(CreateRecordLogger(), contextFactory);
                    trafficRecordQueue.RunRecordQueueLoop();
                }
            }
            catch (Exception e)
            {
                Console.WriteLine($"DatabaseContext encountered an error: {e.Message}\n{e.StackTrace}");
            }

            ILogger<TrafficRecordQueue> CreateRecordLogger()
            {
                return LoggerFactory.Create(logger =>
                {
                    logger.AddConsole();
                    logger.SetMinimumLevel(LogLevel.Information);
                    logger.AddDebug();
                }).CreateLogger<TrafficRecordQueue>();
            }

            static ServiceProvider BuildDatabaseServices()
            {
                var services = new ServiceCollection();

                services.AddPooledDbContextFactory<UserDataContext>(
                    ConfigureOptions,
                    poolSize: 16);

                return services.BuildServiceProvider();
            }
        }


        private static void ConfigureOptions(DbContextOptionsBuilder optionsBuilder)
        {
            Console.WriteLine("{0} environment chosen.", nameof(ProjectEnvironment.Debug));
            optionsBuilder
                   .ConfigureWarnings(warnings =>
                                      {
                                          warnings.Log(
                                                       (RelationalEventId.ConnectionOpened, LogLevel.Information),
                                                       (RelationalEventId.ConnectionClosed, LogLevel.Information));
                                          warnings.Throw(RelationalEventId.MultipleCollectionIncludeWarning);
                                      })
                   .LogTo(Console.WriteLine, LogLevel.Information,
                          DbContextLoggerOptions.DefaultWithLocalTime | DbContextLoggerOptions.SingleLine)
                   .EnableDetailedErrors()
#if RELEASE
                   .UseMySQL(GetEnvironmentVariables(nameof(ProjectEnvironment.Production)));
#else
                   .UseMySQL(GetEnvironmentVariables(nameof(ProjectEnvironment.Debug)));
#endif
        }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            if (!optionsBuilder.IsConfigured)
            {
                ConfigureOptions(optionsBuilder);
            }
        }

        private static string GetEnvironmentVariables(string environment)
        {
            IConfiguration iConfig;

            switch (environment)
            {
                case nameof(ProjectEnvironment.Debug):
                    iConfig = new ConfigurationBuilder().AddEnvironmentVariables().AddUserSecrets(System.Reflection.Assembly.GetExecutingAssembly()).Build();
                    Console.WriteLine("Debug environment variables loaded.");
                    break;
                case nameof(ProjectEnvironment.Production):
                    iConfig = new ConfigurationBuilder().AddEnvironmentVariables().Build();
                    Console.WriteLine("Production environment variable configuration initialized.");
                    break;
                default:
                    throw new PlatformNotSupportedException();
            }

            string? connectionString = iConfig.GetConnectionString("AZURE_MYSQL_CONNECTIONSTRING");
            if (string.IsNullOrWhiteSpace(connectionString))
                connectionString = iConfig["AZURE_MYSQL_CONNECTIONSTRING"];

            return !string.IsNullOrWhiteSpace(connectionString)
                ? connectionString
                : throw new InvalidOperationException("The traffic recording connection string is missing. Set ConnectionStrings__AZURE_MYSQL_CONNECTIONSTRING or AZURE_MYSQL_CONNECTIONSTRING in the application process environment.");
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
            modelBuilder.Entity<Access_Record>()
                .HasKey(e => new { e.AnonymousUserId, e.UserAgentId });
            modelBuilder.Entity<Access_Record>().Property(e => e.LastAccessed);
            modelBuilder.Entity<Access_Record>().Property(e => e.AnonymousUserId);
            modelBuilder.Entity<Access_Record>().Property(e => e.UserAgentId);

            modelBuilder.Entity<Access_Record_Transaction>()
                .HasKey(e => new { e.TransactionId });
        }

        [Obsolete("Refactor and use 'StartDatabaseRecordingThread()' per commit ee99568...'")]
        public static void ConfigureDatabaseThreadContext(string v)
        {
            throw new MissingMethodException("Refactor and use 'StartDatabaseRecordingThread()'");
        }
    }
}
