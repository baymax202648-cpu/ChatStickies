using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace ChatStickies
{
    public class RemoteConversationInfo
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Summary { get; set; }
        public string UpdateTime { get; set; }

        public string DisplayTitle
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(Title)) return Title.Trim();
                if (!string.IsNullOrWhiteSpace(Summary)) return Summary.Trim();
                return "";
            }
        }
    }

    public static class ConversationServiceClient
    {
        private static readonly object CacheLock = new object();

        public static bool IsConfigured()
        {
            string addr = Environment.GetEnvironmentVariable("ANTIGRAVITY_LS_ADDRESS");
            string token = Environment.GetEnvironmentVariable("ANTIGRAVITY_CSRF_TOKEN");
            return !string.IsNullOrWhiteSpace(addr) && !string.IsNullOrWhiteSpace(token);
        }

        private static string GetCachePath()
        {
            return Path.Combine(StorageService.GetDataDir(), "conv_index_cache.json");
        }

        public static void LogSync(string message)
        {
            try
            {
                string logPath = Path.Combine(StorageService.GetDataDir(), "sync.log");
                string line = string.Format("[{0}] {1}{2}", DateTime.Now.ToString("HH:mm:ss"), message, Environment.NewLine);
                File.AppendAllText(logPath, line, Encoding.UTF8);
            }
            catch { }
        }

        public static void SaveCachedListPublic(List<RemoteConversationInfo> list)
        {
            SaveCachedList(list);
        }

        public static List<RemoteConversationInfo> LoadCachedList()
        {
            lock (CacheLock)
            {
                try
                {
                    string path = GetCachePath();
                    if (!File.Exists(path)) return new List<RemoteConversationInfo>();
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    List<RemoteConversationInfo> list = ser.Deserialize<List<RemoteConversationInfo>>(json);
                    return list ?? new List<RemoteConversationInfo>();
                }
                catch
                {
                    return new List<RemoteConversationInfo>();
                }
            }
        }

        private static void SaveCachedList(List<RemoteConversationInfo> list)
        {
            if (list == null) return;
            lock (CacheLock)
            {
                try
                {
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    string json = ser.Serialize(list);
                    File.WriteAllText(GetCachePath(), json, Encoding.UTF8);
                }
                catch
                {
                    // Ignore transient write failures
                }
            }
        }

        public static bool TryListConversations(out List<RemoteConversationInfo> result)
        {
            result = new List<RemoteConversationInfo>();
            string addr = Environment.GetEnvironmentVariable("ANTIGRAVITY_LS_ADDRESS");
            string token = Environment.GetEnvironmentVariable("ANTIGRAVITY_CSRF_TOKEN");
            if (string.IsNullOrWhiteSpace(addr) || string.IsNullOrWhiteSpace(token))
            {
                return false;
            }

            try
            {
                string url = string.Format("http://{0}/product.v1.ConversationService/ListConversations", addr.Trim());
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.Headers["Connect-Protocol-Version"] = "1";
                req.Headers["x-antigravity-csrf-token"] = token.Trim();
                req.Timeout = 3500;
                req.ReadWriteTimeout = 3500;
                req.Proxy = null;

                byte[] bodyBytes = Encoding.UTF8.GetBytes("{\"pageSize\": 100, \"includeArchived\": true}");
                req.ContentLength = bodyBytes.Length;
                using (Stream s = req.GetRequestStream())
                {
                    s.Write(bodyBytes, 0, bodyBytes.Length);
                }

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream rs = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(rs, Encoding.UTF8))
                {
                    string json = sr.ReadToEnd();
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    ser.MaxJsonLength = 16 * 1024 * 1024;
                    Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                    object convsObj;
                    if (root != null && root.TryGetValue("conversations", out convsObj))
                    {
                        System.Collections.IList arr = convsObj as System.Collections.IList;
                        if (arr != null)
                        {
                            foreach (object item in arr)
                            {
                                Dictionary<string, object> c = item as Dictionary<string, object>;
                                if (c == null) continue;

                                RemoteConversationInfo info = new RemoteConversationInfo();
                                info.Id = ReadString(c, "id");

                                object annObj;
                                if (c.TryGetValue("annotations", out annObj))
                                {
                                    Dictionary<string, object> ann = annObj as Dictionary<string, object>;
                                    if (ann != null)
                                    {
                                        info.Title = ReadString(ann, "title");
                                    }
                                }

                                object stateObj;
                                if (c.TryGetValue("state", out stateObj))
                                {
                                    Dictionary<string, object> st = stateObj as Dictionary<string, object>;
                                    if (st != null)
                                    {
                                        info.Summary = ReadString(st, "summary");
                                        info.UpdateTime = ReadString(st, "updateTime");
                                    }
                                }

                                if (!string.IsNullOrWhiteSpace(info.Id))
                                {
                                    result.Add(info);
                                }
                            }
                        }
                    }
                }

                SaveCachedList(result);
                return true;
            }
            catch
            {
                return false;
            }
        }

        // NOTE: ChatStickies is strictly READ-ONLY toward Antigravity conversations.
        // It NEVER calls DeleteConversation; deleting conversations is only done by the user inside Antigravity.

        public static RemoteConversationInfo MatchByWindowTitle(string windowTitle, List<RemoteConversationInfo> conversations)
        {
            if (string.IsNullOrWhiteSpace(windowTitle) || conversations == null || conversations.Count == 0)
            {
                return null;
            }

            string clean = CleanWindowTitle(windowTitle);
            if (string.IsNullOrWhiteSpace(clean)
                || string.Equals(clean, "Antigravity", StringComparison.OrdinalIgnoreCase)
                || string.Equals(clean, "New Conversation", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            // 1. Exact match (case-insensitive)
            foreach (RemoteConversationInfo c in conversations)
            {
                string dt = c.DisplayTitle;
                if (string.IsNullOrWhiteSpace(dt)) continue;
                if (string.Equals(dt, clean, StringComparison.OrdinalIgnoreCase))
                {
                    return c;
                }
            }

            // 2. Prefix match (Antigravity truncates long window titles with "...")
            RemoteConversationInfo bestPrefix = null;
            int bestScore = 0;
            foreach (RemoteConversationInfo c in conversations)
            {
                string dt = c.DisplayTitle;
                if (string.IsNullOrWhiteSpace(dt)) continue;

                if (dt.StartsWith(clean, StringComparison.OrdinalIgnoreCase))
                {
                    int score = clean.Length * 10 + (1000 - Math.Abs(dt.Length - clean.Length));
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestPrefix = c;
                    }
                }
                else if (clean.StartsWith(dt, StringComparison.OrdinalIgnoreCase))
                {
                    int score = dt.Length * 10;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestPrefix = c;
                    }
                }
            }
            if (bestPrefix != null) return bestPrefix;

            // 3. Contains match fallback
            foreach (RemoteConversationInfo c in conversations)
            {
                string dt = c.DisplayTitle;
                if (string.IsNullOrWhiteSpace(dt)) continue;
                if (dt.IndexOf(clean, StringComparison.OrdinalIgnoreCase) >= 0
                    || clean.IndexOf(dt, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return c;
                }
            }

            return null;
        }

        public static string CleanWindowTitle(string rawTitle)
        {
            if (string.IsNullOrWhiteSpace(rawTitle)) return "";
            string s = rawTitle.Trim();

            string[] suffixes = new string[] { " - Antigravity", " — Antigravity", " | Antigravity" };
            foreach (string suf in suffixes)
            {
                if (s.EndsWith(suf, StringComparison.OrdinalIgnoreCase))
                {
                    s = s.Substring(0, s.Length - suf.Length).Trim();
                }
            }

            // Strip trailing ellipsis added by window title bar truncation
            while (s.EndsWith("...") || s.EndsWith("…"))
            {
                if (s.EndsWith("...")) s = s.Substring(0, s.Length - 3).Trim();
                else if (s.EndsWith("…")) s = s.Substring(0, s.Length - 1).Trim();
            }

            return s.Trim();
        }

        private static string ReadString(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                return Convert.ToString(val);
            }
            return "";
        }
    }
}
