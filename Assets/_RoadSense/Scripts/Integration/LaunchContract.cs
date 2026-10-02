using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace RoadSense.Integration
{
    public sealed class LaunchContract
    {
        public readonly string sessionId;
        public readonly string launchToken;
        private LaunchContract(string id, string token) { sessionId = id; launchToken = token; }
        public static LaunchContract Parse(string input)
        {
            if (input == null || input.Length > 2048 || !input.StartsWith("roadsensevr://launch?", StringComparison.Ordinal) || input.Contains("#"))
                throw new ArgumentException("Invalid launch input.");
            var fields = new Dictionary<string, string>();
            foreach (string pair in input.Substring("roadsensevr://launch?".Length).Split('&'))
            {
                string[] parts = pair.Split('=');
                if (parts.Length != 2 || (parts[0] != "sessionId" && parts[0] != "launchToken") || fields.ContainsKey(parts[0]))
                    throw new ArgumentException("Invalid launch fields.");
                // Opaque base64url credentials; no percent-decoding ambiguities or arbitrary routing.
                fields.Add(parts[0], parts[1]);
            }
            if (fields.Count != 2 || !fields.ContainsKey("sessionId") || !fields.ContainsKey("launchToken") ||
                !Regex.IsMatch(fields["sessionId"], @"\A[A-Za-z0-9_-]{1,128}\z") ||
                !Regex.IsMatch(fields["launchToken"], @"\A[A-Za-z0-9_-]{16,512}\z"))
                throw new ArgumentException("Invalid launch credentials.");
            return new LaunchContract(fields["sessionId"], fields["launchToken"]);
        }
    }
}
