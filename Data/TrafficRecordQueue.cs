//--Copyright (c) 2026 Robert A. Howell

using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;
using TrafficRecord.Models;

namespace TrafficRecord.Data
{
    public class TrafficRecordQueue
    {
        private static System.Collections.Concurrent.ConcurrentQueue<IpUserAgent> _additionsQueue = new();

        private static volatile bool _running = true;

        private readonly ILogger<TrafficRecordQueue> _logger;

        public TrafficRecordQueue(ILogger<TrafficRecordQueue> logger)
        {
            _logger = logger;
        }

        private string SiteName { get; set; } = "www.randomwebbits.com";

        public bool QueuePageRequest(string endpoint, string ipAddressHash, string browsersUserAgent)
        {
            IpUserAgent agent = new()
            {
                IpAddressHash = ipAddressHash,
                BrowsersUserAgent = browsersUserAgent,
                Endpoint = endpoint
            };

            _additionsQueue.Enqueue(agent);
            return true;
        }

        private void DrainRecordQueue()
        {
            IpUserAgent? record;
            while (_additionsQueue.TryDequeue(result: out record))
                if (record is not null)
                    PersistQueuedRecord(record).GetAwaiter();
        }

        private async Task<bool> PersistQueuedRecord(IpUserAgent addition)
        {
            string ipAddrHsh = addition.IpAddressHash;
            string browsersUserAgent = addition.BrowsersUserAgent;
            string endpoint = addition.Endpoint;

            using (var context = new UserDataContext())
            {
                EntityEntry userAgent;
                EntityEntry anonymousUser;

                if (!CanConnectToDatabase(ipAddrHsh, context)) return false;

                userAgent = await AddOrUpdateUserAgent(browsersUserAgent, context);
                var userAgentRecord = (User_Agent)userAgent.Entity;

                anonymousUser = await AddOrUpdateAnonymousUser(ipAddrHsh, context, userAgentRecord);

                // use the new or updated context values to add as an 'Accessed_By' record
                var anonymousUserRecord = (Anonymous_User)anonymousUser.Entity;
                var findaccessedBy = context.Access_Record.FindAsync(anonymousUserRecord.AnonymousUserId, userAgentRecord.AgentId);
                var accessedByRecord = findaccessedBy.Result;

                _ = AddOrUpdateAccessedBy(endpoint, context, userAgentRecord, anonymousUserRecord, accessedByRecord);

                await context.SaveChangesAsync();
                await context.DisposeAsync(); // needed to adjust azure's active connection count
            }

            return true;
        }

        private EntityEntry AddOrUpdateAccessedBy(string endpoint, UserDataContext context, User_Agent userAgent, Anonymous_User anonymousUser, Accessed_By? accessedBy)
        {
            EntityEntry accessedByEntity;

            if (accessedBy == null)
            {
                _logger.LogInformation($"INFO: This object does not exist in the database. Adding ");

                accessedBy = new Accessed_By
                {
                    LastAccessed = DateTime.Now,
                    AnonymousUserId = anonymousUser.AnonymousUserId,
                    UserAgentId = userAgent.AgentId,
                    Site = SiteName,
                    URI = endpoint
                };
                accessedByEntity = context.Access_Record.Add(accessedBy);
                _logger.LogInformation($"INFO: Object created new. DateTime: {DateTime.Now.ToShortDateString()}_{DateTime.Now.ToShortTimeString()}.");
            }
            else
            {
                accessedByEntity = context.Access_Record.Attach(accessedBy);
                _logger.LogInformation($"INFO: Object found with ID: {accessedBy.AnonymousUserId} and tracking added.");

                accessedBy.LastAccessed = DateTime.Now; //updates the time
                accessedBy.URI = endpoint; //updates the uri as the most recent

                if (accessedBy.LastAccessed is null)
                    accessedBy.LastAccessed = DateTime.Today;
                if (accessedBy.Site is null)
                    accessedBy.Site = @"www.randomwebbits.com";
                if (accessedBy.URI is null)
                    accessedBy.URI = @"null";
            }

            return accessedByEntity;
        }

        private async Task<EntityEntry> AddOrUpdateAnonymousUser(string ipAddrHsh, UserDataContext context, User_Agent userAgent)
        {
            EntityEntry anonymousUserEntity;

            Anonymous_User? anonymousUser = context.Anonymous_User.FirstOrDefault(e => e.IpAddrHash == ipAddrHsh);
            if (anonymousUser == null)
            {
                _logger.LogInformation($"INFO: This anonymous ip does not exist in the database. Adding ");

                anonymousUser = new Anonymous_User
                {
                    UserAgentId = userAgent.AgentId,
                    IpAddrHash = ipAddrHsh,
                    CreatedDate = DateTime.Now
                };

                anonymousUserEntity = context.Anonymous_User.Add(anonymousUser);
                _logger.LogInformation($"INFO: Anonymous user created new. DateTime: {DateTime.Now.ToShortDateString()}_{DateTime.Now.ToShortTimeString()}.");

                await context.SaveChangesAsync();
            }
            else
            {
                anonymousUserEntity = context.Anonymous_User.Attach(anonymousUser);
                _logger.LogInformation($"INFO: Anonymous user found with ID: {anonymousUser.AnonymousUserId} and tracking added.");

                anonymousUser.LastAccessed = DateTime.Now;

                if (anonymousUser.CreatedDate is null)
                    anonymousUser.CreatedDate = DateTime.Today;
            }

            return anonymousUserEntity;
        }

        private async Task<EntityEntry> AddOrUpdateUserAgent(string browsersUserAgent, UserDataContext context)
        {
            EntityEntry userAgentEntity;

            User_Agent? userAgent = context.User_Agent.FirstOrDefault(e => e.UserAgentFull == browsersUserAgent);
            if (userAgent == null)
            {
                _logger.LogInformation($"INFO: This user agent does not exist in the database. Adding '{browsersUserAgent}' ");

                userAgent = new User_Agent
                {
                    UserAgentFull = browsersUserAgent,
                    CreatedDate = DateTime.Now,
                    Browser = string.Empty,
                    BrowserVersion = string.Empty
                };

                userAgentEntity = context.User_Agent.Add(userAgent);

                _logger.LogInformation($"INFO: User agent created with ID: {userAgent.AgentId}. DateTime: {DateTime.Now.ToShortDateString()}_{DateTime.Now.ToShortTimeString()}.");

                await context.SaveChangesAsync();
            }
            else
            {
                userAgentEntity = context.User_Agent.Attach(userAgent);
                _logger.LogInformation($"INFO: User agent found with ID: {userAgent.AgentId} and tracking added.");

                if (userAgent.Count is null)
                    userAgent.Count = 1;
                else
                    userAgent.Count++;
            }

            return userAgentEntity;
        }

        private bool CanConnectToDatabase(string ipAddrHsh, UserDataContext context)
        {
            if (!context.Database.CanConnect())
            {
                _logger.LogError($"ERROR: {ipAddrHsh} cannot be recorded due to failed database connection.");
                return false;
            }
            else
            {
                _logger.LogInformation($"INFO: Proceeding to log to DataCollect database. DateTime: {DateTime.Now.ToShortDateString()}_{DateTime.Now.ToShortTimeString()}.");
            }

            return true;
        }

        public static void SignalApplicationStopping()
        {
            _running = false;
        }

        public void RunRecordQueueLoop()
        {

            while (_running)
            {
                DrainRecordQueue();
                Thread.Sleep(40);
            }

            _logger.LogCritical("Database thread closing;");
        }

        public bool RecordContextIpHash(string v1, string ipAddrHsh, string v2)
        {
            throw new NotImplementedException();
        }

        record IpUserAgent
        {
            public string IpAddressHash { get; init; } = string.Empty;
            public string BrowsersUserAgent { get; init; } = string.Empty;
            public DateTime Time { get; init; }
            public string Endpoint { get; init; } = string.Empty;
            public string SiteDomain { get; init; } = string.Empty;
        }
    };
}
