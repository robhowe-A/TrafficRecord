//--Copyright (c) 2026 Robert A. Howell

using Microsoft.AspNetCore.Http;
using TrafficRecord.Data;
using TrafficRecord.Domain.Models;

namespace TrafficRecord.Domain
{
    internal static class Security
    {
        public static string GetContextHashedIp(System.Net.IPAddress? ipaddr)
        {
            string ipAddrHsh = string.Empty;

            if (ipaddr is not null)
                ipAddrHsh = new Cryptography.Sha3256().GetDigest(ipaddr.GetAddressBytes());

            return ipAddrHsh;
        }

        public static LogFile.Create SetLogFile()
        {
            string pathRoot = ProjectConfigurationBuilder.GetRootLoggingPath();
            return new LogFile.Create(pathRoot,
                                   $"{pathRoot}//{DateTime.Now.Year}_{DateTime.Now.Month}_{DateTime.Now.Day}-pages.cshtml.log",
                                   true, true);
        }

        public static LogFile.Create SetLogPageContext()
        {
            return Security.SetLogFile();
        }

        public static bool RecordPageContext(HttpContext context, Record record, string ipAddrHsh)
        {
            return record.RecordContextIpHash(
                            context.Request.PathBase.HasValue ? context.Request.PathBase.Value : context.Request.Path.Value,
                            ipAddrHsh, context.Request.Headers["User-Agent"].ToString());
        }
    }
}
