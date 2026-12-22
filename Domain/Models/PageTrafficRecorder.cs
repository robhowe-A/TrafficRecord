//--Copyright (c) 2026 Robert A. Howell

using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using TrafficRecord.Data;

namespace TrafficRecord.Domain.Models;

public sealed class PageTrafficRecorder
{
    private readonly IPAddress _ip;
    private readonly ILogger _logger;
    private readonly HttpContext _pageContext;

    public PageTrafficRecorder(string thisPage, ILogger pageLogger,
                                    HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(thisPage);
        _pageContext = context ?? throw new ArgumentNullException(nameof(context));

        _ip = ResoloveIpAddress();
        _logger = pageLogger ?? throw new ArgumentNullException(nameof(pageLogger));

        PageTrafficLogging(thisPage, context);
    }

    public PageTrafficRecorder(PageModel thisPage, ILogger<PageModel> pageLogger, HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(thisPage);
        _pageContext = context ?? throw new ArgumentNullException(nameof(context));

        _ip = ResoloveIpAddress();
        _logger = pageLogger ?? throw new ArgumentNullException(nameof(pageLogger));

        PageTrafficLogging(thisPage.ToString() ?? throw new ArgumentNullException(nameof(thisPage)), context);
    }

    ~PageTrafficRecorder()
    {
        _logger.LogDebug($"Page traffic recorder finalized.");
    }

    private void PageTrafficLogging(string thisPage,
                                    HttpContext context)
    {
        _logger.LogDebug("Page Traffic report:");
        _logger.LogDebug("RemoteIP:remotePort {0}:{1}", _pageContext.Connection.RemoteIpAddress, _pageContext.Connection.RemotePort);
        _logger.LogDebug("LocalIP:localPort: {0}:{1}", _pageContext.Connection.LocalIpAddress, _pageContext.Connection.LocalPort);

        using LogFile.Writer logFile = TrafficRecordFlow.SetLogPageContext(); // File system logging
        string ipAddrHsh;

        if ( _ip.Equals(IPAddress.Parse("169.254.0.1") ))
        {
            logFile.WriteLog("RemoteIpAddress is null");
            _logger.LogError("RemoteIpAddress is null");
        }

        _logger.LogInformation("{0} log file created and {1}.", thisPage, (logFile.IsNew ? "is new" : "exists"));

        ipAddrHsh = TrafficRecordFlow.GetContextHashedIp(_ip);
        if (String.IsNullOrWhiteSpace(ipAddrHsh))
        {
            logFile.WriteLog($"WARNING: {thisPage} Missing IP hash {DateTime.Now.ToShortTimeString()} \n");
            _logger.LogWarning("{0} Check the security flow for missing hash values.", thisPage);
        }
        else
        {
            logFile.WriteLog($"INFO: {thisPage} Created hashed IP address {DateTime.Now.ToShortTimeString()} {ipAddrHsh} \n");
            _logger.LogInformation("{0} page IP context hashed.", thisPage);
        }


        // Record further to database collection
        bool flowControl = TrafficRecordFlow.QueuePageContextRecord(_pageContext ?? throw new InvalidOperationException(), ipAddrHsh);
        if (!flowControl)
        {
            logFile.WriteLog($"WARNING: {thisPage} Flow control disabled.");
            _logger.LogError("{0} failed to record page context.", thisPage);
        }

        _logger.LogDebug("Page traffic recorder finished. {0}", context.TraceIdentifier);
        logFile.WriteLog("INFO: Page traffic recorder finished.");
    }

    private IPAddress ResoloveIpAddress()
    {
        string cfConnectingIp = string.Empty;

        if (_pageContext.Request.Headers.ContainsKey("CF-Connecting-IP"))
        {
            cfConnectingIp = _pageContext.Request.Headers["CF-Connecting-IP"].ToString();
        }

        if (!string.IsNullOrWhiteSpace(cfConnectingIp) && IPAddress.TryParse(cfConnectingIp.Trim(), out var parsedIp))
        {
            return parsedIp;
        }
        else
            return _pageContext.Connection.RemoteIpAddress ?? IPAddress.Parse("169.254.0.1");
    }
}
