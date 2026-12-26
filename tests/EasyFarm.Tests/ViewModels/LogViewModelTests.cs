using System;
using System.Collections.Concurrent;
using EasyFarm.Logging;
using EasyFarm.ViewModels;
using Xunit;

namespace EasyFarm.Tests.ViewModels
{
    public class LogViewModelTests
    {
        [Fact]
        public void LinesAreAlsoWrittenToTheLogFile()
        {
            var message = Guid.NewGuid().ToString();
            var original = Logger.Instance;
            var logger = new RecordingLogger();
            Logger.Instance = logger;

            try
            {
                LogViewModel.Write(message);
            }
            finally
            {
                Logger.Instance = original;
            }

            Assert.Single(logger.Messages, x => x == message);
        }

        private class RecordingLogger : ILogger
        {
            public ConcurrentQueue<string> Messages { get; } = new ConcurrentQueue<string>();

            public void Log(LogEntry logEntry)
            {
                Messages.Enqueue(logEntry.Message);
            }
        }
    }
}
