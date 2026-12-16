using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace ChatStickies
{
    public static class StorageService
    {
        private static readonly object SyncLock = new object();

        public static string GetDataDir()
        {
            string exeDir = "";
            try
            {
                string loc = System.Reflection.Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(loc))
                {
                    exeDir = Path.GetDirectoryName(loc);
                }
            }
            catch { }

            if (string.IsNullOrEmpty(exeDir))
            {
                exeDir = AppDomain.CurrentDomain.BaseDirectory;
            }

            string dataDir = Path.Combine(exeDir, "data");
            try
            {
                if (!Directory.Exists(dataDir))
                {
                    Directory.CreateDirectory(dataDir);
                }
                return dataDir;
            }
            catch
            {
                string appData = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ChatStickies");
                if (!Directory.Exists(appData))
                {
                    Directory.CreateDirectory(appData);
                }
                return appData;
            }
        }

        public static string GetDataFilePath()
        {
            return Path.Combine(GetDataDir(), "stickies_state.json");
        }

        public static AppState Load()
        {
            lock (SyncLock)
            {
                string path = GetDataFilePath();
                if (!File.Exists(path))
                {
                    return CreateDefaultState();
                }

                try
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    JavaScriptSerializer serializer = new JavaScriptSerializer();
                    serializer.MaxJsonLength = 16 * 1024 * 1024;
                    AppState state = serializer.Deserialize<AppState>(json);
                    if (state == null)
                    {
                        return CreateDefaultState();
                    }
                    if (state.Notes == null)
                    {
                        state.Notes = new System.Collections.Generic.List<StickyNoteData>();
                    }
                    if (state.CustomShapes == null)
                    {
                        state.CustomShapes = new System.Collections.Generic.List<CustomShapeDef>();
                    }
                    // Upgrade older saved states cleanly to default PureTransparentMode & 24pt font
                    if (state.DefaultCoreFontSize <= 0)
                    {
                        state.DefaultCoreFontSize = 24;
                        state.PureTransparentMode = true;
                    }
                    if (string.IsNullOrEmpty(state.CoreTextColorHex))
                    {
                        state.CoreTextColorHex = "AUTO";
                    }
                    if (string.IsNullOrEmpty(state.RootDefaultShapeId)) state.RootDefaultShapeId = "sticky_fold";
                    if (string.IsNullOrEmpty(state.RootDefaultColorHex)) state.RootDefaultColorHex = "#FFF3A8";
                    if (string.IsNullOrEmpty(state.RootDefaultTextColorHex)) state.RootDefaultTextColorHex = state.CoreTextColorHex;
                    if (state.RootDefaultFontSize <= 0) state.RootDefaultFontSize = state.DefaultCoreFontSize;
                    if (state.RootDefaultOpacity <= 0) state.RootDefaultOpacity = 0.70;

                    if (string.IsNullOrEmpty(state.BranchDefaultShapeId)) state.BranchDefaultShapeId = "speech_bubble";
                    if (string.IsNullOrEmpty(state.BranchDefaultColorHex)) state.BranchDefaultColorHex = "#C8F7DC";
                    if (string.IsNullOrEmpty(state.BranchDefaultTextColorHex)) state.BranchDefaultTextColorHex = "#1D4ED8";
                    if (state.BranchDefaultFontSize <= 0) state.BranchDefaultFontSize = Math.Max(16, state.DefaultCoreFontSize - 4);
                    if (state.BranchDefaultOpacity <= 0) state.BranchDefaultOpacity = 0.70;

                    foreach (StickyNoteData n in state.Notes)
                    {
                        if (n.CoreFontSize <= 0)
                        {
                            n.CoreFontSize = n.IsGoalRoot ? state.RootDefaultFontSize : state.BranchDefaultFontSize;
                        }
                        if (string.IsNullOrEmpty(n.TextColorHex))
                        {
                            n.TextColorHex = n.IsGoalRoot ? state.RootDefaultTextColorHex : state.BranchDefaultTextColorHex;
                        }
                    }
                    if (state.Notes.Count == 0)
                    {
                        state.Notes.Add(CreateWelcomeRootNote());
                    }
                    return state;
                }
                catch
                {
                    return CreateDefaultState();
                }
            }
        }

        public static void Save(AppState state)
        {
            if (state == null) return;
            lock (SyncLock)
            {
                try
                {
                    string path = GetDataFilePath();
                    JavaScriptSerializer serializer = new JavaScriptSerializer();
                    serializer.MaxJsonLength = 16 * 1024 * 1024;
                    string json = serializer.Serialize(state);
                    File.WriteAllText(path, json, Encoding.UTF8);
                }
                catch
                {
                    // Ignore transient IO failures during rapid drag updates
                }
            }
        }

        public static AppState CreateDefaultState()
        {
            AppState state = new AppState();
            state.Notes.Add(CreateWelcomeRootNote());
            return state;
        }

        public static StickyNoteData CreateWelcomeRootNote()
        {
            StickyNoteData root = new StickyNoteData();
            root.IsGoalRoot = true;
            root.Title = "";
            root.Content = "";
            root.Width = 286;
            root.Height = 236;
            root.OffsetX = 40;
            root.OffsetY = 64;
            root.HasDockOffset = false;
            root.ShapeId = "sticky_fold";
            root.ColorHex = "#FFF3A8";
            root.Opacity = 0.86;
            return root;
        }
    }
}
