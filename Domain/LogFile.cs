//--Copyright (c) 2025-2026 Robert A. Howell

namespace TrafficRecord.Domain
{
    internal class LogFile
    {
        internal sealed class Writer : LogFile, IDisposable
        {
            private FileStream? _fs;
            private StreamWriter? _sw;

            // Instantiate this object with appropriate flags to ensure directory creation
            public Writer(string dir, string path, bool createDirectory, bool createOnInstantiation)
            {
                this.Dir = dir;
                this.Path = path;
                if (createOnInstantiation)
                    Instantiate(createDirectory);
            }

            public string Dir { get; set; }
            public string Path { get; set; }
            public bool IsNew { get; set; }

            public void Dispose()
            {
                _sw?.Close();
            }

            // Call this method to force create a directory and new log file
            public void Instantiate(bool createDirectory)
            {
                bool directoryExists = CheckDirectoryExists();
                if (createDirectory && !directoryExists)
                {
                    var dirCreated = Directory.CreateDirectory(Dir);
                    directoryExists = CheckDirectoryExists();
                    Console.WriteLine("Directory({2}) created: {0} {1}",
                        dirCreated.CreationTime.ToShortDateString(),
                        dirCreated.CreationTime.ToLongTimeString(), dirCreated.FullName);
                }
                if (!directoryExists) throw new DirectoryNotFoundException("Encountered a problem at the specified directory.");

                if (!File.Exists(Path))
                {
                    _fs = File.Create(Path);
                    IsNew = true;
                    _fs.Close();
                }

                _sw = File.AppendText(Path);

                bool CheckDirectoryExists()
                {
                    return Directory.Exists(Dir);
                }
            }

            public override string ToString()
            {
                return $"Directory: \n\t{Dir}\nPath: \n\t{Path}";
            }

            public void WriteLog(string log)
            {
                if (_sw == null)
                    throw new ApplicationException("Stream writer not instantiated.");

                _sw.Write(log);
                //sw.Close();
            }
        }
    };
}
