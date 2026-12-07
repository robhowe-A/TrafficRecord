//--Copyright (c) 2026 Robert A. Howell

using Microsoft.AspNetCore.Http;
using TrafficRecord.Data;
using TrafficRecord.Domain.Models;

namespace TrafficRecord.Domain
{
    internal static class TrafficRecordFlow
    {
        public static string GetContextHashedIp(System.Net.IPAddress? ipAddress)
        {
            string ipAddrHsh = string.Empty;

            if (ipAddress is not null)
                ipAddrHsh = new Sha3_256Hasher.Sha3256().ComputeHexDigest(ipAddress.GetAddressBytes());

            return ipAddrHsh;
        }

        public static LogFile.Writer CreateLogFilePath()
        {
            string pathRoot = PlatformPathResolver.GetRootLoggingPath();
            return new LogFile.Writer(pathRoot,
                                   $"{pathRoot}//{DateTime.Now.Year}_{DateTime.Now.Month}_{DateTime.Now.Day}-pages.cshtml.log",
                                   true, true);
        }

        public static LogFile.Writer SetLogPageContext()
        {
            return TrafficRecordFlow.CreateLogFilePath();
        }

        public static bool QueuePageContextRecord(HttpContext context, TrafficRecordQueue trafficRecordQueue, string ipAddrHsh)
        {
            return trafficRecordQueue.QueuePageRequest(
                            context.Request.PathBase.HasValue ? context.Request.PathBase.Value : context.Request.Path.Value,
                            ipAddrHsh, context.Request.Headers["User-Agent"].ToString());
        }
    }
}
