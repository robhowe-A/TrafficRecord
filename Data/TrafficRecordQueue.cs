//--Copyright (c) 2026 Robert A. Howell

using System.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;
using TrafficRecord.Models;

namespace TrafficRecord.Data
{
    public class TrafficRecordQueue
    {
        private static System.Collections.Concurrent.ConcurrentQueue<UserContextValues> _additionsQueue = new();

        private static volatile bool _running = true;

        private readonly ILogger _logger;

        public TrafficRecordQueue(ILogger logger)
        {
            _logger = logger;
        }

        public TrafficRecordQueue(ILogger<TrafficRecordQueue> logger)
        {
            _logger = logger;
        }

        private string SiteName { get; set; } = "www.randomwebbits.com";

        public static bool QueuePageRequest(HttpContext context, string ipAddressHash, string browsersUserAgent)
        {
            UserContextValues items = new()
            {
                IpAddressHash = ipAddressHash,
                BrowsersUserAgent = browsersUserAgent,
                Endpoint = context.Request.PathBase.HasValue ? context.Request.PathBase.Value : context.Request.Path.Value,
                UriQuery = context.Request.QueryString.HasValue ? context.Request.QueryString.Value : "",
                ConnectionId = context.Connection.Id,
                SiteDomain = context.Request.Host.Host,
            };

            _additionsQueue.Enqueue(items);
            return true;
        }

        private void DrainRecordQueue()
        {
            UserContextValues? record;
            while (_additionsQueue.TryDequeue(result: out record))
                if (record is not null)
                    PersistQueuedRecord(record).GetAwaiter();
        }

        internal record ContextRequestRecord
        {
            public string PathBase { get; set; }
            public string QueryString { get; set; }
            public string ConnectionId { get; set; }
        }

        private async Task<bool> PersistQueuedRecord(UserContextValues addition)
        {
            string ipAddrHsh = addition.IpAddressHash;
            string browsersUserAgent = addition.BrowsersUserAgent;
            ContextRequestRecord contextRequestRecord = new ContextRequestRecord
                                                        {
                                                                PathBase = addition.Endpoint,
                                                                QueryString = addition.UriQuery,
                                                                ConnectionId = addition.ConnectionId
                                                        };

            using (var context = new UserDataContext())
            {
                EntityEntry userAgent;
                EntityEntry anonymousUser;
                SiteName = UserDataContext.SiteName;

                if (!CanConnectToDatabase(ipAddrHsh, context)) return false;

                userAgent = await AddOrUpdateUserAgent(browsersUserAgent, context);
                var userAgentRecord = (User_Agent)userAgent.Entity;

                anonymousUser = await AddOrUpdateAnonymousUser(ipAddrHsh, context, userAgentRecord);
                var anonymousUserRecord = (Anonymous_User)anonymousUser.Entity;

                _ = await AddOrUpdateAccessRecord(contextRequestRecord, context, userAgentRecord, anonymousUserRecord);

                await context.SaveChangesAsync();
                //await context.DisposeAsync(); // TODO: needed? to adjust azure's active connection count
            }

            return true;
        }

        private async Task<EntityEntry> AddOrUpdateAccessRecord(ContextRequestRecord contextRequestRecord, UserDataContext context, User_Agent userAgent, Anonymous_User anonymousUser)
        {
            EntityEntry accessRecordEntity;
            DateTime timeStamp = DateTime.Now;

            if(anonymousUser.AnonymousUserId == 0)
                _logger.LogInformation($"INFO: AnonymousUserId with 0 details: AnonymousUserId:{anonymousUser.AnonymousUserId} AgentId:{userAgent.AgentId}. endpoint:{contextRequestRecord.PathBase}. context: {context.ContextId}");

            Access_Record? workingAccessRecord = await context.Access_Record.FindAsync(anonymousUser.AnonymousUserId, userAgent.AgentId);
            if (workingAccessRecord == null)
            {
                _logger.LogInformation($"INFO: This object does not exist in the database. Adding... ");

                workingAccessRecord = new Access_Record
                {
                    LastAccessed = timeStamp,
                    AnonymousUserId = anonymousUser.AnonymousUserId,
                    UserAgentId = userAgent.AgentId,
                    Site = SiteName,
                    URI = contextRequestRecord.PathBase,
                    UriQuery = contextRequestRecord.QueryString,
                    ConnectionId = contextRequestRecord.ConnectionId
                };
                accessRecordEntity = context.Access_Record.Add(workingAccessRecord);
                _logger.LogInformation($"INFO: Object created new. AnonymousUserId:{workingAccessRecord.AnonymousUserId}, UserAgentId:{userAgent.AgentId}. DateTime: {DateTime.Now.ToShortDateString()}_{DateTime.Now.ToShortTimeString()}.");
            }
            else
            {
                accessRecordEntity = context.Access_Record.Attach(workingAccessRecord);
                _logger.LogInformation($"INFO: Object found: AnonymousUserId:{workingAccessRecord.AnonymousUserId}, UserAgentId:{userAgent.AgentId}.");

                workingAccessRecord.LastAccessed = timeStamp; //updates the time
                workingAccessRecord.URI = contextRequestRecord.PathBase; //updates the uri as the most recent
                workingAccessRecord.UriQuery = contextRequestRecord.QueryString;
                workingAccessRecord.ConnectionId = contextRequestRecord.ConnectionId;
                workingAccessRecord.Site = SiteName;

                if (workingAccessRecord.LastAccessed is null)
                    workingAccessRecord.LastAccessed = DateTime.Today;
                if (workingAccessRecord.Site is null)
                    workingAccessRecord.Site = @"null";
                if (workingAccessRecord.URI is null)
                    workingAccessRecord.URI = @"null";
            }

            return accessRecordEntity;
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

        record UserContextValues
        {
            public string IpAddressHash { get; init; } = string.Empty;
            public string BrowsersUserAgent { get; init; } = string.Empty;
            public DateTime Time { get; init; }
            public string Endpoint { get; init; } = string.Empty;
            public string UriQuery { get; init; } = string.Empty;
            public string ConnectionId { get; init; } = string.Empty;
            public string SiteDomain { get; init; } = string.Empty;
        }
    };
}
