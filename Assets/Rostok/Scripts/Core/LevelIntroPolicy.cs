using System;
using System.Collections.Generic;

namespace Rostok.Core
{
    /// <summary>Each room is introduced once per session; the preference controls later visits only.</summary>
    public sealed class LevelIntroPolicy
    {
        readonly HashSet<string> _visited = new HashSet<string>(StringComparer.Ordinal);

        public bool ShouldShow(string roomId, bool showRepeats)
        {
            if (string.IsNullOrEmpty(roomId)) return true;
            bool firstVisit = _visited.Add(roomId);
            return firstVisit || showRepeats;
        }

        public void BeginSession() => _visited.Clear();
    }
}
