//--Copyright (c) 2026 Robert A. Howell

using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace TrafficRecord.Data
{
    internal class TrafficRecordQueue
    {
        private static System.Collections.Concurrent.ConcurrentQueue<UserContextValues> _additionsQueue = new();

        private static volatile bool _running = true;

        private readonly ILogger _logger;
        private readonly TrafficRecordPersister _persister;

        public TrafficRecordQueue(ILogger logger)
        {
            _logger = logger;
            _persister = new TrafficRecordPersister(_logger);
        }

        public TrafficRecordQueue(ILogger<TrafficRecordQueue> logger) :
                this(logger, new TrafficRecordPersister(logger))
        {
            _logger = logger;
        }

        public TrafficRecordQueue(ILogger logger, TrafficRecordPersister persister)
        {
            _logger = logger;
            _persister = persister ?? new TrafficRecordPersister(_logger);
        }

        public TrafficRecordQueue(
                ILogger<TrafficRecordQueue> logger,
                IDbContextFactory<UserDataContext> contextFactory)
        {
            _logger = logger;
            _persister = new TrafficRecordPersister(_logger, contextFactory);
        }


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
                    try
                    {
                        var isRecordPersisted = _persister.PersistQueuedRecord(record).GetAwaiter();
                        if(isRecordPersisted.GetResult() == false) {
                            _logger.LogError("Error persisting traffic record.");
                        }
                    }
                    catch (Exception exception)
                    {
                        //_logger.LogError(exception, "Error persisting traffic record: {0}\n{1}", exception.Message, exception.StackTrace);
                        _logger.LogError(exception, "Error attempting traffic record persisting.");
                    }
        }

        internal record ContextRequestRecord
        {
            public string PathBase { get; set; } = string.Empty;
            public string QueryString { get; set; } = string.Empty;
            public string ConnectionId { get; set; } = string.Empty;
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

            DrainRecordQueue();
            _logger.LogCritical("Database thread closing;");
        }

        [Obsolete("Refactor and use 'QueuePageRequest()' per commit ee99568...'")]
        public bool RecordContextIpHash(string v1, string ipAddrHsh, string v2)
        {
            throw new MissingMethodException("Refactor and use 'QueuePageRequest()'");
        }
    };

    internal record UserContextValues
    {
        public string IpAddressHash { get; init; } = string.Empty;
        public string BrowsersUserAgent { get; init; } = string.Empty;
        public DateTime Time { get; init; }
        public string Endpoint { get; init; } = string.Empty;
        public string UriQuery { get; init; } = string.Empty;
        public string ConnectionId { get; init; } = string.Empty;
        public string SiteDomain { get; init; } = string.Empty;
    }
}
