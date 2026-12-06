//--Copyright (c) 2026 Robert A. Howell

using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using TrafficRecord.Data;

namespace TrafficRecord.Domain.Models;

public sealed class PageTrafficLogging
{
    private ILogger<PageModel> _logger;
    private Record _record; 
    private HttpContext _pageContext;
    private IPAddress _ip;

    public PageTrafficLogging(PageModel thisPage, ILogger<PageModel> pageLogger, Record pageRecord, HttpContext context)
    {
        if(thisPage == null)
        if(pageLogger  == null)
        if(pageRecord  == null)
        if(context  == null)
            throw new ArgumentNullException("context");

        // Record IP address in log file format
        _logger = pageLogger;
        _record = pageRecord;
        _pageContext = context;
        string cfIp = _pageContext?.Request.Headers["CF-Connecting-IP"].ToString() ?? string.Empty;

        if (!string.IsNullOrWhiteSpace(cfIp) && IPAddress.TryParse(cfIp.Trim(), out var parsedIp))
        {
            _ip = parsedIp;
        }
        else
            _ip = _pageContext?.Connection.RemoteIpAddress ?? IPAddress.Parse("169.254.0.1");

        _logger.LogDebug($"Page Traffic report:");
        _logger.LogDebug($"RemoteIP:remotePort {_pageContext?.Connection.RemoteIpAddress}:{_pageContext?.Connection.RemotePort}");
        _logger.LogDebug($"LocalIP:localPort: {_pageContext?.Connection.LocalIpAddress}:{_pageContext?.Connection.LocalPort}");

        LogFile.Create logFile;
        string ipAddrHsh;

        if ( _ip.Equals(IPAddress.Parse("169.254.0.1") ))
        {
            _logger.LogError("RemoteIpAddress is null");
        }

        logFile = Security.SetLogPageContext();
        pageLogger.LogInformation($"{thisPage.ToString()} log file created and {(logFile.IsNew ? "is new" : "exists")}.");

        ipAddrHsh = Security.GetContextHashedIp(_ip);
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

        logFile.Dispose();

        // Record further to database collection
        bool flowControl = Security.RecordPageContext(_pageContext, _record, ipAddrHsh);
        if (!flowControl)
        {
            return;
        }
    }
}
