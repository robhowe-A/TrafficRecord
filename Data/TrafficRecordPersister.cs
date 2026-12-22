using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;
using TrafficRecord.Models;

namespace TrafficRecord.Data;

public class TrafficRecordPersister
{
    private readonly ILogger _logger;
    private readonly IDbContextFactory<UserDataContext> _contextFactory;

    public TrafficRecordPersister(ILogger logger)
    {
        _logger = logger;
    }

    public TrafficRecordPersister(ILogger logger, IDbContextFactory<UserDataContext> contextFactory)
    {
        _logger = logger;
        _contextFactory = contextFactory;
    }

    private string SiteName { get; set; } = "docs.rhdeveloping.com";

    internal async Task<bool> PersistQueuedRecord(UserContextValues addition)
        {
            TrafficRecordQueue.ContextRequestRecord contextRequestRecord = new TrafficRecordQueue.ContextRequestRecord
                                                                           {
                                                                                   PathBase = addition.Endpoint,
                                                                                   QueryString = addition.UriQuery,
                                                                                   ConnectionId = addition.ConnectionId
                                                                           };

            using (var context = await _contextFactory.CreateDbContextAsync())
            {
                EntityEntry userAgent;
                EntityEntry anonymousUser;
                EntityEntry accessRecord;
                Guid transactionId = Guid.NewGuid();

                SiteName = UserDataContext.SiteName;

                if (!CanConnectToDatabase(context)) return false;

                userAgent = await AddOrUpdateUserAgent(addition.BrowsersUserAgent, context);
                var userAgentRecord = (User_Agent)userAgent.Entity;

                anonymousUser = await AddOrUpdateAnonymousUser(addition.IpAddressHash, context, userAgentRecord);

                accessRecord = await AddOrUpdateAccessRecord(transactionId, contextRequestRecord, context, userAgentRecord, (Anonymous_User)anonymousUser.Entity);
                var accessRecordRecord = (Access_Record)accessRecord.Entity;
                var accessRecordTransactionRecord = new Access_Record_Transaction()
                                                    {
                                                            TransactionId = transactionId,
                                                            AnonymousUserId = accessRecordRecord.AnonymousUserId,
                                                            UserAgentId = accessRecordRecord.UserAgentId,
                                                            LastAccessed = accessRecordRecord.LastAccessed,
                                                            Site = accessRecordRecord.Site,
                                                            URI = accessRecordRecord.URI,
                                                            UriQuery = accessRecordRecord.UriQuery,
                                                            ConnectionId = accessRecordRecord.ConnectionId,
                                                            LastModified = accessRecordRecord.LastModified
                                                    };


                _ = await AddAccessRecordTransaction(accessRecordTransactionRecord, context);

                await context.SaveChangesAsync();
                //await context.DisposeAsync(); // TODO: needed? to adjust azure's active connection count
            }

            return true;
        }

        private async Task<EntityEntry> AddAccessRecordTransaction(Access_Record_Transaction accessRecord, UserDataContext context)
        {
            EntityEntry accessRecordEntity;
            DateTime timeStamp = DateTime.Now;

            accessRecord.LastModified = timeStamp;

            accessRecordEntity = await context.Access_Record_Transaction.AddAsync(accessRecord);
            _logger.LogInformation("INFO: Access record transaction added to tracking. AnonymousUserId:{0}, UserAgentId:{1}. DateTime: {2}_{3}.",
                                   accessRecord.AnonymousUserId,
                                   accessRecord.UserAgentId,
                                   DateTime.Now.ToShortDateString(),
                                   DateTime.Now.ToShortTimeString());
            await context.SaveChangesAsync();

            return accessRecordEntity;
        }
        private async Task<EntityEntry> AddOrUpdateAccessRecord(Guid transactionId, TrafficRecordQueue.ContextRequestRecord contextRequestRecord, UserDataContext context, User_Agent userAgent, Anonymous_User anonymousUser)
        {
            EntityEntry accessRecordEntity;
            DateTime timeStamp = DateTime.Now;

            if(anonymousUser.AnonymousUserId == 0)
                _logger.LogInformation("INFO: AnonymousUserId with 0 details: AnonymousUserId:{0} AgentId:{1}. endpoint:{2}. context: {3}",
                                       anonymousUser.AnonymousUserId,
                                       userAgent.AgentId,
                                       contextRequestRecord.PathBase,
                                       context.ContextId);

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
                    ConnectionId = contextRequestRecord.ConnectionId,
                    LastModified = timeStamp,
                    TransactionId = transactionId
                };
                accessRecordEntity = context.Access_Record.Add(workingAccessRecord);
                _logger.LogInformation("INFO: Object created new. AnonymousUserId:{0}, UserAgentId:{1}. DateTime: {2}_{3}.",
                                       workingAccessRecord.AnonymousUserId,
                                       userAgent.AgentId,
                                       DateTime.Now.ToShortDateString(),
                                       DateTime.Now.ToShortTimeString());
            }
            else
            {
                accessRecordEntity = context.Access_Record.Attach(workingAccessRecord);
                _logger.LogInformation("INFO: Object found: AnonymousUserId:{0}, UserAgentId:{1}.",
                                       workingAccessRecord.AnonymousUserId,
                                       userAgent.AgentId);

                workingAccessRecord.LastAccessed = timeStamp; //updates the time
                workingAccessRecord.URI = contextRequestRecord.PathBase; //updates the uri as the most recent
                workingAccessRecord.UriQuery = contextRequestRecord.QueryString;
                workingAccessRecord.ConnectionId = contextRequestRecord.ConnectionId;
                workingAccessRecord.Site = SiteName;
                workingAccessRecord.LastModified = timeStamp;
                workingAccessRecord.TransactionId = transactionId;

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
            Anonymous_User? anonymousUser = FindAnonymousUserByIpAddressHash(ipAddrHsh, ref context);
            if (anonymousUser == null)
            {
                _logger.LogInformation("INFO: This anonymous ip does not exist in the database. Adding ");

                anonymousUser = new Anonymous_User
                {
                    UserAgentId = userAgent.AgentId, //primer id only
                    IpAddrHash = ipAddrHsh,
                    CreatedDate = DateTime.Now
                };

                anonymousUserEntity = context.Anonymous_User.Add(anonymousUser);
                _logger.LogInformation("INFO: Anonymous user created new. AnonymousUserId: {0}, AgentId: {1}. DateTime: {2}_{3}.",
                                       anonymousUser.AnonymousUserId,
                                       userAgent.AgentId,
                                       DateTime.Now.ToShortDateString(),
                                       DateTime.Now.ToShortTimeString());

                await context.SaveChangesAsync();
                anonymousUser = FindAnonymousUserByIpAddressHash(ipAddrHsh, ref context);
                anonymousUserEntity = AttachAnonymousUser(ref context, anonymousUser);
                if(anonymousUserEntity.CurrentValues.TryGetValue("AnonymousUserId", out int anonymousUserId))
                {
                    _logger.LogInformation("INFO: Anonymous user found after the entry saved. AnonymousUserId: {0}, AgentId: {1}. DateTime: {2}_{3}.",
                                           anonymousUserId,
                                           userAgent.AgentId,
                                           DateTime.Now.ToShortDateString(),
                                           DateTime.Now.ToShortTimeString());
                }
                _logger.LogInformation("INFO: Anonymous user not a current value. AnonymousUserId: {0}, AgentId: {1}. DateTime: {2}_{3}.",
                                       anonymousUser.AnonymousUserId,
                                       userAgent.AgentId,
                                       DateTime.Now.ToShortDateString(),
                                       DateTime.Now.ToShortTimeString());
            }
            else
            {
                anonymousUserEntity = AttachAnonymousUser(ref context, anonymousUser);
                _logger.LogInformation("INFO: Anonymous user found: AnonymousUserId: {0}, AgentId: {1}",
                                       anonymousUser.AnonymousUserId,
                                       userAgent.AgentId);

                anonymousUser.LastAccessed = DateTime.Now;

                if (anonymousUser.CreatedDate is null)
                    anonymousUser.CreatedDate = DateTime.Today;
            }

            return anonymousUserEntity;

            static Anonymous_User FindAnonymousUserByIpAddressHash(string ipAddrHsh, ref UserDataContext context)
            {
                return context.Anonymous_User.First(e => e.IpAddrHash == ipAddrHsh);
            }

            static EntityEntry AttachAnonymousUser(ref UserDataContext context, Anonymous_User anonymousUser)
            {
                return context.Anonymous_User.Attach(anonymousUser);
            }
        }

        private async Task<EntityEntry> AddOrUpdateUserAgent(string browsersUserAgent, UserDataContext context)
        {
            EntityEntry userAgentEntity;

            User_Agent? userAgent = await context.User_Agent.FirstOrDefaultAsync(e => e.UserAgentFull == browsersUserAgent);
            if (userAgent == null)
            {
                _logger.LogInformation("INFO: This user agent does not exist in the database. Adding '{0}' ", browsersUserAgent);

                userAgent = new User_Agent
                {
                    UserAgentFull = browsersUserAgent,
                    CreatedDate = DateTime.Now,
                    Browser = string.Empty,
                    BrowserVersion = string.Empty
                };

                userAgentEntity = context.User_Agent.Add(userAgent);

                _logger.LogInformation("INFO: User agent created. AgentId: {0}. DateTime: {1}_{2}.",
                                       userAgent.AgentId,
                                       DateTime.Now.ToShortDateString(),
                                       DateTime.Now.ToShortTimeString()
                                       );

                await context.SaveChangesAsync();
            }
            else
            {
                userAgentEntity = context.User_Agent.Attach(userAgent);
                _logger.LogInformation("INFO: User agent found. AgentId: {0}", userAgent.AgentId);

                if (userAgent.Count is null)
                    userAgent.Count = 1;
                else
                    userAgent.Count++;
            }

            return userAgentEntity;
        }

        private bool CanConnectToDatabase(UserDataContext context)
        {
            if (!context.Database.CanConnect())
            {
                _logger.LogError("ERROR: Transaction cannot be recorded due to failed database connection.");
                return false;
            }

            _logger.LogInformation($"INFO: Proceeding to log to DataCollect database.");

            return true;
        }
}