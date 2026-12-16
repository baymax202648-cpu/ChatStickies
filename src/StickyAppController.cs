using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace ChatStickies
{
    public class StickyAppController
    {
        public AppState State { get; private set; }
        private readonly Dictionary<string, StickyNoteWindow> _windows = new Dictionary<string, StickyNoteWindow>();
        private readonly ConnectorOverlayWindow _connectorOverlay;
        private readonly DispatcherTimer _dockTimer;
        private readonly DispatcherTimer _syncTimer;
        private readonly DispatcherTimer _saveTimer;
        private Forms.NotifyIcon _trayIcon;

        private IntPtr _dockedHwnd = IntPtr.Zero;
        private Rect _lastDockedBounds = Rect.Empty;
        private bool _allHiddenByUser = false;
        private bool _hiddenBecauseMinimized = false;
        private bool _isExiting = false;

        // Live conversation tracking state
        private List<RemoteConversationInfo> _knownConversations = new List<RemoteConversationInfo>();
        private bool _isRefreshingRemoteList = false;
        private string _activeConversationId = "";
        private string _lastObservedWindowTitle = "";

        private static readonly string[] BranchColors = new string[]
        {
            "#C8F7DC", // 薄荷青
            "#CBE8FF", // 天空蓝
            "#E6D8FF", // 薰衣草紫
            "#FFD6E7", // 樱花粉
            "#FFE0B5", // 杏桃橙
            "#FFF3A8"  // 暖黄
        };

        public string ActiveConversationId
        {
            get { return _activeConversationId; }
        }

        public StickyAppController()
        {
            State = StorageService.Load();
            _knownConversations = ConversationServiceClient.LoadCachedList();
            _connectorOverlay = new ConnectorOverlayWindow();

            _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
            _saveTimer.Tick += delegate
            {
                _saveTimer.Stop();
                StorageService.Save(State);
            };

            _dockTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
            _dockTimer.Tick += DockTimer_Tick;

            _syncTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
            _syncTimer.Tick += delegate { RefreshRemoteConversationsAsync(false); };
        }

        public void Start()
        {
            InitTrayIcon();
            ResolveDockTarget();

            // Fetch initial live conversation list synchronously once on startup (fast localhost call)
            List<RemoteConversationInfo> liveList;
            if (ConversationServiceClient.TryListConversations(out liveList))
            {
                _knownConversations = liveList;
                PruneDeletedConversationNotes(liveList);
            }
            else
            {
                PruneDeletedConversationNotesByDisk();
            }

            _connectorOverlay.Show();

            foreach (StickyNoteData note in State.Notes)
            {
                CreateAndShowNoteWindow(note);
            }

            // Detect current active Antigravity conversation and default straight into "核心"!
            string initialWinTitle = (_dockedHwnd != IntPtr.Zero && IsDockedToAntigravity())
                ? Win32Helper.GetTitle(_dockedHwnd)
                : "";
            _lastObservedWindowTitle = initialWinTitle;

            DetectAndSwitchConversationForWindowTitle(initialWinTitle, true);

            PlaceUnpositionedNotesOnTarget();
            RefreshVisibilityAndTree();
            RedrawConnectors();

            _dockTimer.Start();
            _syncTimer.Start();
        }

        public bool IsDockedToAntigravity()
        {
            return State.DockEnabled
                && !string.IsNullOrEmpty(State.DockedProcessName)
                && State.DockedProcessName.IndexOf("Antigravity", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void InitTrayIcon()
        {
            _trayIcon = new Forms.NotifyIcon();
            _trayIcon.Icon = CreateStickyNoteIcon();
            _trayIcon.Text = "ChatStickies 对话锚点贴纸（自动跟随对话条 · 默认显示核心）";
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate
            {
                Application.Current.Dispatcher.BeginInvoke(new Action(ToggleShowHideAll));
            };

            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
            menu.Items.Add("👁 显示 / 隐藏全部贴纸", null, delegate
            {
                Application.Current.Dispatcher.BeginInvoke(new Action(ToggleShowHideAll));
            });
            menu.Items.Add("✨ 切换纯净透明大字模式", null, delegate
            {
                Application.Current.Dispatcher.BeginInvoke(new Action(TogglePureTransparentMode));
            });
            menu.Items.Add("🔄 重新同步当前对话核心", null, delegate
            {
                Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                {
                    RefreshRemoteConversationsAsync(true);
                }));
            });
            menu.Items.Add("🧲 重新吸附并归位到聊天窗口", null, delegate
            {
                Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                {
                    ResolveDockTarget();
                    ResetPositionsToDockedWindow();
                }));
            });
            menu.Items.Add("✏️ 自定义贴纸形状编辑器", null, delegate
            {
                Application.Current.Dispatcher.BeginInvoke(new Action(delegate { OpenCustomShapeEditor(""); }));
            });
            menu.Items.Add("🤖 AI 精炼接口设置（可选）", null, delegate
            {
                Application.Current.Dispatcher.BeginInvoke(new Action(OpenAiSettings));
            });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出 ChatStickies", null, delegate
            {
                Application.Current.Dispatcher.BeginInvoke(new Action(ExitApp));
            });
            _trayIcon.ContextMenuStrip = menu;
        }

        private Icon CreateStickyNoteIcon()
        {
            Bitmap bmp = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                GraphicsPath path = new GraphicsPath();
                path.AddPolygon(new System.Drawing.Point[]
                {
                    new System.Drawing.Point(4, 3),
                    new System.Drawing.Point(22, 3),
                    new System.Drawing.Point(28, 9),
                    new System.Drawing.Point(28, 29),
                    new System.Drawing.Point(4, 29)
                });
                using (SolidBrush br = new SolidBrush(Color.FromArgb(255, 250, 224, 110)))
                {
                    g.FillPath(br, path);
                }
                using (Pen pen = new Pen(Color.FromArgb(255, 196, 154, 32), 1.8f))
                {
                    g.DrawPath(pen, path);
                }
                System.Drawing.Point[] fold = new System.Drawing.Point[]
                {
                    new System.Drawing.Point(22, 3),
                    new System.Drawing.Point(28, 9),
                    new System.Drawing.Point(22, 9)
                };
                using (SolidBrush foldBr = new SolidBrush(Color.FromArgb(255, 226, 185, 62)))
                {
                    g.FillPolygon(foldBr, fold);
                }
                using (Pen linePen = new Pen(Color.FromArgb(200, 60, 65, 80), 2f))
                {
                    g.DrawLine(linePen, 9, 13, 21, 13);
                    g.DrawLine(linePen, 9, 19, 23, 19);
                    g.DrawLine(linePen, 9, 24, 18, 24);
                }
            }
            return Icon.FromHandle(bmp.GetHicon());
        }

        private void CreateAndShowNoteWindow(StickyNoteData note)
        {
            if (_windows.ContainsKey(note.Id)) return;
            StickyNoteWindow win = new StickyNoteWindow(note, this);
            _windows[note.Id] = win;
            win.Show();
        }

        private void ResolveDockTarget()
        {
            WindowTargetInfo best = Win32Helper.FindBestWindow(State.DockedProcessName, State.DockedWindowTitle);
            if (best != null)
            {
                _dockedHwnd = best.Handle;
                State.DockedProcessName = best.ProcessName;
                State.DockedWindowTitle = best.Title;
                double sx, sy;
                Win32Helper.GetSystemDpiScale(out sx, out sy);
                Rect bounds;
                if (Win32Helper.TryGetWindowBoundsDip(_dockedHwnd, sx, sy, out bounds))
                {
                    _lastDockedBounds = bounds;
                }
            }
            else
            {
                _dockedHwnd = IntPtr.Zero;
            }
        }

        // --- Live Conversation Auto-Detection, Switching & Deleted-Conversation Cleanup ---

        private void RefreshRemoteConversationsAsync(bool forceResyncCurrent)
        {
            if (_isExiting || _isRefreshingRemoteList) return;
            _isRefreshingRemoteList = true;

            ThreadPool.QueueUserWorkItem(delegate
            {
                List<RemoteConversationInfo> liveList;
                bool ok = ConversationServiceClient.TryListConversations(out liveList);

                Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                {
                    _isRefreshingRemoteList = false;
                    if (_isExiting) return;

                    if (ok)
                    {
                        _knownConversations = liveList;
                        bool pruned = PruneDeletedConversationNotes(liveList);

                        if (forceResyncCurrent || pruned)
                        {
                            string curTitle = (_dockedHwnd != IntPtr.Zero && IsDockedToAntigravity())
                                ? Win32Helper.GetTitle(_dockedHwnd)
                                : _lastObservedWindowTitle;
                            DetectAndSwitchConversationForWindowTitle(curTitle, forceResyncCurrent);
                        }
                        else
                        {
                            // Also check if active empty conversation just received its first user message!
                            CheckActiveConversationFirstTurnArrived();
                        }
                    }
                    else
                    {
                        PruneDeletedConversationNotesByDisk();
                        CheckActiveConversationFirstTurnArrived();
                    }
                }));
            });
        }

        private void DetectAndSwitchConversationForWindowTitle(string windowTitle, bool forceDefaultCore)
        {
            string cleanTitle = ConversationServiceClient.CleanWindowTitle(windowTitle);
            ConversationServiceClient.LogSync("Detect windowTitle=[" + windowTitle + "] clean=[" + cleanTitle + "] knownCount=" + _knownConversations.Count);

            // Layer 1 & 2: Match against live / cached ConversationService index
            RemoteConversationInfo matched = ConversationServiceClient.MatchByWindowTitle(windowTitle, _knownConversations);
            if (matched != null)
            {
                ConversationServiceClient.LogSync("Matched via index: " + matched.Id + " => " + matched.DisplayTitle);
                SwitchActiveConversation(matched.Id, matched.DisplayTitle, forceDefaultCore);
                return;
            }

            // If env vars are available, refresh live index asynchronously in case this is a brand-new conversation
            if (!string.IsNullOrWhiteSpace(cleanTitle)
                && !string.Equals(cleanTitle, "Antigravity", StringComparison.OrdinalIgnoreCase)
                && !_isRefreshingRemoteList
                && ConversationServiceClient.IsConfigured())
            {
                RefreshRemoteConversationsAsync(true);
            }

            // Layer 3: Offline keyword match against local brain transcripts (works even when launched from Explorer!)
            if (!string.IsNullOrWhiteSpace(cleanTitle)
                && !string.Equals(cleanTitle, "Antigravity", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(cleanTitle, "New Conversation", StringComparison.OrdinalIgnoreCase))
            {
                ConversationGoalInfo offlineMatch = GoalExtractor.MatchConversationByTitleOffline(cleanTitle);
                if (offlineMatch != null && !string.IsNullOrWhiteSpace(offlineMatch.ConversationId))
                {
                    ConversationServiceClient.LogSync("Matched via offline transcript: " + offlineMatch.ConversationId);
                    // Cache this learned mapping!
                    RemoteConversationInfo learned = new RemoteConversationInfo
                    {
                        Id = offlineMatch.ConversationId,
                        Title = cleanTitle,
                        Summary = cleanTitle
                    };
                    _knownConversations.Add(learned);
                    ConversationServiceClient.SaveCachedListPublic(_knownConversations);
                    SwitchActiveConversation(offlineMatch.ConversationId, cleanTitle, forceDefaultCore);
                    return;
                }

                // Layer 4: Title-keyed workspace fallback so switching conversation NEVER looks stuck!
                string pseudoId = "title:" + cleanTitle;
                ConversationServiceClient.LogSync("Fallback to title workspace: " + pseudoId);
                SwitchActiveConversation(pseudoId, cleanTitle, forceDefaultCore);
                return;
            }

            // Startup fallback if window title was generic "Antigravity"
            if (string.IsNullOrEmpty(_activeConversationId))
            {
                ConversationGoalInfo latest = GoalExtractor.GetLatestConversationGoal();
                if (latest != null && !string.IsNullOrWhiteSpace(latest.ConversationId))
                {
                    SwitchActiveConversation(latest.ConversationId, latest.FirstGoalTitle, true);
                }
            }
        }

        public void SwitchActiveConversation(string convId, string displayTitle, bool forceDefaultCore)
        {
            if (string.IsNullOrWhiteSpace(convId)) return;

            bool isConversationChanged = !string.Equals(_activeConversationId, convId, StringComparison.OrdinalIgnoreCase);
            _activeConversationId = convId;

            // Grab style/position template from previous active root so switching feels rock-steady (no jumping!)
            StickyNoteData templateRoot = FindAnyRootStyleTemplate();

            // Migrate a legacy unbound blank root note if one exists from older version
            StickyNoteData root = FindRootNoteForConversation(convId);
            if (root == null)
            {
                StickyNoteData legacyUnbound = FindLegacyUnboundRootNote();
                if (legacyUnbound != null && string.IsNullOrWhiteSpace(legacyUnbound.RawText) && string.IsNullOrWhiteSpace(legacyUnbound.Content))
                {
                    root = legacyUnbound;
                    root.ConversationId = convId;
                }
            }

            if (root == null)
            {
                root = new StickyNoteData();
                root.IsGoalRoot = true;
                root.ConversationId = convId;

                if (templateRoot != null)
                {
                    root.Width = templateRoot.Width;
                    root.Height = templateRoot.Height;
                    root.ShapeId = !string.IsNullOrEmpty(State.RootDefaultShapeId) ? State.RootDefaultShapeId : templateRoot.ShapeId;
                    root.ColorHex = !string.IsNullOrEmpty(State.RootDefaultColorHex) ? State.RootDefaultColorHex : templateRoot.ColorHex;
                    root.TextColorHex = !string.IsNullOrEmpty(State.RootDefaultTextColorHex) ? State.RootDefaultTextColorHex : templateRoot.TextColorHex;
                    root.Opacity = State.RootDefaultOpacity >= 0 ? State.RootDefaultOpacity : templateRoot.Opacity;
                    root.CoreFontSize = State.RootDefaultFontSize > 0 ? State.RootDefaultFontSize : 26;
                    root.X = templateRoot.X;
                    root.Y = templateRoot.Y;
                    root.OffsetX = templateRoot.OffsetX;
                    root.OffsetY = templateRoot.OffsetY;
                    root.HasDockOffset = templateRoot.HasDockOffset;
                }
                else
                {
                    Rect target = GetCurrentDockBoundsOrWorkArea();
                    root.Width = 340;
                    root.Height = 180;
                    root.ShapeId = !string.IsNullOrEmpty(State.RootDefaultShapeId) ? State.RootDefaultShapeId : "sticky_fold";
                    root.ColorHex = !string.IsNullOrEmpty(State.RootDefaultColorHex) ? State.RootDefaultColorHex : "#FFF3A8";
                    root.TextColorHex = !string.IsNullOrEmpty(State.RootDefaultTextColorHex) ? State.RootDefaultTextColorHex : "AUTO";
                    root.Opacity = State.RootDefaultOpacity >= 0 ? State.RootDefaultOpacity : 0.70;
                    root.CoreFontSize = State.RootDefaultFontSize > 0 ? State.RootDefaultFontSize : 26;
                    root.X = ClampX(target.Left + (target.Width - root.Width) / 2.0, root.Width);
                    root.Y = ClampY(target.Top + 42, root.Height);
                    root.OffsetX = root.X - target.Left;
                    root.OffsetY = root.Y - target.Top;
                    root.HasDockOffset = true;
                }

                State.Notes.Add(root);
                CreateAndShowNoteWindow(root);
            }
            else if (!_windows.ContainsKey(root.Id))
            {
                CreateAndShowNoteWindow(root);
            }

            // Populate or refresh first-turn initial goal -> Raw, Refined, and Core!
            PopulateConversationRootGoal(root, convId, displayTitle, forceDefaultCore || isConversationChanged);

            RefreshVisibilityAndTree();
            RedrawConnectors();
            ScheduleSave();

            if (isConversationChanged && root != null)
            {
                StickyNoteWindow rootWin;
                if (_windows.TryGetValue(root.Id, out rootWin) && rootWin.Visibility == Visibility.Visible)
                {
                    rootWin.ShowToast("已切换对话核心");
                }
            }
        }

        private void PopulateConversationRootGoal(StickyNoteData root, string convId, string displayTitle, bool forceDefaultCore)
        {
            ConversationGoalInfo goal = GoalExtractor.GetConversationGoalById(convId);
            string firstTurn = (goal != null && !string.IsNullOrWhiteSpace(goal.FirstGoalFull))
                ? goal.FirstGoalFull.Trim()
                : "";

            bool needsDistill = false;
            if (!string.IsNullOrEmpty(firstTurn))
            {
                if (!string.Equals(root.RawText, firstTurn, StringComparison.Ordinal))
                {
                    root.RawText = firstTurn;
                    needsDistill = true;
                }
                if (string.IsNullOrWhiteSpace(root.RefinedText) || string.IsNullOrWhiteSpace(root.CoreSummary))
                {
                    needsDistill = true;
                }
            }
            else if (string.IsNullOrWhiteSpace(root.RawText) && !string.IsNullOrWhiteSpace(displayTitle))
            {
                // Fallback when a conversation has title metadata but no local transcript yet
                root.RawText = displayTitle;
                root.RefinedText = "【核心目标】" + displayTitle;
                root.CoreSummary = TextRefiner.SummarizeCoreLocally(displayTitle).Body;
            }

            if (needsDistill && !string.IsNullOrWhiteSpace(root.RawText))
            {
                // Instant local distillation first so switching conversations has ZERO lag!
                RefineResult localRefined = TextRefiner.RefineLocally(root.RawText);
                RefineResult localCore = TextRefiner.SummarizeCoreLocally(localRefined.Body);
                root.RefinedText = localRefined.Body;

                // If Antigravity already generated a clean concise Chinese summary title, prefer it for ultra-accurate 10-char core!
                if (!State.UseAiApi && TextRefiner.IsCleanChineseSummary(displayTitle))
                {
                    root.CoreSummary = TextRefiner.TrimToTenCharCore(displayTitle);
                }
                else
                {
                    root.CoreSummary = localCore.Body;
                }

                // Optional background AI upgrade if user configured an LLM API
                if (State.UseAiApi && !string.IsNullOrWhiteSpace(State.AiApiUrl) && !string.IsNullOrWhiteSpace(State.AiApiKey))
                {
                    string capturedConvId = convId;
                    string capturedRootId = root.Id;
                    string capturedRaw = root.RawText;

                    TextRefiner.RefineRequirementAsync(capturedRaw, State, delegate(RefineResult aiRef)
                    {
                        if (!aiRef.UsedAi) return;
                        TextRefiner.SummarizeCoreAsync(aiRef.Body, State, delegate(RefineResult aiCore)
                        {
                            Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                            {
                                StickyNoteData targetRoot = FindNoteData(capturedRootId);
                                if (targetRoot == null || !string.Equals(targetRoot.ConversationId, capturedConvId, StringComparison.OrdinalIgnoreCase)) return;
                                targetRoot.RefinedText = aiRef.Body;
                                if (!string.IsNullOrWhiteSpace(aiCore.Body)) targetRoot.CoreSummary = aiCore.Body;
                                if (targetRoot.RefineStage == 3)
                                {
                                    targetRoot.Title = targetRoot.CoreSummary;
                                    targetRoot.Content = targetRoot.CoreSummary;
                                }
                                else if (targetRoot.RefineStage == 2)
                                {
                                    targetRoot.Title = aiRef.Title;
                                    targetRoot.Content = targetRoot.RefinedText;
                                }
                                StickyNoteWindow w;
                                if (_windows.TryGetValue(targetRoot.Id, out w)) w.SyncFromData();
                                ScheduleSave();
                            }));
                        });
                    });
                }
            }

            // Always default to Stage 3 ("核心") when requested (startup or switching conversation bar!)
            if (forceDefaultCore && !string.IsNullOrWhiteSpace(root.CoreSummary))
            {
                root.RefineStage = 3;
                root.Title = root.CoreSummary;
                root.Content = root.CoreSummary;
            }
            else if (root.RefineStage == 3 && !string.IsNullOrWhiteSpace(root.CoreSummary))
            {
                root.Title = root.CoreSummary;
                root.Content = root.CoreSummary;
            }
            else if (root.RefineStage == 2 && !string.IsNullOrWhiteSpace(root.RefinedText))
            {
                root.Content = root.RefinedText;
            }
            else if (!string.IsNullOrWhiteSpace(root.RawText))
            {
                root.RefineStage = 3;
                if (string.IsNullOrWhiteSpace(root.CoreSummary))
                {
                    root.CoreSummary = TextRefiner.SummarizeCoreLocally(root.RawText).Body;
                }
                root.Title = root.CoreSummary;
                root.Content = root.CoreSummary;
            }
        }

        private void CheckActiveConversationFirstTurnArrived()
        {
            if (string.IsNullOrEmpty(_activeConversationId)) return;
            StickyNoteData root = FindRootNoteForConversation(_activeConversationId);
            if (root == null) return;

            ConversationGoalInfo goal = GoalExtractor.GetConversationGoalById(_activeConversationId);
            if (goal != null && !string.IsNullOrWhiteSpace(goal.FirstGoalFull))
            {
                if (string.IsNullOrWhiteSpace(root.RawText))
                {
                    PopulateConversationRootGoal(root, _activeConversationId, "", true);
                    RefreshVisibilityAndTree();
                    ScheduleSave();
                }
            }
        }

        private bool PruneDeletedConversationNotes(List<RemoteConversationInfo> liveList)
        {
            if (liveList == null) return false;
            HashSet<string> liveIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (RemoteConversationInfo c in liveList)
            {
                if (!string.IsNullOrWhiteSpace(c.Id)) liveIds.Add(c.Id);
            }

            List<string> toRemove = new List<string>();
            foreach (StickyNoteData note in State.Notes)
            {
                if (string.IsNullOrWhiteSpace(note.ConversationId)) continue;
                if (note.ConversationId.StartsWith("title:", StringComparison.OrdinalIgnoreCase)) continue;
                if (note.ConversationId.StartsWith("window:", StringComparison.OrdinalIgnoreCase)) continue;
                // Only remove if absent from Antigravity's live conversation list!
                if (!liveIds.Contains(note.ConversationId))
                {
                    toRemove.Add(note.Id);
                }
            }

            if (toRemove.Count == 0) return false;

            foreach (string id in toRemove)
            {
                RemoveSingleNoteInternal(id);
            }

            if (!string.IsNullOrEmpty(_activeConversationId) && !liveIds.Contains(_activeConversationId))
            {
                _activeConversationId = "";
            }

            ScheduleSave();
            return true;
        }

        private void PruneDeletedConversationNotesByDisk()
        {
            List<string> toRemove = new List<string>();
            foreach (StickyNoteData note in State.Notes)
            {
                if (string.IsNullOrWhiteSpace(note.ConversationId)) continue;
                if (note.ConversationId.StartsWith("title:", StringComparison.OrdinalIgnoreCase)) continue;
                if (note.ConversationId.StartsWith("window:", StringComparison.OrdinalIgnoreCase)) continue;
                if (!GoalExtractor.ConversationExistsOnDisk(note.ConversationId))
                {
                    toRemove.Add(note.Id);
                }
            }
            if (toRemove.Count == 0) return;

            foreach (string id in toRemove)
            {
                RemoveSingleNoteInternal(id);
            }
            if (!string.IsNullOrEmpty(_activeConversationId) && !GoalExtractor.ConversationExistsOnDisk(_activeConversationId))
            {
                _activeConversationId = "";
            }
            ScheduleSave();
        }

        // Read-only safety: ChatStickies NEVER deletes any Antigravity conversation.
        private StickyNoteData FindRootNoteForConversation(string convId)
        {
            foreach (StickyNoteData n in State.Notes)
            {
                if (n.IsGoalRoot && string.Equals(n.ConversationId, convId, StringComparison.OrdinalIgnoreCase))
                {
                    return n;
                }
            }
            return null;
        }

        private StickyNoteData FindLegacyUnboundRootNote()
        {
            foreach (StickyNoteData n in State.Notes)
            {
                if (n.IsGoalRoot && string.IsNullOrWhiteSpace(n.ConversationId))
                {
                    return n;
                }
            }
            return null;
        }

        private StickyNoteData FindAnyRootStyleTemplate()
        {
            if (!string.IsNullOrEmpty(_activeConversationId))
            {
                StickyNoteData cur = FindRootNoteForConversation(_activeConversationId);
                if (cur != null) return cur;
            }
            foreach (StickyNoteData n in State.Notes)
            {
                if (n.IsGoalRoot) return n;
            }
            return null;
        }

        private void PlaceUnpositionedNotesOnTarget()
        {
            Rect target = GetCurrentDockBoundsOrWorkArea();
            int idx = 0;
            foreach (StickyNoteData note in State.Notes)
            {
                StickyNoteWindow win;
                if (!_windows.TryGetValue(note.Id, out win)) continue;

                if (!note.HasDockOffset)
                {
                    double desiredX = target.Right - note.Width - 28 - (idx * 24);
                    double desiredY = target.Top + 66 + (idx * 24);
                    desiredX = ClampX(desiredX, note.Width);
                    desiredY = ClampY(desiredY, note.Height);

                    win.Left = desiredX;
                    win.Top = desiredY;
                    note.X = desiredX;
                    note.Y = desiredY;
                    note.OffsetX = desiredX - target.Left;
                    note.OffsetY = desiredY - target.Top;
                    note.HasDockOffset = true;
                    idx++;
                }
                else if (State.DockEnabled && _dockedHwnd != IntPtr.Zero && !target.IsEmpty)
                {
                    double x = ClampX(target.Left + note.OffsetX, note.Width);
                    double y = ClampY(target.Top + note.OffsetY, note.Height);
                    win.Left = x;
                    win.Top = y;
                    note.X = x;
                    note.Y = y;
                }
            }
        }

        private Rect GetCurrentDockBoundsOrWorkArea()
        {
            if (_dockedHwnd != IntPtr.Zero && Win32Helper.IsValidWindow(_dockedHwnd) && !Win32Helper.IsMinimized(_dockedHwnd))
            {
                double sx, sy;
                Win32Helper.GetSystemDpiScale(out sx, out sy);
                Rect b;
                if (Win32Helper.TryGetWindowBoundsDip(_dockedHwnd, sx, sy, out b))
                {
                    _lastDockedBounds = b;
                    return b;
                }
            }
            return SystemParameters.WorkArea;
        }

        private void DockTimer_Tick(object sender, EventArgs e)
        {
            if (_isExiting || _allHiddenByUser) return;

            if (!State.DockEnabled)
            {
                if (_hiddenBecauseMinimized)
                {
                    _hiddenBecauseMinimized = false;
                    RefreshVisibilityAndTree();
                }
                return;
            }

            if (_dockedHwnd == IntPtr.Zero || !Win32Helper.IsValidWindow(_dockedHwnd))
            {
                ResolveDockTarget();
                if (_dockedHwnd == IntPtr.Zero) return;
            }

            bool isMin = Win32Helper.IsMinimized(_dockedHwnd) || !Win32Helper.IsVisible(_dockedHwnd);
            if (isMin)
            {
                if (!_hiddenBecauseMinimized)
                {
                    _hiddenBecauseMinimized = true;
                    HideAllWindowsInternal();
                }
                return;
            }

            if (_hiddenBecauseMinimized)
            {
                _hiddenBecauseMinimized = false;
                RefreshVisibilityAndTree();
            }

            // Detect switching left-sidebar conversation bar (or switching between multiple Antigravity windows!)
            if (IsDockedToAntigravity())
            {
                IntPtr fg = Win32Helper.GetForegroundWindow();
                if (fg != IntPtr.Zero && fg != _dockedHwnd)
                {
                    string fgProc = Win32Helper.GetProcessName(fg);
                    if (!string.IsNullOrEmpty(fgProc) && fgProc.IndexOf("Antigravity", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _dockedHwnd = fg;
                    }
                }

                string currentTitle = Win32Helper.GetTitle(_dockedHwnd);
                if (!string.Equals(currentTitle, _lastObservedWindowTitle, StringComparison.Ordinal))
                {
                    _lastObservedWindowTitle = currentTitle;
                    DetectAndSwitchConversationForWindowTitle(currentTitle, true);
                }
            }

            double sx, sy;
            Win32Helper.GetSystemDpiScale(out sx, out sy);
            Rect bounds;
            if (!Win32Helper.TryGetWindowBoundsDip(_dockedHwnd, sx, sy, out bounds))
            {
                return;
            }

            // Follow docked window whenever it moves!
            if (_lastDockedBounds.IsEmpty
                || Math.Abs(bounds.Left - _lastDockedBounds.Left) > 0.5
                || Math.Abs(bounds.Top - _lastDockedBounds.Top) > 0.5)
            {
                _lastDockedBounds = bounds;
                foreach (StickyNoteData note in State.Notes)
                {
                    StickyNoteWindow win;
                    if (_windows.TryGetValue(note.Id, out win))
                    {
                        double nx = bounds.Left + note.OffsetX;
                        double ny = bounds.Top + note.OffsetY;
                        win.Left = nx;
                        win.Top = ny;
                        note.X = nx;
                        note.Y = ny;
                    }
                }
                RedrawConnectors();
            }

            // Smart Topmost when AlwaysOnTop is disabled
            if (!State.AlwaysOnTop)
            {
                IntPtr fg = Win32Helper.GetForegroundWindow();
                bool isChatOrSelfFocused = (fg == _dockedHwnd) || IsOwnWindow(fg);
                foreach (StickyNoteWindow win in _windows.Values)
                {
                    if (win.Topmost != isChatOrSelfFocused)
                    {
                        win.Topmost = isChatOrSelfFocused;
                    }
                }
                if (_connectorOverlay.Topmost != isChatOrSelfFocused)
                {
                    _connectorOverlay.Topmost = isChatOrSelfFocused;
                }
            }
        }

        private bool IsOwnWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return false;
            foreach (StickyNoteWindow win in _windows.Values)
            {
                if (new WindowInteropHelper(win).Handle == hWnd) return true;
            }
            return false;
        }

        public void OnNoteMovedByUser(string noteId, double deltaX, double deltaY)
        {
            StickyNoteWindow movedWin;
            if (!_windows.TryGetValue(noteId, out movedWin)) return;

            UpdateNoteStoredPosition(movedWin);

            bool moveChildren = State.MoveSubtreeTogether || Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
            if (moveChildren)
            {
                List<string> descendants = GetAllDescendantIds(noteId);
                foreach (string descId in descendants)
                {
                    StickyNoteWindow dWin;
                    if (_windows.TryGetValue(descId, out dWin))
                    {
                        dWin.Left += deltaX;
                        dWin.Top += deltaY;
                        UpdateNoteStoredPosition(dWin);
                    }
                }
            }

            RedrawConnectors();
        }

        public void OnNoteDragEnded(string noteId)
        {
            StickyNoteWindow movedWin;
            if (_windows.TryGetValue(noteId, out movedWin))
            {
                UpdateNoteStoredPosition(movedWin);
            }
            ScheduleSave();
        }

        private void UpdateNoteStoredPosition(StickyNoteWindow win)
        {
            win.NoteData.X = win.Left;
            win.NoteData.Y = win.Top;
            if (!_lastDockedBounds.IsEmpty)
            {
                win.NoteData.OffsetX = win.Left - _lastDockedBounds.Left;
                win.NoteData.OffsetY = win.Top - _lastDockedBounds.Top;
                win.NoteData.HasDockOffset = true;
            }
        }

        public void SpawnChildBranch(string parentId)
        {
            StickyNoteWindow parentWin;
            if (!_windows.TryGetValue(parentId, out parentWin)) return;

            if (parentWin.NoteData.ChildrenCollapsed)
            {
                parentWin.NoteData.ChildrenCollapsed = false;
            }

            int siblingCount = GetDirectChildCount(parentId);
            int depth = GetNoteDepth(parentId) + 1;

            StickyNoteData child = new StickyNoteData();
            child.ParentId = parentId;
            child.ConversationId = !string.IsNullOrEmpty(parentWin.NoteData.ConversationId)
                ? parentWin.NoteData.ConversationId
                : _activeConversationId;
            child.IsGoalRoot = false;
            child.Width = 258;
            child.Height = 204;
            // Use dedicated Branch default style so Root & Branch naturally look distinct!
            child.ShapeId = !string.IsNullOrEmpty(State.BranchDefaultShapeId) ? State.BranchDefaultShapeId : "speech_bubble";
            child.Opacity = State.BranchDefaultOpacity >= 0 ? State.BranchDefaultOpacity : 0.70;
            child.CoreFontSize = State.BranchDefaultFontSize > 0 ? State.BranchDefaultFontSize : 20;
            child.TextColorHex = !string.IsNullOrEmpty(State.BranchDefaultTextColorHex) ? State.BranchDefaultTextColorHex : "#1D4ED8";
            child.ColorHex = !string.IsNullOrEmpty(State.BranchDefaultColorHex)
                ? State.BranchDefaultColorHex
                : BranchColors[(depth + siblingCount) % BranchColors.Length];

            Rect work = SystemParameters.WorkArea;
            double spawnX = parentWin.Left - child.Width - 36;
            double spawnY = parentWin.Top + siblingCount * 54;

            if (spawnX < work.Left + 12)
            {
                spawnX = parentWin.Left + siblingCount * 42;
                spawnY = parentWin.Top + parentWin.ActualHeight + 34;
            }
            if (spawnY + child.Height > work.Bottom - 16)
            {
                spawnY = Math.Max(work.Top + 20, parentWin.Top - child.Height - 30);
            }

            spawnX = ClampX(spawnX, child.Width);
            spawnY = ClampY(spawnY, child.Height);

            child.X = spawnX;
            child.Y = spawnY;
            if (!_lastDockedBounds.IsEmpty)
            {
                child.OffsetX = spawnX - _lastDockedBounds.Left;
                child.OffsetY = spawnY - _lastDockedBounds.Top;
                child.HasDockOffset = true;
            }

            State.Notes.Add(child);
            CreateAndShowNoteWindow(child);
            RefreshVisibilityAndTree();
            RedrawConnectors();
            ScheduleSave();

            StickyNoteWindow childWin;
            if (_windows.TryGetValue(child.Id, out childWin))
            {
                childWin.Activate();
                childWin.ShowToast("已为当前对话延伸分支贴纸");
            }
        }

        public void CreateNewRootNote()
        {
            Rect target = GetCurrentDockBoundsOrWorkArea();
            StickyNoteData root = new StickyNoteData();
            root.IsGoalRoot = true;
            root.ConversationId = _activeConversationId;
            root.Width = 286;
            root.Height = 236;
            root.ShapeId = "sticky_fold";
            root.ColorHex = "#FFF3A8";
            root.Opacity = 0.86;

            double x = ClampX(target.Right - root.Width - 40 - (State.Notes.Count % 4) * 28, root.Width);
            double y = ClampY(target.Top + 72 + (State.Notes.Count % 4) * 28, root.Height);
            root.X = x;
            root.Y = y;
            root.OffsetX = x - target.Left;
            root.OffsetY = y - target.Top;
            root.HasDockOffset = true;

            State.Notes.Add(root);
            CreateAndShowNoteWindow(root);
            _allHiddenByUser = false;
            RefreshVisibilityAndTree();
            RedrawConnectors();
            ScheduleSave();
        }

        public void ToggleCollapseChildren(string noteId)
        {
            StickyNoteWindow win;
            if (!_windows.TryGetValue(noteId, out win)) return;
            win.NoteData.ChildrenCollapsed = !win.NoteData.ChildrenCollapsed;
            RefreshVisibilityAndTree();
            RedrawConnectors();
            ScheduleSave();
        }

        public void DeleteNote(string noteId)
        {
            StickyNoteData target = FindNoteData(noteId);
            if (target == null) return;

            // Clicking × on the main goal sticky ONLY hides the sticky note — NEVER deletes any Antigravity conversation!
            if (target.IsGoalRoot)
            {
                ToggleShowHideAll();
                return;
            }

            List<string> descendants = GetAllDescendantIds(noteId);
            if (descendants.Count > 0)
            {
                MessageBoxResult r = MessageBox.Show(
                    string.Format("这张分支贴纸下面还有 {0} 张子分支贴纸。\n选择「是」一并删除整棵分支，选择「否」只删当前贴纸（子贴纸保留）。", descendants.Count),
                    "删除分支贴纸",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question);

                if (r == MessageBoxResult.Cancel) return;

                if (r == MessageBoxResult.Yes)
                {
                    foreach (string dId in descendants)
                    {
                        RemoveSingleNoteInternal(dId);
                    }
                }
                else
                {
                    string grandParent = target.ParentId;
                    foreach (StickyNoteData n in State.Notes)
                    {
                        if (string.Equals(n.ParentId, noteId, StringComparison.Ordinal))
                        {
                            n.ParentId = grandParent;
                        }
                    }
                }
            }

            RemoveSingleNoteInternal(noteId);
            RefreshVisibilityAndTree();
            RedrawConnectors();
            ScheduleSave();
        }

        private void RemoveSingleNoteInternal(string noteId)
        {
            StickyNoteWindow win;
            if (_windows.TryGetValue(noteId, out win))
            {
                _windows.Remove(noteId);
                win.Close();
            }
            for (int i = State.Notes.Count - 1; i >= 0; i--)
            {
                if (string.Equals(State.Notes[i].Id, noteId, StringComparison.Ordinal))
                {
                    State.Notes.RemoveAt(i);
                    break;
                }
            }
        }

        public void TogglePureTransparentMode()
        {
            SetPureTransparentMode(!State.PureTransparentMode);
        }

        public void SetPureTransparentMode(bool enabled)
        {
            State.PureTransparentMode = enabled;
            ApplyGlobalVisualRefresh();
            foreach (StickyNoteWindow w in _windows.Values)
            {
                if (w.Visibility == Visibility.Visible)
                {
                    w.ShowToast(enabled ? "已开启纯净透明模式（移开鼠标只留大字）" : "已切回常规贴纸卡片模式");
                }
            }
            ScheduleSave();
        }

        public void SetCoreTextColor(string colorKey)
        {
            State.CoreTextColorHex = colorKey;
            ApplyGlobalVisualRefresh();
            ScheduleSave();
        }

        public void ApplyGlobalVisualRefresh()
        {
            foreach (StickyNoteWindow w in _windows.Values)
            {
                w.ApplyVisualStyle();
            }
        }

        public void OpenAiSettings()
        {
            AiSettingsWindow win = new AiSettingsWindow(State);
            bool? ok = win.ShowDialog();
            if (ok == true)
            {
                ScheduleSave();
                foreach (StickyNoteWindow noteWin in _windows.Values)
                {
                    if (noteWin.Visibility == Visibility.Visible)
                    {
                        noteWin.ShowToast(State.UseAiApi ? "已启用 AI 精炼接口" : "已切换为本地离线精炼引擎");
                    }
                }
            }
        }

        public void OpenCustomShapeEditor(string targetNoteId)
        {
            ShapeEditorWindow editor = new ShapeEditorWindow();
            bool? ok = editor.ShowDialog();
            if (ok == true && editor.ResultShape != null)
            {
                State.CustomShapes.Add(editor.ResultShape);
                if (!string.IsNullOrEmpty(targetNoteId))
                {
                    StickyNoteWindow win;
                    if (_windows.TryGetValue(targetNoteId, out win))
                    {
                        win.NoteData.ShapeId = editor.ResultShape.Id;
                        if (win.NoteData.IsGoalRoot) State.RootDefaultShapeId = editor.ResultShape.Id;
                        else State.BranchDefaultShapeId = editor.ResultShape.Id;
                        win.ApplyVisualStyle();
                        win.ShowToast("已应用自定义形状：" + editor.ResultShape.Name);
                    }
                }
                ScheduleSave();
            }
        }

        public ContextMenu BuildGlobalContextMenu(string sourceNoteId)
        {
            ContextMenu menu = new ContextMenu();

            // Dock target submenu
            MenuItem dockSub = new MenuItem
            {
                Header = string.Format("📌 吸附目标窗口（当前：{0}）",
                    State.DockEnabled
                        ? (string.IsNullOrEmpty(State.DockedProcessName) ? "未选择" : State.DockedProcessName)
                        : "自由模式")
            };

            List<WindowTargetInfo> openWindows = Win32Helper.GetVisibleWindows();
            foreach (WindowTargetInfo w in openWindows)
            {
                WindowTargetInfo captured = w;
                MenuItem item = new MenuItem
                {
                    Header = captured.DisplayLabel,
                    IsCheckable = true,
                    IsChecked = State.DockEnabled && captured.Handle == _dockedHwnd
                };
                item.Click += delegate
                {
                    AttachToWindow(captured);
                };
                dockSub.Items.Add(item);
            }

            dockSub.Items.Add(new Separator());
            MenuItem detachItem = new MenuItem
            {
                Header = "🕊 取消吸附（自由悬浮模式）",
                IsCheckable = true,
                IsChecked = !State.DockEnabled
            };
            detachItem.Click += delegate
            {
                State.DockEnabled = false;
                ScheduleSave();
            };
            dockSub.Items.Add(detachItem);
            menu.Items.Add(dockSub);

            menu.Items.Add(new Separator());

            MenuItem resyncItem = new MenuItem { Header = "🔄 立即同步当前对话并切回「核心」" };
            resyncItem.Click += delegate { RefreshRemoteConversationsAsync(true); };
            menu.Items.Add(resyncItem);

            menu.Items.Add(new Separator());

            MenuItem shapeItem = new MenuItem { Header = "✏️ 打开自定义形状编辑器" };
            shapeItem.Click += delegate { OpenCustomShapeEditor(sourceNoteId); };
            menu.Items.Add(shapeItem);

            MenuItem aiItem = new MenuItem { Header = "🤖 AI 精炼接口设置（可选，默认本地可用）" };
            aiItem.Click += delegate { OpenAiSettings(); };
            menu.Items.Add(aiItem);

            MenuItem resetPosItem = new MenuItem { Header = "🧲 大标题居中归位到窗口正中上方" };
            resetPosItem.Click += delegate { ResetPositionsToDockedWindow(); };
            menu.Items.Add(resetPosItem);

            menu.Items.Add(new Separator());

            MenuItem togglePure = new MenuItem
            {
                Header = "✨ 纯净透明模式（移开鼠标只留居中大字）",
                IsCheckable = true,
                IsChecked = State.PureTransparentMode
            };
            togglePure.Click += delegate
            {
                TogglePureTransparentMode();
            };
            menu.Items.Add(togglePure);

            MenuItem toggleLines = new MenuItem
            {
                Header = "显示分支连线",
                IsCheckable = true,
                IsChecked = State.ShowConnectors
            };
            toggleLines.Click += delegate
            {
                State.ShowConnectors = !State.ShowConnectors;
                RedrawConnectors();
                ScheduleSave();
            };
            menu.Items.Add(toggleLines);

            MenuItem toggleSubtree = new MenuItem
            {
                Header = "拖动时联动子分支（按住 Shift 也可联动）",
                IsCheckable = true,
                IsChecked = State.MoveSubtreeTogether
            };
            toggleSubtree.Click += delegate
            {
                State.MoveSubtreeTogether = !State.MoveSubtreeTogether;
                ScheduleSave();
            };
            menu.Items.Add(toggleSubtree);

            MenuItem toggleTopmost = new MenuItem
            {
                Header = "始终置顶（关闭则仅跟随吸附窗口置顶）",
                IsCheckable = true,
                IsChecked = State.AlwaysOnTop
            };
            toggleTopmost.Click += delegate
            {
                State.AlwaysOnTop = !State.AlwaysOnTop;
                ApplyTopmostMode();
                ScheduleSave();
            };
            menu.Items.Add(toggleTopmost);

            menu.Items.Add(new Separator());

            MenuItem hideItem = new MenuItem { Header = "👁 暂时隐藏全部贴纸（托盘双击恢复）" };
            hideItem.Click += delegate { ToggleShowHideAll(); };
            menu.Items.Add(hideItem);

            MenuItem exitItem = new MenuItem { Header = "退出 ChatStickies" };
            exitItem.Click += delegate { ExitApp(); };
            menu.Items.Add(exitItem);

            return menu;
        }

        private void AttachToWindow(WindowTargetInfo target)
        {
            _dockedHwnd = target.Handle;
            State.DockedProcessName = target.ProcessName;
            State.DockedWindowTitle = target.Title;
            State.DockEnabled = true;
            _lastObservedWindowTitle = target.Title;

            double sx, sy;
            Win32Helper.GetSystemDpiScale(out sx, out sy);
            Rect bounds;
            if (Win32Helper.TryGetWindowBoundsDip(_dockedHwnd, sx, sy, out bounds))
            {
                _lastDockedBounds = bounds;
                foreach (StickyNoteWindow win in _windows.Values)
                {
                    UpdateNoteStoredPosition(win);
                    if (win.Visibility == Visibility.Visible)
                    {
                        win.ShowToast("已吸附到：" + target.ProcessName);
                    }
                }
            }

            if (IsDockedToAntigravity())
            {
                DetectAndSwitchConversationForWindowTitle(target.Title, true);
            }
            else
            {
                // Separate workspace per external AI app (Chrome/Edge/Cursor/etc.) so notes stay clean!
                string extId = "window:" + (target.ProcessName ?? "external");
                SwitchActiveConversation(extId, target.Title, false);
            }
            ScheduleSave();
        }

        private void ResetPositionsToDockedWindow()
        {
            Rect target = GetCurrentDockBoundsOrWorkArea();
            int i = 0;
            foreach (StickyNoteData note in State.Notes)
            {
                if (!BelongsToActiveWorkspace(note)) continue;
                StickyNoteWindow win;
                if (!_windows.TryGetValue(note.Id, out win)) continue;
                double x = (i == 0 && note.IsGoalRoot)
                    ? ClampX(target.Left + (target.Width - note.Width) / 2.0, note.Width)
                    : ClampX(target.Right - note.Width - 28 - (i % 3) * 44, note.Width);
                double y = (i == 0 && note.IsGoalRoot)
                    ? ClampY(target.Top + 44, note.Height)
                    : ClampY(target.Top + 62 + i * 48, note.Height);
                win.Left = x;
                win.Top = y;
                note.X = x;
                note.Y = y;
                note.OffsetX = x - target.Left;
                note.OffsetY = y - target.Top;
                note.HasDockOffset = true;
                i++;
            }
            _allHiddenByUser = false;
            RefreshVisibilityAndTree();
            RedrawConnectors();
            ScheduleSave();
        }

        private void ApplyTopmostMode()
        {
            foreach (StickyNoteWindow win in _windows.Values)
            {
                win.Topmost = State.AlwaysOnTop;
            }
            _connectorOverlay.Topmost = State.AlwaysOnTop;
        }

        public void ToggleShowHideAll()
        {
            _allHiddenByUser = !_allHiddenByUser;
            if (_allHiddenByUser)
            {
                HideAllWindowsInternal();
            }
            else
            {
                _hiddenBecauseMinimized = false;
                RefreshVisibilityAndTree();
                RedrawConnectors();
            }
        }

        private void HideAllWindowsInternal()
        {
            foreach (StickyNoteWindow win in _windows.Values)
            {
                win.Visibility = Visibility.Hidden;
            }
            _connectorOverlay.Visibility = Visibility.Hidden;
        }

        private bool BelongsToActiveWorkspace(StickyNoteData note)
        {
            if (note == null) return false;
            if (string.IsNullOrEmpty(_activeConversationId))
            {
                // Fallback when not bound to a specific conversation
                return string.IsNullOrEmpty(note.ConversationId);
            }
            return string.Equals(note.ConversationId, _activeConversationId, StringComparison.OrdinalIgnoreCase);
        }

        public void RefreshVisibilityAndTree()
        {
            if (_allHiddenByUser || _hiddenBecauseMinimized)
            {
                HideAllWindowsInternal();
                return;
            }

            _connectorOverlay.Visibility = Visibility.Visible;

            foreach (StickyNoteData note in State.Notes)
            {
                StickyNoteWindow win;
                if (!_windows.TryGetValue(note.Id, out win)) continue;

                bool inActiveConv = BelongsToActiveWorkspace(note);
                bool hiddenByAncestor = IsHiddenByCollapsedAncestor(note.Id);
                win.Visibility = (inActiveConv && !hiddenByAncestor) ? Visibility.Visible : Visibility.Hidden;
                if (inActiveConv)
                {
                    win.SyncFromData();
                }
            }
        }

        private bool IsHiddenByCollapsedAncestor(string noteId)
        {
            StickyNoteData cur = FindNoteData(noteId);
            int guard = 0;
            while (cur != null && !string.IsNullOrEmpty(cur.ParentId) && guard < 64)
            {
                StickyNoteData parent = FindNoteData(cur.ParentId);
                if (parent == null) break;
                if (parent.ChildrenCollapsed) return true;
                cur = parent;
                guard++;
            }
            return false;
        }

        public int GetNoteDepth(string noteId)
        {
            int depth = 0;
            StickyNoteData cur = FindNoteData(noteId);
            int guard = 0;
            while (cur != null && !string.IsNullOrEmpty(cur.ParentId) && guard < 64)
            {
                cur = FindNoteData(cur.ParentId);
                if (cur == null) break;
                depth++;
                guard++;
            }
            return depth;
        }

        public int GetDirectChildCount(string noteId)
        {
            int count = 0;
            foreach (StickyNoteData n in State.Notes)
            {
                if (string.Equals(n.ParentId, noteId, StringComparison.Ordinal))
                {
                    count++;
                }
            }
            return count;
        }

        private List<string> GetAllDescendantIds(string parentId)
        {
            List<string> result = new List<string>();
            Queue<string> queue = new Queue<string>();
            queue.Enqueue(parentId);

            while (queue.Count > 0)
            {
                string current = queue.Dequeue();
                foreach (StickyNoteData n in State.Notes)
                {
                    if (string.Equals(n.ParentId, current, StringComparison.Ordinal) && !result.Contains(n.Id))
                    {
                        result.Add(n.Id);
                        queue.Enqueue(n.Id);
                    }
                }
            }
            return result;
        }

        private StickyNoteData FindNoteData(string id)
        {
            foreach (StickyNoteData n in State.Notes)
            {
                if (string.Equals(n.Id, id, StringComparison.Ordinal)) return n;
            }
            return null;
        }

        public void RedrawConnectors()
        {
            if (_allHiddenByUser || _hiddenBecauseMinimized) return;
            _connectorOverlay.SyncVirtualScreenBounds();
            _connectorOverlay.RedrawConnections(_windows, State.ShowConnectors);
        }

        public void ScheduleSave()
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        private double ClampX(double x, double w)
        {
            double minX = SystemParameters.VirtualScreenLeft + 10;
            double maxX = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - w - 10;
            if (maxX < minX) return minX;
            return Math.Max(minX, Math.Min(maxX, x));
        }

        private double ClampY(double y, double h)
        {
            double minY = SystemParameters.VirtualScreenTop + 10;
            double maxY = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - h - 10;
            if (maxY < minY) return minY;
            return Math.Max(minY, Math.Min(maxY, y));
        }

        public void ExitApp()
        {
            _isExiting = true;
            _dockTimer.Stop();
            _syncTimer.Stop();
            _saveTimer.Stop();
            StorageService.Save(State);

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }

            foreach (StickyNoteWindow win in _windows.Values)
            {
                win.Close();
            }
            _windows.Clear();
            _connectorOverlay.Close();

            if (Application.Current != null)
            {
                Application.Current.Shutdown();
            }
        }
    }
}
