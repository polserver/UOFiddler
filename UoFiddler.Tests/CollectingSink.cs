/***************************************************************************
 *
 * $Author: Turley
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/

using System.Collections.Generic;
using System.Threading;
using Serilog.Core;
using Serilog.Events;

namespace UoFiddler.Tests
{
    /// <summary>
    /// A Serilog sink keeping every event in memory, so a test can check what the app logged.
    /// </summary>
    public sealed class CollectingSink : ILogEventSink
    {
        private readonly Lock _lock = new();
        private readonly List<LogEvent> _events = new List<LogEvent>();

        public void Emit(LogEvent logEvent)
        {
            lock (_lock)
            {
                _events.Add(logEvent);
            }
        }

        public List<LogEvent> Events
        {
            get
            {
                lock (_lock)
                {
                    return new List<LogEvent>(_events);
                }
            }
        }
    }
}
