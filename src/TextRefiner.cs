using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace ChatStickies
{
    public class RefineResult
    {
        public string Title { get; set; }
        public string Body { get; set; }
        public bool UsedAi { get; set; }
        public string NoteMessage { get; set; }
    }

    public static class TextRefiner
    {
        // --- Async hybrid entry points (AI API if configured, otherwise instant local engine) ---

        public static void RefineRequirementAsync(string rawText, AppState state, Action<RefineResult> onDone)
        {
            string input = (rawText ?? "").Trim();
            if (string.IsNullOrEmpty(input))
            {
                RefineResult empty = new RefineResult { Title = "", Body = "", UsedAi = false, NoteMessage = "没有可精准的内容" };
                if (onDone != null) onDone(empty);
                return;
            }

            if (state != null && state.UseAiApi && !string.IsNullOrWhiteSpace(state.AiApiUrl) && !string.IsNullOrWhiteSpace(state.AiApiKey))
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    string aiOut;
                    string err;
                    string sysPrompt = "你是资深产品需求提炼助手。请将用户的口语化表达精准改写为清晰、准确、无口语废话的需求描述。"
                        + "要求：1) 去掉口头禅、重复与冗余词；2) 完整保留所有核心目的、功能点与约束；"
                        + "3) 用简洁清晰的格式输出（第一行写【核心目标】一句话，后续用 1. 2. 3. 列出关键要求）；"
                        + "4) 总字数控制在160字以内，直接输出结果，不要寒暄。";

                    if (TryCallOpenAiCompatible(state.AiApiUrl, state.AiApiKey, state.AiModel, sysPrompt, input, out aiOut, out err))
                    {
                        RefineResult res = new RefineResult();
                        res.Body = aiOut.Trim();
                        res.Title = ExtractTitleFromRefined(res.Body, input);
                        res.UsedAi = true;
                        res.NoteMessage = "已用 AI 精准化需求描述";
                        if (onDone != null) onDone(res);
                        return;
                    }

                    // Fallback to local engine if API failed
                    RefineResult fallback = RefineLocally(input);
                    fallback.NoteMessage = "AI 接口暂不可用，已用本地引擎精准化";
                    if (onDone != null) onDone(fallback);
                });
            }
            else
            {
                RefineResult local = RefineLocally(input);
                if (onDone != null) onDone(local);
            }
        }

        public static void SummarizeCoreAsync(string sourceText, AppState state, Action<RefineResult> onDone)
        {
            string input = (sourceText ?? "").Trim();
            if (string.IsNullOrEmpty(input))
            {
                RefineResult empty = new RefineResult { Title = "", Body = "", UsedAi = false, NoteMessage = "没有可提炼的内容" };
                if (onDone != null) onDone(empty);
                return;
            }

            if (state != null && state.UseAiApi && !string.IsNullOrWhiteSpace(state.AiApiUrl) && !string.IsNullOrWhiteSpace(state.AiApiKey))
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    string aiOut;
                    string err;
                    string sysPrompt = "请将下面内容的核心目标提炼成一句高度凝练的中文短句。"
                        + "严格要求：1) 字数控制在8到13个汉字左右（约10字）；2) 抓住最核心的动作与对象；"
                        + "3) 不要引号、不要句号、不要任何前缀解释，直接输出这一句话。";

                    if (TryCallOpenAiCompatible(state.AiApiUrl, state.AiApiKey, state.AiModel, sysPrompt, input, out aiOut, out err))
                    {
                        string core = CleanCoreOneLiner(aiOut);
                        RefineResult res = new RefineResult();
                        res.Title = core;
                        res.Body = core;
                        res.UsedAi = true;
                        res.NoteMessage = "已用 AI 提炼核心一句话";
                        if (onDone != null) onDone(res);
                        return;
                    }

                    RefineResult fallback = SummarizeCoreLocally(input);
                    fallback.NoteMessage = "AI 接口暂不可用，已用本地引擎提炼核心";
                    if (onDone != null) onDone(fallback);
                });
            }
            else
            {
                RefineResult local = SummarizeCoreLocally(input);
                if (onDone != null) onDone(local);
            }
        }

        // --- Local Chinese Spoken-Language-to-Requirement Refiner (Zero Config) ---

        public static RefineResult RefineLocally(string raw)
        {
            string normalized = NormalizeRawSpeech(raw);
            List<string> rawClauses = SplitIntoClauses(normalized);

            List<string> painPoints = new List<string>();
            List<string> goalClauses = new List<string>();
            List<string> featureClauses = new List<string>();

            foreach (string rc in rawClauses)
            {
                string cleaned = CleanClauseToRequirement(rc);
                if (string.IsNullOrWhiteSpace(cleaned) || cleaned.Length < 4) continue;
                if (IsPureFillerClause(cleaned)) continue;

                // Skip pure background listing examples from becoming the primary goal
                bool isBackgroundExample = cleaned.StartsWith("聊天") || cleaned.StartsWith("让你做") || cleaned.StartsWith("或者");

                if (ContainsAny(cleaned, new string[] { "忘", "跑偏", "聊偏", "聊歪", "失忆", "不满意", "痛点", "混乱", "记不住", "口语" }))
                {
                    AddUnique(painPoints, cleaned);
                }
                else if (!isBackgroundExample
                         && ContainsAny(cleaned, new string[] { "开源", "软件", "小工具", "工具", "网站", "应用", "插件", "贴纸", "开发", "搭建", "制作", "解决", "精准", "总结", "提炼" })
                         && goalClauses.Count == 0
                         && cleaned.Length <= 42)
                {
                    AddUnique(goalClauses, cleaned);
                }
                else if (!isBackgroundExample)
                {
                    AddUnique(featureClauses, cleaned);
                }
            }

            // Pick best primary goal sentence
            string primaryGoal = "";
            if (goalClauses.Count > 0)
            {
                primaryGoal = goalClauses[0];
                for (int i = 1; i < goalClauses.Count; i++)
                {
                    AddUnique(featureClauses, goalClauses[i]);
                }
            }
            else if (featureClauses.Count > 0)
            {
                primaryGoal = featureClauses[0];
                featureClauses.RemoveAt(0);
            }
            else if (painPoints.Count > 0)
            {
                primaryGoal = "解决：" + painPoints[0];
                painPoints.RemoveAt(0);
            }
            else
            {
                primaryGoal = normalized;
            }

            // Ensure goal reads like an actionable requirement
            primaryGoal = PolishRequirementLine(primaryGoal, true);

            StringBuilder sb = new StringBuilder();
            sb.Append("【核心目标】").Append(primaryGoal);

            if (painPoints.Count > 0)
            {
                sb.Append("\n【待解决问题】").Append(PolishRequirementLine(string.Join("；", painPoints.ToArray()), false));
            }

            if (featureClauses.Count > 0)
            {
                sb.Append("\n【具体要求】");
                int idx = 1;
                foreach (string feat in featureClauses)
                {
                    if (idx > 6) break;
                    string line = PolishRequirementLine(feat, false);
                    if (line.Length < 3) continue;
                    sb.Append("\n").Append(idx).Append(". ").Append(line);
                    idx++;
                }
            }

            string refinedBody = sb.ToString().Trim();
            string title = GoalExtractor.MakeConciseTitle(primaryGoal, 18);

            RefineResult res = new RefineResult();
            res.Title = title;
            res.Body = refinedBody;
            res.UsedAi = false;
            res.NoteMessage = "已精准化为清晰需求（再点一下提炼10字核心）";
            return res;
        }

        // --- Local ~10-Char Core Summarizer ---

        public static RefineResult SummarizeCoreLocally(string text)
        {
            string clean = NormalizeRawSpeech(text);
            // Strip section headers if input came from Stage 2 refined text
            clean = Regex.Replace(clean, @"【[^】]+】", " ");
            clean = Regex.Replace(clean, @"(?m)^\s*\d+\.\s*", " ");

            string core = BuildTenCharCore(clean);
            RefineResult res = new RefineResult();
            res.Title = core;
            res.Body = core;
            res.UsedAi = false;
            res.NoteMessage = "已提炼核心一句话（约10字）";
            return res;
        }

        private static string BuildTenCharCore(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "明确核心目标";

            // 1. Detect core intent verb
            string verb = "";
            if (ContainsAny(text, new string[] { "找", "有没有", "推荐", "开源项目", "开源软件" }) && !ContainsAny(text, new string[] { "帮我做", "做一个", "开发一个", "写一个" }))
            {
                verb = "找";
            }
            else if (ContainsAny(text, new string[] { "帮我做", "做一个", "开发", "制作", "搭建", "写一个", "小软件" }))
            {
                verb = "做";
            }
            else if (ContainsAny(text, new string[] { "精准", "改写", "总结", "提炼" }))
            {
                verb = "精炼";
            }
            else if (ContainsAny(text, new string[] { "修复", "报错", "Bug", "bug", "解决" }))
            {
                verb = "解决";
            }
            else if (ContainsAny(text, new string[] { "优化", "改进", "升级", "完善" }))
            {
                verb = "优化";
            }

            // 2. Collect ordered high-signal modifier & noun tokens from the cleaned text
            string[] signalPatterns = new string[]
            {
                "透明", "吸附", "置顶", "自定义形状", "异形", "无限扩展", "分支", "延伸", "自动写入", "自动抓取",
                "精准发言", "精准表达", "精准需求", "口语精准", "一句话总结", "核心提炼", "核心总结",
                "防跑偏", "防聊偏", "多轮对话", "历史对话", "初始目标", "最初目标",
                "开源工具", "开源软件", "开源项目", "桌面贴纸", "贴纸软件", "贴纸", "便签", "记事本",
                "聊天窗口", "插件", "网站", "小软件", "工具", "界面", "功能", "脚本", "系统", "助手"
            };

            List<string> hits = new List<string>();
            foreach (string p in signalPatterns)
            {
                if (text.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    // Avoid redundant synonyms
                    if (p == "贴纸" && (hits.Contains("桌面贴纸") || hits.Contains("贴纸软件"))) continue;
                    if (p == "开源项目" && hits.Contains("开源软件")) continue;
                    if (p == "小软件" && hits.Contains("贴纸软件")) continue;
                    if (p == "工具" && hits.Contains("开源工具")) continue;
                    if (p == "聊偏" && hits.Contains("防跑偏")) continue;
                    hits.Add(p);
                }
            }

            // Special semantic normalization for high-frequency user intents
            if (text.IndexOf("聊歪", StringComparison.Ordinal) >= 0 || text.IndexOf("聊偏", StringComparison.Ordinal) >= 0 || text.IndexOf("忘了", StringComparison.Ordinal) >= 0)
            {
                if (!hits.Contains("防跑偏")) hits.Insert(0, "防跑偏");
            }
            if (text.IndexOf("形状", StringComparison.Ordinal) >= 0 && text.IndexOf("自定义", StringComparison.Ordinal) >= 0 && !hits.Contains("自定义形状"))
            {
                hits.Add("自定义形状");
            }
            if (text.IndexOf("口语", StringComparison.Ordinal) >= 0 && text.IndexOf("精准", StringComparison.Ordinal) >= 0 && !hits.Contains("口语精准"))
            {
                hits.Insert(0, "口语精准");
            }
            if ((text.IndexOf("总结", StringComparison.Ordinal) >= 0 || text.IndexOf("提炼", StringComparison.Ordinal) >= 0)
                && (text.IndexOf("十个字", StringComparison.Ordinal) >= 0 || text.IndexOf("一句话", StringComparison.Ordinal) >= 0 || text.IndexOf("核心", StringComparison.Ordinal) >= 0))
            {
                if (!hits.Contains("核心提炼")) hits.Add("核心提炼");
            }

            // Assemble compact ~10-char phrase from hits if we have rich domain matches
            if (hits.Count >= 2)
            {
                // Separate object nouns (placed at end) from modifiers (placed before noun)
                string mainObject = "";
                string[] objectCandidates = new string[] { "贴纸软件", "桌面贴纸", "贴纸", "便签", "开源工具", "开源软件", "开源项目", "小软件", "网站", "插件", "工具", "助手", "系统", "核心提炼" };
                foreach (string oc in objectCandidates)
                {
                    if (hits.Contains(oc))
                    {
                        mainObject = oc;
                        hits.Remove(oc);
                        break;
                    }
                }

                StringBuilder coreSb = new StringBuilder();
                if (!string.IsNullOrEmpty(verb) && !mainObject.StartsWith(verb))
                {
                    // Only prepend verb if it reads naturally and fits budget
                    if (verb == "找" || verb == "解决" || verb == "优化" || (verb == "做" && hits.Count <= 2))
                    {
                        coreSb.Append(verb);
                    }
                }

                int targetMax = 12;
                int objLen = mainObject.Length;
                foreach (string mod in hits)
                {
                    if (coreSb.Length + mod.Length + objLen <= targetMax)
                    {
                        coreSb.Append(mod);
                    }
                }
                coreSb.Append(mainObject);

                string candidate = CleanCoreOneLiner(coreSb.ToString());
                if (candidate.Length >= 6 && candidate.Length <= 14)
                {
                    return candidate;
                }
            }

            // 3. Generic fallback for ANY arbitrary topic: distill highest-information clause to ~10 chars
            List<string> clauses = SplitIntoClauses(text);
            string bestClause = "";
            int bestScore = -1;
            foreach (string c in clauses)
            {
                string cc = CleanClauseToRequirement(c);
                cc = StripWeakWordsForCore(cc);
                if (cc.Length < 4) continue;
                int score = cc.Length <= 14 ? 20 : 12;
                if (ContainsAny(cc, new string[] { "做", "开发", "实现", "解决", "找", "精准", "总结", "提炼", "支持", "生成", "优化", "修复" }))
                {
                    score += 10;
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    bestClause = cc;
                }
            }

            if (string.IsNullOrEmpty(bestClause))
            {
                bestClause = StripWeakWordsForCore(text);
            }

            bestClause = CleanCoreOneLiner(bestClause);
            if (bestClause.Length > 12)
            {
                bestClause = bestClause.Substring(0, 12);
                bestClause = bestClause.TrimEnd('的', '了', '和', '与', '并', '或', '在', '把', '给', '到', '去', '来', '一', '个', '这', '那');
            }
            return string.IsNullOrEmpty(bestClause) ? "核心目标提炼" : bestClause;
        }

        private static string NormalizeRawSpeech(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Replace("\r\n", "\n").Replace("\r", "\n").Trim();

            // Remove common Chinese oral filler phrases
            string[] removePhrases = new string[]
            {
                "我现在有一个具体的要求，", "我现在有一个具体的要求",
                "我现在有一个需求，", "我现在有一个需求",
                "对的，但是我对这个东西不是很满意。", "对的，但是我对这个东西不是很满意",
                "这个非常好，基本的功能都有了。", "这个非常好，基本的功能都有了",
                "现在有个问题就是，", "现在有个问题就是",
                "那么针对我目前这个情况，", "针对我目前这个情况，",
                "怎么说呢，", "怎么说呢",
                "大概就是", "其实就是", "就是说",
                "由我来", "可以让我", "让我", "你帮我", "帮我",
                "这样的一个", "这样的一", "那样的", "这样的", "这个东西",
                "的话，", "之类的"
            };

            foreach (string p in removePhrases)
            {
                s = s.Replace(p, "");
            }

            // Natural spoken-to-written normalizations
            s = s.Replace("写进去", "写入");
            s = s.Replace("我跟你聊天的这个窗口的上面", "当前聊天窗口上方");
            s = s.Replace("我跟你聊天的这个窗口", "当前聊天窗口");
            s = s.Replace("跟你聊天", "AI 聊天");
            s = s.Replace("自动化把", "自动将").Replace("自动化将", "自动将").Replace("自动化", "自动");
            s = s.Replace("可以是透明的", "支持透明显示").Replace("是透明的", "支持透明显示");
            s = s.Replace("像电脑贴纸的记事本贴纸", "桌面贴纸记事本软件");
            s = s.Replace("像电脑贴纸的记事本", "桌面贴纸记事本");
            s = s.Replace("另外一张", "新的一张");

            s = Regex.Replace(s, @"(然后|就是|那么|其实|所以|但是|而且)[，,\s]*", "，");
            s = Regex.Replace(s, @"另外[，,]", "，");
            s = Regex.Replace(s, @"[，,]{2,}", "，");
            s = Regex.Replace(s, @"[。\.]{2,}", "。");
            s = Regex.Replace(s, @"\s+", " ");
            return s.Trim('，', '。', '、', ' ');
        }

        private static List<string> SplitIntoClauses(string text)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrWhiteSpace(text)) return list;

            string[] parts = Regex.Split(text, @"[。！？!?；;\n]+");
            foreach (string part in parts)
            {
                string trimmed = part.Trim('，', '、', ' ');
                if (string.IsNullOrEmpty(trimmed)) continue;

                if (trimmed.Length > 34)
                {
                    string[] sub = trimmed.Split(new char[] { '，', ',' }, StringSplitOptions.RemoveEmptyEntries);
                    StringBuilder buf = new StringBuilder();
                    foreach (string sp in sub)
                    {
                        string t = sp.Trim();
                        if (t.Length == 0) continue;
                        if (buf.Length > 0 && (buf.Length + t.Length > 26))
                        {
                            list.Add(buf.ToString());
                            buf.Length = 0;
                        }
                        if (buf.Length > 0) buf.Append("，");
                        buf.Append(t);
                    }
                    if (buf.Length > 0) list.Add(buf.ToString());
                }
                else
                {
                    list.Add(trimmed);
                }
            }
            return list;
        }

        private static string CleanClauseToRequirement(string clause)
        {
            string s = (clause ?? "").Trim('，', '。', '？', '！', '?', '!', ' ');

            // Strip leading spoken subjects/hedges
            string[] leadStrips = new string[]
            {
                "我现在需要有一个", "我现在需要", "我需要再", "我需要", "我要", "我想",
                "我是用", "我是", "我在跟你", "我跟你", "我都", "我",
                "这个贴纸还可以", "这个贴纸可以", "这个贴纸的", "这个贴纸", "当把", "当我把",
                "现在有没有人做了一些", "有没有人做了一些", "现在有没有", "有没有"
            };
            foreach (string ls in leadStrips)
            {
                if (s.StartsWith(ls) && s.Length > ls.Length + 3)
                {
                    s = s.Substring(ls.Length).Trim();
                }
            }

            // Clean trailing spoken particles
            s = Regex.Replace(s, @"(出来|进去|一下就行|就行|了呢|的呢|吗|呢|吧|啊|呀|啦|哦)+$", "");
            s = s.Replace("把这个", "将").Replace("把", "将");
            s = s.Replace("一个小软件", "小软件").Replace("一个", "");
            s = s.Replace("也好，", "、").Replace("也好", "");
            s = s.Replace("我需要可以", "支持").Replace("可以自己这样", "支持").Replace("可以", "支持");
            s = s.Replace("去精准我的发言", "精准优化口语发言").Replace("将发言精准成清晰的描述的要求", "转化为清晰的需求描述");
            s = s.Replace("开源项目或开源软件，我可以去解决", "寻找解决该问题的开源项目或开源软件");
            s = Regex.Replace(s, @"，+", "，");
            return s.Trim('，', '、', ' ');
        }

        private static string PolishRequirementLine(string line, bool isGoal)
        {
            string s = (line ?? "").Trim('，', '。', '；', ' ');
            if (isGoal && !ContainsAny(s, new string[] { "开发", "制作", "实现", "寻找", "解决", "优化", "支持", "提供", "配置", "翻译", "写作", "获取" }))
            {
                if (s.IndexOf("开源", StringComparison.Ordinal) >= 0) s = "寻找" + s;
                else if (s.EndsWith("软件") || s.EndsWith("贴纸") || s.EndsWith("工具") || s.EndsWith("网站") || s.EndsWith("插件")) s = "开发" + s;
            }
            return s;
        }

        private static bool IsPureFillerClause(string s)
        {
            string[] fillers = new string[] { "对的", "好的", "可以", "没问题", "非常满意", "不错", "就这样" };
            foreach (string f in fillers)
            {
                if (string.Equals(s, f, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private static string StripWeakWordsForCore(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string r = Regex.Replace(s, @"(现在|目前|非常|比较|具体|可以|能够|需要|想要|一下|这个|那个|这些|那些|以及|并且|然后|就是|其实|里面|上面|下面|进行|实现一个|做一个|帮我)", "");
            r = Regex.Replace(r, @"[，。！？、；：""''（）\(\)\s]+", "");
            return r;
        }

        public static bool IsCleanChineseSummary(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return false;
            string s = title.Trim();
            if (s.Length < 4 || s.Length > 20) return false;
            int cjkCount = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch >= 0x4E00 && ch <= 0x9FFF) cjkCount++;
            }
            return cjkCount >= 4;
        }

        public static string TrimToTenCharCore(string title)
        {
            string s = CleanCoreOneLiner(title);
            if (s.Length > 14)
            {
                s = s.Substring(0, 13).TrimEnd('的', '了', '和', '与', '在', '及');
            }
            return s;
        }

        private static string CleanCoreOneLiner(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            string r = s.Trim();
            r = r.Replace("\r", "").Replace("\n", "");
            r = r.Trim('"', '\'', '“', '”', '「', '」', '《', '》', '。', '！', '!', '，', ',', ' ');
            if (r.Length > 16)
            {
                r = r.Substring(0, 14).TrimEnd('的', '了', '和', '与', '在', '把');
            }
            return r;
        }

        private static string ExtractTitleFromRefined(string refined, string fallbackRaw)
        {
            Match m = Regex.Match(refined ?? "", @"【[^】]*目标[^】]*】\s*([^\r\n]+)");
            if (m.Success)
            {
                return GoalExtractor.MakeConciseTitle(m.Groups[1].Value, 18);
            }
            return GoalExtractor.MakeConciseTitle(string.IsNullOrEmpty(refined) ? fallbackRaw : refined, 18);
        }

        private static bool ContainsAny(string text, string[] keywords)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (string k in keywords)
            {
                if (text.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        private static void AddUnique(List<string> list, string item)
        {
            foreach (string existing in list)
            {
                if (string.Equals(existing, item, StringComparison.OrdinalIgnoreCase)) return;
            }
            list.Add(item);
        }

        // --- OpenAI-Compatible API Client (DeepSeek / Qwen / OpenAI / Ollama / SiliconFlow) ---

        private static bool TryCallOpenAiCompatible(
            string apiUrl,
            string apiKey,
            string model,
            string systemPrompt,
            string userText,
            out string output,
            out string error)
        {
            output = "";
            error = "";
            try
            {
                // Enable TLS 1.2 on .NET Framework 4.x
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(apiUrl.Trim());
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.Timeout = 18000;
                req.ReadWriteTimeout = 18000;
                if (!string.IsNullOrWhiteSpace(apiKey))
                {
                    req.Headers["Authorization"] = "Bearer " + apiKey.Trim();
                }

                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["model"] = string.IsNullOrWhiteSpace(model) ? "deepseek-chat" : model.Trim();
                payload["temperature"] = 0.2;
                payload["messages"] = new object[]
                {
                    new Dictionary<string, object> { { "role", "system" }, { "content", systemPrompt } },
                    new Dictionary<string, object> { { "role", "user" }, { "content", userText } }
                };

                JavaScriptSerializer serializer = new JavaScriptSerializer();
                string jsonBody = serializer.Serialize(payload);
                byte[] bytes = Encoding.UTF8.GetBytes(jsonBody);
                req.ContentLength = bytes.Length;

                using (Stream reqStream = req.GetRequestStream())
                {
                    reqStream.Write(bytes, 0, bytes.Length);
                }

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream respStream = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(respStream, Encoding.UTF8))
                {
                    string respText = sr.ReadToEnd();
                    Dictionary<string, object> root = serializer.Deserialize<Dictionary<string, object>>(respText);
                    object choicesObj;
                    if (root != null && root.TryGetValue("choices", out choicesObj))
                    {
                        System.Collections.IList choices = choicesObj as System.Collections.IList;
                        if (choices != null && choices.Count > 0)
                        {
                            Dictionary<string, object> first = choices[0] as Dictionary<string, object>;
                            object msgObj;
                            if (first != null && first.TryGetValue("message", out msgObj))
                            {
                                Dictionary<string, object> msg = msgObj as Dictionary<string, object>;
                                object contentObj;
                                if (msg != null && msg.TryGetValue("content", out contentObj) && contentObj != null)
                                {
                                    output = Convert.ToString(contentObj).Trim();
                                    return !string.IsNullOrEmpty(output);
                                }
                            }
                        }
                    }
                }
                error = "返回内容为空";
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
