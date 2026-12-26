using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EasyFarm.Logging;
using Xunit;

namespace EasyFarm.Tests.Logging
{
    public class SerilogFileLoggerTests : IDisposable
    {
        private readonly string _directory =
            Path.Combine(Path.GetTempPath(), "EasyFarm.Tests." + Guid.NewGuid().ToString("N"));

        [Fact]
        public void WritesTheLevelMessageAndException()
        {
            using (var sut = new SerilogFileLogger(_directory))
            {
                sut.Log(new LogEntry(LoggingEventType.Information, "Now targeting {Name} \"x\" {0}"));
                sut.Log(new LogEntry(LoggingEventType.Error, "Failed", new InvalidOperationException("reason {1}")));
            }

            var lines = ReadLines();
            Assert.Equal(3, lines.Length);
            Assert.Matches("^[0-9:.]{12} \\[INF\\] Now targeting \\{Name\\} \"x\" \\{0\\}$", lines[0]);
            Assert.EndsWith("[ERR] Failed", lines[1]);
            Assert.Equal("System.InvalidOperationException: reason {1}", lines[2]);
        }

        [Fact]
        public void SeveralWindowsShareTheFile()
        {
            using (var first = new SerilogFileLogger(_directory))
            using (var second = new SerilogFileLogger(_directory))
            {
                Parallel.ForEach(new[] { first, second }, logger =>
                {
                    for (var i = 0; i < 200; i++) logger.Log(new LogEntry(LoggingEventType.Debug, "line " + i));
                });
            }

            var lines = ReadLines();
            Assert.Equal(400, lines.Length);
            Assert.All(lines, x => Assert.Matches("^[0-9:.]{12} \\[DBG\\] line [0-9]+$", x));
        }

        [Fact]
        public void KeepsTheNewestFourteenDaysAndLeavesOtherFilesAlone()
        {
            Directory.CreateDirectory(_directory);
            for (var day = 1; day <= 20; day++)
                File.WriteAllText(Path.Combine(_directory, $"easyfarm-{DateTime.Today.AddDays(-day):yyyyMMdd}.log"), "old");
            File.WriteAllText(Path.Combine(_directory, "log_01.txt"), "from an earlier version");

            using (var sut = new SerilogFileLogger(_directory))
            {
                sut.Log(new LogEntry(LoggingEventType.Information, "new"));
            }

            var names = Directory.GetFiles(_directory, "easyfarm-*.log").Select(Path.GetFileNameWithoutExtension).ToList();
            Assert.Equal(14, names.Count);
            Assert.Equal($"easyfarm-{DateTime.Today.AddDays(-13):yyyyMMdd}", names.Min());
            Assert.True(File.Exists(Path.Combine(_directory, "log_01.txt")));
        }

        public void Dispose()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        private string[] ReadLines()
        {
            return File.ReadAllLines(Assert.Single(Directory.GetFiles(_directory, "easyfarm-*.log")));
        }
    }
}
