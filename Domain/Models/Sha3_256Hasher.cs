//--Copyright (c) 2026 Robert A. Howell

using System.Runtime.InteropServices;

namespace TrafficRecord.Domain.Models
{
    internal class Sha3_256Hasher
    {
        public sealed class Sha3256
        {
            public string ComputeHexDigest(byte[] data)
            {
                string logIpAddr = string.Empty;
                try
                {
                    var ipDigest = System.Security.Cryptography.SHA3_256.HashData(data);
                    
                    if (ipDigest.Length > 0)
                        logIpAddr = Convert.ToHexStringLower(ipDigest);
                }
                catch (ArgumentNullException e)
                {
                    throw new InvalidDataException($"Invalid {nameof(data)}. {e.Message} {e.StackTrace}");
                    //LOGLEAF logFile.WriteLog($"{this} {DateTime.Now.ToShortTimeString()} Invalid hash data argument. \n");
                }
                catch (PlatformNotSupportedException e)
                {
                    throw new SEHException($"Platform not supported. {e.Message} {e.StackTrace}");
                    //LOGLEAF logFile.WriteLog($"{this} {DateTime.Now.ToShortTimeString()} Hashing platform not supported. \n");
                }

                return logIpAddr;
            }
        };
    };
}
