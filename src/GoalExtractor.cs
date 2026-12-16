using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;

namespace ChatStickies
{
    public static class GoalExtractor
    {
        private static readonly Regex UserRequestRegex = new Regex(
            @"<USER_REQUEST>\s*([\s\S]*?)\s*</USER_REQUEST>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex XmlTagStripRegex = new Regex(
            @"<(ADDITIONAL_METADATA|USER_SETTINGS_CHANGE|EPHEMERAL_MESSAGE)[^>]*>[\s\S]*?</\1>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static string GetAntigravityBrainDir()
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(profile, ".gemini", "antigravity", "brain");
        }

        public static List<ConversationGoalInfo> GetRecentConversations(int maxCount)
        {
            List<ConversationGoalInfo> result = new List<ConversationGoalInfo>();
            string brainDir = GetAntigravityBrainDir();
            if (!Directory.Exists(brainDir))
            {
                return result;
            }

            List<FileInfo> transcripts = new List<FileInfo>();
            try
            {
                string[] dirs = Directory.GetDirectories(brainDir);
                foreach (string dir in dirs)
                {
                    string logPath = Path.Combine(dir, ".system_generated", "logs", "transcript.jsonl");
                    if (File.Exists(logPath))
                    {
                        transcripts.Add(new FileInfo(logPath));
                    }
                }
            }
            catch
            {
                return result;
            }

            transcripts.Sort(delegate(FileInfo a, FileInfo b)
            {
                return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc);
            });

            int checkedCount = 0;
            foreach (FileInfo fi in transcripts)
            {
                if (result.Count >= maxCount || checkedCount >= maxCount * 3)
                {
                    break;
                }
                checkedCount++;

                ConversationGoalInfo info = ParseTranscript(fi);
                if (info != null && !string.IsNullOrWhiteSpace(info.FirstGoalFull))
                {
                    result.Add(info);
                }
            }

            return result;
        }

        public static ConversationGoalInfo GetLatestConversationGoal()
        {
            List<ConversationGoalInfo> recent = GetRecentConversations(1);
            return recent.Count > 0 ? recent[0] : null;
        }

        public static ConversationGoalInfo GetConversationGoalById(string conversationId)
        {
            if (string.IsNullOrWhiteSpace(conversationId)) return null;
            string brainDir = GetAntigravityBrainDir();
            string logPath = Path.Combine(brainDir, conversationId, ".system_generated", "logs", "transcript.jsonl");
            if (!File.Exists(logPath))
            {
                return null;
            }
            return ParseTranscript(new FileInfo(logPath));
        }

        public static bool ConversationExistsOnDisk(string conversationId)
        {
            if (string.IsNullOrWhiteSpace(conversationId)) return false;
            string brainDir = GetAntigravityBrainDir();
            string convDir = Path.Combine(brainDir, conversationId);
            return Directory.Exists(convDir);
        }

        public static ConversationGoalInfo MatchConversationByTitleOffline(string cleanWindowTitle)
        {
            if (string.IsNullOrWhiteSpace(cleanWindowTitle)) return null;
            List<ConversationGoalInfo> recent = GetRecentConversations(30);
            if (recent.Count == 0) return null;

            // Extract meaningful tokens (CJK 2-grams and English words >= 3 chars)
            List<string> tokens = ExtractSearchTokens(cleanWindowTitle);
            if (tokens.Count == 0) return null;

            ConversationGoalInfo best = null;
            int bestScore = 0;
            foreach (ConversationGoalInfo conv in recent)
            {
                string hay = ((conv.FirstGoalFull ?? "") + " " + (conv.LatestTopicFull ?? "")).ToLowerInvariant();
                int score = 0;
                foreach (string tok in tokens)
                {
                    if (hay.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        score += tok.Length >= 3 ? 3 : 2;
                    }
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    best = conv;
                }
            }

            return bestScore >= 4 ? best : null;
        }

        private static List<string> ExtractSearchTokens(string s)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrWhiteSpace(s)) return list;

            // English words
            MatchCollection enMatches = Regex.Matches(s, @"[A-Za-z0-9]{3,}");
            foreach (Match m in enMatches)
            {
                string w = m.Value.ToLowerInvariant();
                if (w != "the" && w != "and" && w != "for" && w != "with") list.Add(w);
            }

            // Chinese 2-char bigrams
            MatchCollection zhMatches = Regex.Matches(s, @"[\u4e00-\u9fff]{2,}");
            foreach (Match m in zhMatches)
            {
                string seg = m.Value;
                for (int i = 0; i < seg.Length - 1; i++)
                {
                    list.Add(seg.Substring(i, 2));
                }
            }
            return list;
        }

        private static ConversationGoalInfo ParseTranscript(FileInfo fileInfo)
        {
            try
            {
                string convId = "";
                DirectoryInfo logsDir = fileInfo.Directory;
                if (logsDir != null && logsDir.Parent != null && logsDir.Parent.Parent != null)
                {
                    convId = logsDir.Parent.Parent.Name;
                }

                List<string> userTurns = new List<string>();
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = 16 * 1024 * 1024;

                using (FileStream fs = new FileStream(fileInfo.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (line.IndexOf("\"USER_INPUT\"", StringComparison.Ordinal) < 0)
                        {
                            continue;
                        }

                        try
                        {
                            Dictionary<string, object> obj = serializer.Deserialize<Dictionary<string, object>>(line);
                            if (obj == null) continue;

                            object typeObj;
                            if (!obj.TryGetValue("type", out typeObj) || !string.Equals(Convert.ToString(typeObj), "USER_INPUT", StringComparison.Ordinal))
                            {
                                continue;
                            }

                            object contentObj;
                            if (!obj.TryGetValue("content", out contentObj) || contentObj == null)
                            {
                                continue;
                            }

                            string cleaned = CleanUserContent(Convert.ToString(contentObj));
                            if (!string.IsNullOrWhiteSpace(cleaned))
                            {
                                userTurns.Add(cleaned);
                            }
                        }
                        catch
                        {
                            // Skip malformed or truncated line
                        }
                    }
                }

                if (userTurns.Count == 0)
                {
                    return null;
                }

                string first = userTurns[0];
                string latest = userTurns[userTurns.Count - 1];

                ConversationGoalInfo info = new ConversationGoalInfo();
                info.ConversationId = convId;
                info.FirstGoalFull = first;
                info.FirstGoalTitle = MakeConciseTitle(first, 24);
                info.LatestTopicFull = latest;
                info.LatestTopicTitle = MakeConciseTitle(latest, 24);
                info.LastUpdated = fileInfo.LastWriteTime;
                info.TurnCount = userTurns.Count;
                return info;
            }
            catch
            {
                return null;
            }
        }

        private static string CleanUserContent(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";

            Match m = UserRequestRegex.Match(raw);
            string text = m.Success ? m.Groups[1].Value : XmlTagStripRegex.Replace(raw, "");
            text = text.Replace("\r\n", "\n").Trim();

            // Collapse excessive blank lines
            while (text.Contains("\n\n\n"))
            {
                text = text.Replace("\n\n\n", "\n\n");
            }
            return text;
        }

        public static string MakeConciseTitle(string fullText, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(fullText)) return "未命名目标";
            string s = fullText.Replace("\r", " ").Replace("\n", " ").Trim();
            while (s.Contains("  ")) s = s.Replace("  ", " ");

            // Trim common conversational openings in Chinese
            string[] prefixes = new string[]
            {
                "我现在有一个具体的要求，",
                "我现在有一个需求，",
                "请帮我",
                "你帮我",
                "帮我",
                "我想让你",
                "我想做",
                "我需要"
            };
            foreach (string p in prefixes)
            {
                if (s.StartsWith(p) && s.Length > p.Length + 6)
                {
                    s = s.Substring(p.Length).Trim();
                    break;
                }
            }

            // Cut at first natural punctuation if reasonable
            char[] splits = new char[] { '。', '？', '！', '?', '!', '\n' };
            int idx = s.IndexOfAny(splits);
            if (idx >= 8 && idx <= maxLen + 8)
            {
                s = s.Substring(0, idx);
            }

            if (s.Length > maxLen)
            {
                s = s.Substring(0, maxLen) + "…";
            }
            return s;
        }

        public static bool TryExtractFromClipboard(out string title, out string content)
        {
            title = "";
            content = "";
            try
            {
                if (!Clipboard.ContainsText()) return false;
                string txt = Clipboard.GetText();
                if (string.IsNullOrWhiteSpace(txt)) return false;
                content = txt.Trim();
                title = MakeConciseTitle(content, 24);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
