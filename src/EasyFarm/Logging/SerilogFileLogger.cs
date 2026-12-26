// ///////////////////////////////////////////////////////////////////
// This file is a part of EasyFarm for Final Fantasy XI
// Copyright (C) 2013-2017 Mykezero
// 
// EasyFarm is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
// 
// EasyFarm is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
// 
// You should have received a copy of the GNU General Public License
// If not, see <http://www.gnu.org/licenses/>.
// ///////////////////////////////////////////////////////////////////

using System;
using System.IO;
using Serilog;
using Serilog.Events;

namespace EasyFarm.Logging
{
    /// <summary>
    /// Writes to one file per day and keeps the newest 14. Several EasyFarm windows can share a file.
    /// </summary>
    public sealed class SerilogFileLogger : ILogger, IDisposable
    {
        private readonly Serilog.Core.Logger _logger;

        public SerilogFileLogger(string directory)
        {
            _logger = new LoggerConfiguration()
                .MinimumLevel.Debug()
                .WriteTo.File(
                    Path.Combine(directory, "easyfarm-.log"),
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 14,
                    shared: true,
                    outputTemplate: "{Timestamp:HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}")
                .CreateLogger();
        }

        /// <summary>The "logs" folder next to the program.</summary>
        public static string DefaultDirectory => Path.Combine(AppContext.BaseDirectory, "logs");

        public void Log(LogEntry logEntry)
        {
            // Not used as the template itself, because it may contain braces.
            _logger.Write(GetLevel(logEntry.Severity), "{Text}", logEntry.IncludeExceptionInMessage().Message);
        }

        public void Dispose()
        {
            _logger.Dispose();
        }

        private static LogEventLevel GetLevel(LoggingEventType severity)
        {
            switch (severity)
            {
                case LoggingEventType.Debug:
                    return LogEventLevel.Debug;
                case LoggingEventType.Warning:
                    return LogEventLevel.Warning;
                case LoggingEventType.Error:
                    return LogEventLevel.Error;
                case LoggingEventType.Fatal:
                    return LogEventLevel.Fatal;
                default:
                    return LogEventLevel.Information;
            }
        }
    }
}
