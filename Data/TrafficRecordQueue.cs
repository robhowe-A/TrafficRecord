//--Copyright (c) 2026 Robert A. Howell

using System.Data;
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
                var anonymousUserRecord = (Anonymous_User)anonymousUser.Entity;

                // use the new or updated context values to add as an 'Accessed_By' record
                _ = await AddOrUpdateAccessedBy(endpoint, context, userAgentRecord, anonymousUserRecord);

                await context.SaveChangesAsync();
                //await context.DisposeAsync(); // needed to adjust azure's active connection count
            }

            return true;
        }

        private async Task<EntityEntry> AddOrUpdateAccessedBy(string endpoint, UserDataContext context, User_Agent userAgent, Anonymous_User anonymousUser)
        {
            EntityEntry accessedByEntity;
            DateTime timeStamp = DateTime.Now;

            if(anonymousUser.AnonymousUserId == 0)
                _logger.LogInformation($"INFO: AnonymousUserId with 0 details: AnonymousUserId:{anonymousUser.AnonymousUserId} AgentId:{userAgent.AgentId}. endpoint:{endpoint}. context: {context.ContextId}");

            Accessed_By? findaccessedBy = await context.Access_Record.FindAsync(anonymousUser.AnonymousUserId, userAgent.AgentId);
            if (findaccessedBy == null)
            {
                _logger.LogInformation($"INFO: This object does not exist in the database. Adding... ");

                findaccessedBy = new Accessed_By
                {
                    LastAccessed = timeStamp,
                    AnonymousUserId = anonymousUser.AnonymousUserId,
                    UserAgentId = userAgent.AgentId,
                    Site = SiteName,
                    URI = endpoint
                };
                accessedByEntity = context.Access_Record.Add(findaccessedBy);
                _logger.LogInformation($"INFO: Object created new. AnonymousUserId:{findaccessedBy.AnonymousUserId}, UserAgentId:{userAgent.AgentId}. DateTime: {DateTime.Now.ToShortDateString()}_{DateTime.Now.ToShortTimeString()}.");
            }
            else
            {
                accessedByEntity = context.Access_Record.Attach(findaccessedBy);
                _logger.LogInformation($"INFO: Object found: AnonymousUserId:{findaccessedBy.AnonymousUserId}, UserAgentId:{userAgent.AgentId}.");

                findaccessedBy.LastAccessed = timeStamp; //updates the time
                findaccessedBy.URI = endpoint; //updates the uri as the most recent

                if (findaccessedBy.LastAccessed is null)
                    findaccessedBy.LastAccessed = DateTime.Today;
                if (findaccessedBy.Site is null)
                    findaccessedBy.Site = @"www.randomwebbits.com";
                if (findaccessedBy.URI is null)
                    findaccessedBy.URI = @"null";
            }

            return accessedByEntity;
        }

        private async Task<EntityEntry> AddOrUpdateAnonymousUser(string ipAddrHsh, UserDataContext context, User_Agent userAgent)
        {
            EntityEntry anonymousUserEntity;
            Anonymous_User? anonymousUser = FindAnonymousUserByIpAddressHash(ipAddrHsh, ref context); if (anonymousUser == null)
            {
                _logger.LogInformation($"INFO: This anonymous ip does not exist in the database. Adding ");

                anonymousUser = new Anonymous_User
                {
                    UserAgentId = userAgent.AgentId, //primer id only
                    IpAddrHash = ipAddrHsh,
                    CreatedDate = DateTime.Now
                };

                anonymousUserEntity = context.Anonymous_User.Add(anonymousUser);
                _logger.LogInformation($"INFO: Anonymous user created new. AnonymousUserId: {anonymousUser.AnonymousUserId}, AgentId: {userAgent.AgentId}. DateTime: {DateTime.Now.ToShortDateString()}_{DateTime.Now.ToShortTimeString()}.");

                await context.SaveChangesAsync();
                anonymousUser = FindAnonymousUserByIpAddressHash(ipAddrHsh, ref context);
                _logger.LogInformation($"INFO: Anonymous user found after the entry saved. AnonymousUserId: {anonymousUser.AnonymousUserId}, AgentId: {userAgent.AgentId}. DateTime: {DateTime.Now.ToShortDateString()}_{DateTime.Now.ToShortTimeString()}.");
                anonymousUserEntity = AttachAnonymousUser(ref context, anonymousUser);
                _logger.LogInformation($"INFO: Anonymous user found after the entry saved. AnonymousUserId: {anonymousUserEntity.CurrentValues.TryGetValue("AnonymousUserId", out int anonymousUserId)}, AgentId: {userAgent.AgentId}. DateTime: {DateTime.Now.ToShortDateString()}_{DateTime.Now.ToShortTimeString()}.");
            }
            else
            {
                anonymousUserEntity = AttachAnonymousUser(ref context, anonymousUser);
                _logger.LogInformation($"INFO: Anonymous user found: AnonymousUserId: {anonymousUser.AnonymousUserId}, AgentId: {userAgent.AgentId}");

                anonymousUser.LastAccessed = DateTime.Now;

                if (anonymousUser.CreatedDate is null)
                    anonymousUser.CreatedDate = DateTime.Today;
            }

            return anonymousUserEntity;

            static Anonymous_User? FindAnonymousUserByIpAddressHash(string ipAddrHsh, ref UserDataContext context)
            {
                return context.Anonymous_User.FirstOrDefault(e => e.IpAddrHash == ipAddrHsh);
            }

            static EntityEntry AttachAnonymousUser(ref UserDataContext context, Anonymous_User anonymousUser)
            {
                return context.Anonymous_User.Attach(anonymousUser);
            }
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

                _logger.LogInformation($"INFO: User agent created. AgentId: {userAgent.AgentId}. DateTime: {DateTime.Now.ToShortDateString()}_{DateTime.Now.ToShortTimeString()}.");

                await context.SaveChangesAsync();
            }
            else
            {
                userAgentEntity = context.User_Agent.Attach(userAgent);
                _logger.LogInformation($"INFO: User agent found. AgentId: {userAgent.AgentId}");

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

        [Obsolete("Refactor and use 'QueuePageRequest()' per commit ee99568...'")]
        public bool RecordContextIpHash(string v1, string ipAddrHsh, string v2)
        {
            throw new MissingMethodException("Refactor and use 'QueuePageRequest()'");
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
