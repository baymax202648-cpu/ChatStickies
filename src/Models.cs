using System;
using System.Collections.Generic;

namespace ChatStickies
{
    public class StickyNoteData
    {
        public string Id { get; set; }
        public string ParentId { get; set; }
        public bool IsGoalRoot { get; set; }
        public string Title { get; set; }
        public string Content { get; set; }
        public string Status { get; set; } // "active", "done", "parked"
        public double X { get; set; }
        public double Y { get; set; }
        public double OffsetX { get; set; }
        public double OffsetY { get; set; }
        public bool HasDockOffset { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public string ShapeId { get; set; }
        public string ColorHex { get; set; }
        public double Opacity { get; set; }
        public bool ChildrenCollapsed { get; set; }
        public string ConversationId { get; set; }
        public string CreatedAt { get; set; }
        public int RefineStage { get; set; } // 0=empty, 1=raw, 2=refined, 3=core(~10 chars)
        public string RawText { get; set; }
        public string RefinedText { get; set; }
        public string CoreSummary { get; set; }
        public double CoreFontSize { get; set; }
        public string TextColorHex { get; set; }

        public StickyNoteData()
        {
            Id = Guid.NewGuid().ToString("N").Substring(0, 10);
            ParentId = "";
            IsGoalRoot = false;
            Title = "";
            Content = "";
            Status = "active";
            X = 120;
            Y = 120;
            OffsetX = 40;
            OffsetY = 60;
            HasDockOffset = false;
            Width = 268;
            Height = 228;
            ShapeId = "sticky_fold";
            ColorHex = "#FFF3A8";
            Opacity = 0.86;
            ChildrenCollapsed = false;
            ConversationId = "";
            CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            RefineStage = 0;
            RawText = "";
            RefinedText = "";
            CoreSummary = "";
            CoreFontSize = 24;
            TextColorHex = "AUTO";
        }
    }

    public class CustomShapeDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string PathData { get; set; } // Normalized 0..100 coordinate space
        public double PadLeft { get; set; }
        public double PadTop { get; set; }
        public double PadRight { get; set; }
        public double PadBottom { get; set; }
        public bool IsBuiltIn { get; set; }

        public CustomShapeDef()
        {
            Id = "custom_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            Name = "自定义形状";
            PathData = "M 6,0 L 94,0 Q 100,0 100,6 L 100,94 Q 100,100 94,100 L 6,100 Q 0,100 0,94 L 0,6 Q 0,0 6,0 Z";
            PadLeft = 18;
            PadTop = 16;
            PadRight = 18;
            PadBottom = 18;
            IsBuiltIn = false;
        }
    }

    public class AppState
    {
        public List<StickyNoteData> Notes { get; set; }
        public List<CustomShapeDef> CustomShapes { get; set; }
        public string DockedProcessName { get; set; }
        public string DockedWindowTitle { get; set; }
        public bool DockEnabled { get; set; }
        public bool ShowConnectors { get; set; }
        public bool MoveSubtreeTogether { get; set; }
        public bool AlwaysOnTop { get; set; }
        public bool PureTransparentMode { get; set; }
        public double DefaultCoreFontSize { get; set; }
        public string CoreTextColorHex { get; set; }
        // Separate defaults for Root (初始目标) vs Branch (分支目标)
        public string RootDefaultShapeId { get; set; }
        public string RootDefaultColorHex { get; set; }
        public string RootDefaultTextColorHex { get; set; }
        public double RootDefaultFontSize { get; set; }
        public double RootDefaultOpacity { get; set; }
        public string BranchDefaultShapeId { get; set; }
        public string BranchDefaultColorHex { get; set; }
        public string BranchDefaultTextColorHex { get; set; }
        public double BranchDefaultFontSize { get; set; }
        public double BranchDefaultOpacity { get; set; }
        public bool UseAiApi { get; set; }
        public string AiApiUrl { get; set; }
        public string AiApiKey { get; set; }
        public string AiModel { get; set; }

        public AppState()
        {
            Notes = new List<StickyNoteData>();
            CustomShapes = new List<CustomShapeDef>();
            DockedProcessName = "Antigravity";
            DockedWindowTitle = "";
            DockEnabled = true;
            ShowConnectors = true;
            MoveSubtreeTogether = true;
            AlwaysOnTop = true;
            PureTransparentMode = true;
            DefaultCoreFontSize = 24;
            CoreTextColorHex = "AUTO";
            RootDefaultShapeId = "sticky_fold";
            RootDefaultColorHex = "#FFF3A8";
            RootDefaultTextColorHex = "AUTO";
            RootDefaultFontSize = 26;
            RootDefaultOpacity = 0.70;
            BranchDefaultShapeId = "speech_bubble";
            BranchDefaultColorHex = "#C8F7DC";
            BranchDefaultTextColorHex = "#1D4ED8";
            BranchDefaultFontSize = 20;
            BranchDefaultOpacity = 0.70;
            UseAiApi = false;
            AiApiUrl = "https://api.deepseek.com/v1/chat/completions";
            AiApiKey = "";
            AiModel = "deepseek-chat";
        }
    }

    public class ConversationGoalInfo
    {
        public string ConversationId { get; set; }
        public string FirstGoalTitle { get; set; }
        public string FirstGoalFull { get; set; }
        public string LatestTopicTitle { get; set; }
        public string LatestTopicFull { get; set; }
        public DateTime LastUpdated { get; set; }
        public int TurnCount { get; set; }

        public ConversationGoalInfo()
        {
            ConversationId = "";
            FirstGoalTitle = "";
            FirstGoalFull = "";
            LatestTopicTitle = "";
            LatestTopicFull = "";
            LastUpdated = DateTime.MinValue;
            TurnCount = 0;
        }
    }

    public class WindowTargetInfo
    {
        public IntPtr Handle { get; set; }
        public string ProcessName { get; set; }
        public string Title { get; set; }

        public string DisplayLabel
        {
            get
            {
                string shortTitle = Title ?? "";
                if (shortTitle.Length > 42)
                {
                    shortTitle = shortTitle.Substring(0, 42) + "...";
                }
                return string.Format("[{0}] {1}", ProcessName, shortTitle);
            }
        }
    }
}
