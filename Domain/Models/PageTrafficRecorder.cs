//--Copyright (c) 2026 Robert A. Howell

using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using TrafficRecord.Data;

namespace TrafficRecord.Domain.Models;

public sealed class PageTrafficRecorder
{
    private IPAddress _ip;
    private ILogger _logger;
    private HttpContext _pageContext;
    private TrafficRecordQueue _trafficRecordQueue;

    public PageTrafficRecorder(string thisPage, ILogger pageLogger, TrafficRecordQueue pageTrafficRecordQueue,
                                    HttpContext context)
    {
        PageTrafficLogging(thisPage, pageLogger, pageTrafficRecordQueue, context);
    }

    public PageTrafficRecorder(PageModel thisPage, ILogger<PageModel> pageLogger, TrafficRecordQueue pageTrafficRecordQueue, HttpContext context)
    {
        PageTrafficLogging(thisPage.ToString() ?? throw new ArgumentNullException(nameof(thisPage)), pageLogger, pageTrafficRecordQueue, context);
    }

    private void PageTrafficLogging(string thisPage, ILogger pageLogger, TrafficRecordQueue pageTrafficRecordQueue,
                                    HttpContext context)
    {
        if(thisPage == null)
            throw new ArgumentNullException(nameof(thisPage));

        // Record IP address in log file format
        _logger = pageLogger ?? throw new ArgumentNullException(nameof(pageLogger));
        _trafficRecordQueue = pageTrafficRecordQueue ?? throw new ArgumentNullException(nameof(pageTrafficRecordQueue));
        _pageContext = context ?? throw new ArgumentNullException(nameof(context));
        string cfIp = _pageContext.Request.Headers["CF-Connecting-IP"].ToString();

        if (!string.IsNullOrWhiteSpace(cfIp) && IPAddress.TryParse(cfIp.Trim(), out var parsedIp))
        {
            _ip = parsedIp;
        }
        else
            _ip = _pageContext.Connection.RemoteIpAddress ?? IPAddress.Parse("169.254.0.1");

        _logger.LogDebug($"Page Traffic report:");
        _logger.LogDebug($"RemoteIP:remotePort {_pageContext.Connection.RemoteIpAddress}:{_pageContext.Connection.RemotePort}");
        _logger.LogDebug($"LocalIP:localPort: {_pageContext.Connection.LocalIpAddress}:{_pageContext.Connection.LocalPort}");

        LogFile.Writer logFile;
        string ipAddrHsh;

        if ( _ip.Equals(IPAddress.Parse("169.254.0.1") ))
        {
            _logger.LogError("RemoteIpAddress is null");
        }

        logFile = TrafficRecordFlow.SetLogPageContext();
        pageLogger.LogInformation($"{thisPage} log file created and {(logFile.IsNew ? "is new" : "exists")}.");

        ipAddrHsh = TrafficRecordFlow.GetContextHashedIp(_ip);
        if (String.IsNullOrWhiteSpace(ipAddrHsh))
        {
            logFile.WriteLog($"WARNING: {thisPage} Missing IP hash {DateTime.Now.ToShortTimeString()} \n");
            pageLogger.LogWarning($"{thisPage}" + "Check the security flow for missing hash values.");
        }
        else
        {
            logFile.WriteLog($"INFO: {thisPage} Created hashed IP address {DateTime.Now.ToShortTimeString()} {ipAddrHsh} \n");
            pageLogger.LogInformation($"{thisPage}" + " page IP context hashed.");
        }


        // Record further to database collection
        bool flowControl = TrafficRecordFlow.QueuePageContextRecord(_pageContext ?? throw new InvalidOperationException(), _trafficRecordQueue, ipAddrHsh);
        if (!flowControl)
        {
            pageLogger.LogError($"{thisPage} failed to record page context.");

            return;
        }
        logFile.Dispose();
    }
}
