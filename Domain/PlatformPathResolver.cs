//--Copyright (c) 2026 Robert A. Howell

namespace TrafficRecord.Domain
{
    public static class PlatformPathResolver
    {
        public static bool IsAzurePlatformEnvironmentVariable()
        {
            return Convert.ToBoolean(Environment.GetEnvironmentVariable("AZURE_OS_LINUX"));
        }

        public static bool IsAzurePlatformEnvironmentVariable(string? azureOsLinuxValue)
        {
            string azureOsLinuxEnvVarKey = azureOsLinuxValue ?? string.Empty;
            return Convert.ToBoolean(Environment.GetEnvironmentVariable(azureOsLinuxEnvVarKey) ?? Environment.GetEnvironmentVariable("AZURE_OS_LINUX"));
        }

        public static string GetRootLoggingPath()
        {
            bool isAzureLinux = IsAzurePlatformEnvironmentVariable();
            return isAzureLinux
                ? @"/home/site/RWBLog" : @"C:\home\site\appLog";
        }

        public static string GetRootLoggingPath(
                string? azureOsLinuxEnvironmentVariableKey,
                string? azureLinuxPath,
                string? localPath)
        {
            bool isAzureLinux = IsAzurePlatformEnvironmentVariable(azureOsLinuxEnvironmentVariableKey);
            return isAzureLinux
                    ? (azureLinuxPath ?? @"/home/site/RWBLog")
                    : (localPath ?? @"C:\home\site\appLog");
        }
    };
}
