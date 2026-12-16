using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ChatStickies
{
    public class StickyNoteWindow : Window
    {
        public StickyNoteData NoteData { get; private set; }
        private readonly StickyAppController _controller;

        private readonly Path _shapePath;
        private readonly Path _foldAccentPath;
        private readonly Grid _contentHost;
        private readonly DockPanel _headerPanel;
        private readonly DockPanel _footerPanel;
        private readonly TextBox _titleBox;
        private readonly TextBox _contentBox;
        private readonly Border _emptyCtaOverlay;
        private readonly TextBlock _emptyCtaText;
        private readonly TextBlock _badgeText;
        private readonly Button _statusBtn;
        private readonly Button _refineStepBtn;
        private readonly Button _pureModeBtn;
        private readonly StackPanel _stageTabsPanel;
        private readonly Button _tabRawBtn;
        private readonly Button _tabRefinedBtn;
        private readonly Button _tabCoreBtn;
        private readonly Button _collapseBtn;
        private readonly StackPanel _toolbarButtons;
        private readonly TextBlock _toastText;
        private readonly Border _toastBorder;
        private readonly Popup _stylePopup;
        private readonly CheckBox _pureModeCheck;
        private readonly WrapPanel _textColorPanel;
        private readonly WrapPanel _shapeListPanel;
        private readonly Slider _opacitySlider;
        private readonly TextBlock _opacityValueText;
        private readonly Slider _fontSizeSlider;
        private readonly TextBlock _fontSizeValueText;
        private readonly DispatcherTimer _toastTimer;
        private bool _isRefining = false;
        private bool _isHovered = false;
        private bool _isContextMenuOpen = false;
        private readonly DropShadowEffect _cardShadow;
        private readonly DropShadowEffect _hudDarkShadow;
        private readonly DropShadowEffect _hudLightHalo;

        private bool _isDraggingNote = false;
        private Point _dragStartScreen;
        private double _dragStartLeft;
        private double _dragStartTop;
        private double _lastDragLeft;
        private double _lastDragTop;

        private bool _isResizing = false;
        private Point _resizeStartScreen;
        private double _resizeStartW;
        private double _resizeStartH;

        private bool _suppressTextSave = false;

        private static readonly string[] PaletteColors = new string[]
        {
            "#FFF3A8", // 暖黄便签
            "#C8F7DC", // 薄荷青
            "#CBE8FF", // 天空蓝
            "#FFD6E7", // 樱花粉
            "#E6D8FF", // 薰衣草紫
            "#FFE0B5", // 杏桃橙
            "#F1F5F9", // 雾白纸张
            "#1E2433"  // 暗夜玻璃
        };

        public StickyNoteWindow(StickyNoteData data, StickyAppController controller)
        {
            NoteData = data;
            _controller = controller;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Topmost = _controller.State.AlwaysOnTop;
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");

            Left = data.X;
            Top = data.Y;
            Width = Math.Max(200, data.Width);
            Height = Math.Max(160, data.Height);

            SourceInitialized += delegate
            {
                IntPtr hWnd = new WindowInteropHelper(this).Handle;
                Win32Helper.MakeToolWindow(hWnd);
            };

            Grid root = new Grid { Margin = new Thickness(8) };
            Content = root;

            _cardShadow = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 14,
                ShadowDepth = 3,
                Opacity = 0.28
            };
            _hudDarkShadow = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 10,
                ShadowDepth = 1.5,
                Opacity = 0.82
            };
            _hudLightHalo = new DropShadowEffect
            {
                Color = Colors.White,
                BlurRadius = 8,
                ShadowDepth = 0,
                Opacity = 0.92
            };

            // Main custom vector shape silhouette (also draggable from edges!)
            _shapePath = new Path
            {
                Stretch = Stretch.Fill,
                StrokeThickness = 1.6,
                Cursor = Cursors.SizeAll,
                Effect = _cardShadow
            };
            _shapePath.MouseLeftButtonDown += Header_MouseLeftButtonDown;
            _shapePath.MouseMove += Header_MouseMove;
            _shapePath.MouseLeftButtonUp += Header_MouseLeftButtonUp;
            root.Children.Add(_shapePath);

            // Folded corner accent for classic sticky_fold shape
            _foldAccentPath = new Path
            {
                Data = Geometry.Parse("M 82,0 L 100,18 L 82,18 Z"),
                Stretch = Stretch.Fill,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            root.Children.Add(_foldAccentPath);

            // Inner layout padded according to current shape geometry
            _contentHost = new Grid();
            _contentHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Header
            _contentHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Stage Tabs
            _contentHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 2: Title
            _contentHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 3: Body
            _contentHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 4: Footer
            root.Children.Add(_contentHost);

            // --- Row 0: Draggable Header ---
            _headerPanel = new DockPanel
            {
                Background = Brushes.Transparent,
                Cursor = Cursors.SizeAll,
                Margin = new Thickness(0, 0, 0, 4)
            };
            _headerPanel.MouseLeftButtonDown += Header_MouseLeftButtonDown;
            _headerPanel.MouseMove += Header_MouseMove;
            _headerPanel.MouseLeftButtonUp += Header_MouseLeftButtonUp;

            _badgeText = new TextBlock
            {
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };

            _toolbarButtons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };

            _pureModeBtn = CreateIconButton("纯", "切换纯净透明模式（仅留居中大字，鼠标移上去再显示菜单）");
            _pureModeBtn.FontSize = 10.5;
            _pureModeBtn.FontWeight = FontWeights.Bold;
            _pureModeBtn.Click += delegate { _controller.TogglePureTransparentMode(); };

            Button btnAuto = CreateIconButton("⚡", "三段递进点击：①抓原文 → ②精准需求 → ③10字核心（右键选历史/剪贴板/AI设置）");
            btnAuto.Click += delegate { AdvanceRefineStep(); };
            btnAuto.MouseRightButtonUp += AutoButton_RightClick;

            Button btnBranch = CreateIconButton("＋", "延伸一张子话题分支贴纸（无限扩展）");
            btnBranch.FontWeight = FontWeights.Bold;
            btnBranch.Click += delegate { _controller.SpawnChildBranch(NoteData.Id); };

            Button btnStyle = CreateIconButton("🎨", "字号大小 / 纯净透明 / 形状 / 透明度 / 颜色");
            btnStyle.Click += delegate { ToggleStylePopup(); };

            Button btnDock = CreateIconButton("📌", "吸附窗口设置 & 全局菜单");
            btnDock.Click += delegate { OpenQuickMenu(btnDock); };

            _collapseBtn = CreateIconButton("▾", "折叠/展开下级分支贴纸");
            _collapseBtn.Visibility = Visibility.Collapsed;
            _collapseBtn.Click += delegate { _controller.ToggleCollapseChildren(NoteData.Id); };

            Button btnClose = CreateIconButton("×", NoteData.IsGoalRoot ? "隐藏贴纸（绝不会删除对话，托盘双击可恢复）" : "仅删除此分支贴纸（绝不会影响对话）");
            btnClose.FontSize = 14;
            btnClose.Click += delegate { _controller.DeleteNote(NoteData.Id); };

            _toolbarButtons.Children.Add(_pureModeBtn);
            _toolbarButtons.Children.Add(btnAuto);
            _toolbarButtons.Children.Add(btnBranch);
            _toolbarButtons.Children.Add(btnStyle);
            _toolbarButtons.Children.Add(btnDock);
            _toolbarButtons.Children.Add(_collapseBtn);
            _toolbarButtons.Children.Add(btnClose);

            DockPanel.SetDock(_toolbarButtons, Dock.Right);
            _headerPanel.Children.Add(_toolbarButtons);
            _headerPanel.Children.Add(_badgeText);
            Grid.SetRow(_headerPanel, 0);
            _contentHost.Children.Add(_headerPanel);

            // --- Row 1: 3-Stage Indicator Tabs (原文 / 精准 / 10字核心) ---
            _stageTabsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 4),
                Visibility = Visibility.Collapsed
            };
            _tabRawBtn = CreateStageTab("原文", 1);
            _tabRefinedBtn = CreateStageTab("精准", 2);
            _tabCoreBtn = CreateStageTab("核心", 3);
            _stageTabsPanel.Children.Add(_tabRawBtn);
            _stageTabsPanel.Children.Add(_tabRefinedBtn);
            _stageTabsPanel.Children.Add(_tabCoreBtn);
            Grid.SetRow(_stageTabsPanel, 1);
            _contentHost.Children.Add(_stageTabsPanel);

            // --- Row 2: Editable Goal/Topic Title ---
            _titleBox = new TextBox
            {
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(2, 1, 2, 3),
                Margin = new Thickness(0, 0, 0, 4),
                TextWrapping = TextWrapping.NoWrap,
                AcceptsReturn = false
            };
            _titleBox.TextChanged += delegate
            {
                if (_suppressTextSave) return;
                NoteData.Title = _titleBox.Text;
                if (NoteData.RefineStage == 0 && !string.IsNullOrWhiteSpace(NoteData.Title))
                {
                    NoteData.RefineStage = 1;
                }
                UpdateEmptyOverlayVisibility();
                UpdateRefineStageUi();
                _controller.ScheduleSave();
            };
            Grid.SetRow(_titleBox, 2);
            _contentHost.Children.Add(_titleBox);

            // --- Row 3: Body + One-Click Auto-Fill CTA Overlay ---
            Grid bodyGrid = new Grid();
            _contentBox = new TextBox
            {
                FontSize = 12,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(2, 2, 2, 2),
                TextWrapping = TextWrapping.Wrap,
                AcceptsReturn = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            _contentBox.TextChanged += delegate
            {
                if (_suppressTextSave) return;
                NoteData.Content = _contentBox.Text;
                if (NoteData.RefineStage == 0 && !string.IsNullOrWhiteSpace(NoteData.Content))
                {
                    NoteData.RefineStage = 1;
                }
                if (NoteData.RefineStage == 1)
                {
                    NoteData.RawText = NoteData.Content;
                    NoteData.RefinedText = "";
                    NoteData.CoreSummary = "";
                }
                else if (NoteData.RefineStage == 2)
                {
                    NoteData.RefinedText = NoteData.Content;
                    NoteData.CoreSummary = "";
                }
                else if (NoteData.RefineStage == 3)
                {
                    NoteData.CoreSummary = NoteData.Content;
                }
                UpdateEmptyOverlayVisibility();
                UpdateRefineStageUi();
                _controller.ScheduleSave();
            };
            bodyGrid.Children.Add(_contentBox);

            // Clickable CTA overlay when note is blank!
            _emptyCtaOverlay = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1.2),
                Padding = new Thickness(10, 10, 10, 10),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Cursor = Cursors.Hand
            };
            _emptyCtaOverlay.MouseLeftButtonUp += delegate { AdvanceRefineStep(); };

            _emptyCtaText = new TextBlock
            {
                FontSize = 12,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 19
            };
            _emptyCtaOverlay.Child = _emptyCtaText;
            bodyGrid.Children.Add(_emptyCtaOverlay);

            // Transient toast badge
            _toastBorder = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(215, 17, 24, 39)),
                Padding = new Thickness(10, 4, 10, 4),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 4),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            _toastText = new TextBlock
            {
                FontSize = 11,
                Foreground = Brushes.White
            };
            _toastBorder.Child = _toastText;
            bodyGrid.Children.Add(_toastBorder);

            Grid.SetRow(bodyGrid, 3);
            _contentHost.Children.Add(bodyGrid);

            // --- Row 4: Compact Footer (Progressive Refine Button + Status + Extend Pill + Resize Handle) ---
            _footerPanel = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };

            _refineStepBtn = new Button
            {
                Content = "⚡ 抓取目标",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 0, 5, 0),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "点一下按步骤推进：①抓取对话原文 → ②精准成清晰需求 → ③提炼成10字核心"
            };
            _refineStepBtn.Click += delegate { AdvanceRefineStep(); };

            _statusBtn = new Button
            {
                FontSize = 10.5,
                Padding = new Thickness(5, 2, 5, 2),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            _statusBtn.Click += delegate { CycleStatus(); };

            Button quickExtend = new Button
            {
                Content = "+分支",
                FontSize = 10.5,
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(5, 0, 0, 0),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(45, 0, 0, 0)),
                ToolTip = "延伸一张子话题分支贴纸"
            };
            quickExtend.Click += delegate { _controller.SpawnChildBranch(NoteData.Id); };

            TextBlock resizeGrip = new TextBlock
            {
                Text = "◢",
                FontSize = 11,
                Cursor = Cursors.SizeNWSE,
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(4, 0, 0, -2),
                Opacity = 0.55,
                ToolTip = "拖动调整贴纸大小"
            };
            resizeGrip.MouseLeftButtonDown += ResizeGrip_MouseLeftButtonDown;
            resizeGrip.MouseMove += ResizeGrip_MouseMove;
            resizeGrip.MouseLeftButtonUp += ResizeGrip_MouseLeftButtonUp;

            DockPanel.SetDock(resizeGrip, Dock.Right);
            _footerPanel.Children.Add(resizeGrip);

            StackPanel leftFooter = new StackPanel { Orientation = Orientation.Horizontal };
            leftFooter.Children.Add(_refineStepBtn);
            leftFooter.Children.Add(_statusBtn);
            leftFooter.Children.Add(quickExtend);
            _footerPanel.Children.Add(leftFooter);

            Grid.SetRow(_footerPanel, 4);
            _contentHost.Children.Add(_footerPanel);

            // --- Style / Shape / Opacity / Font Size Popup ---
            _textColorPanel = new WrapPanel { MaxWidth = 256, Margin = new Thickness(0, 0, 0, 10) };
            _shapeListPanel = new WrapPanel { MaxWidth = 256 };
            _pureModeCheck = new CheckBox
            {
                Content = "纯净透明模式（移开鼠标只留居中大字）",
                Foreground = Brushes.White,
                FontSize = 11.5,
                IsChecked = _controller.State.PureTransparentMode,
                Margin = new Thickness(0, 0, 0, 10),
                Cursor = Cursors.Hand
            };
            _pureModeCheck.Click += delegate
            {
                _controller.SetPureTransparentMode(_pureModeCheck.IsChecked == true);
            };

            _fontSizeSlider = new Slider
            {
                Minimum = 14,
                Maximum = 56,
                TickFrequency = 2,
                SmallChange = 2,
                LargeChange = 4,
                IsSnapToTickEnabled = true,
                IsMoveToPointEnabled = true,
                Value = GetEffectiveCoreFontSize(),
                Width = 146,
                VerticalAlignment = VerticalAlignment.Center
            };
            _fontSizeValueText = new TextBlock
            {
                FontSize = 11,
                Foreground = Brushes.White,
                Width = 42,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            _fontSizeSlider.ValueChanged += delegate
            {
                ApplyFontSizeChange(_fontSizeSlider.Value);
            };

            _opacitySlider = new Slider
            {
                Minimum = 0.0,
                Maximum = 1.0,
                TickFrequency = 0.05,
                SmallChange = 0.05,
                LargeChange = 0.10,
                IsSnapToTickEnabled = true,
                IsMoveToPointEnabled = true,
                Value = Math.Max(0.0, Math.Min(1.0, NoteData.Opacity)),
                Width = 198,
                VerticalAlignment = VerticalAlignment.Center
            };
            _opacityValueText = new TextBlock
            {
                FontSize = 11,
                Foreground = Brushes.White,
                Width = 40,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            _opacitySlider.ValueChanged += delegate
            {
                ApplyOpacityChange(_opacitySlider.Value);
            };

            _stylePopup = BuildStylePopup(btnStyle);
            _stylePopup.Closed += delegate
            {
                if (!IsMouseOver)
                {
                    _isHovered = false;
                    ApplyVisualStyle();
                }
            };
            root.Children.Add(_stylePopup);

            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.0) };
            _toastTimer.Tick += delegate
            {
                _toastTimer.Stop();
                _toastBorder.Visibility = Visibility.Collapsed;
            };

            // Hover-reveal for Pure Transparent HUD mode + smooth toolbar reveal
            _toolbarButtons.Opacity = 0.55;
            MouseEnter += delegate
            {
                _isHovered = true;
                _toolbarButtons.Opacity = 1.0;
                ApplyVisualStyle();
            };
            MouseLeave += delegate
            {
                _isHovered = false;
                if (!_stylePopup.IsOpen && !_isContextMenuOpen && !_isDraggingNote && !_isResizing)
                {
                    _toolbarButtons.Opacity = 0.55;
                    ApplyVisualStyle();
                }
            };

            // Ctrl + MouseWheel quickly scales core headline font size up/down!
            PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                if (Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl))
                {
                    double next = GetEffectiveCoreFontSize() + (e.Delta > 0 ? 2 : -2);
                    ApplyFontSizeChange(next);
                    ShowToast(string.Format("字号：{0}px", (int)Math.Round(GetEffectiveCoreFontSize())));
                    e.Handled = true;
                }
            };

            // Sync initial UI
            SyncFromData();
        }

        private Popup BuildStylePopup(UIElement target)
        {
            Popup pop = new Popup
            {
                PlacementTarget = target,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
                AllowsTransparency = true
            };

            Border card = new Border
            {
                Width = 278,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(245, 22, 26, 36)),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#363E54")),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12),
                Margin = new Thickness(4)
            };

            StackPanel stack = new StackPanel();

            // Clear badge showing whether styling Root (初始目标) or Branch (分支目标) independently!
            TextBlock scopeBanner = new TextBlock
            {
                Text = NoteData.IsGoalRoot
                    ? "🎯 当前正在设置「初始目标」专属样式（独立于分支）"
                    : "🌿 当前正在设置「分支目标」专属样式（独立于主目标）",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(NoteData.IsGoalRoot ? "#FDE047" : "#34D399")),
                Margin = new Thickness(0, 0, 0, 8),
                TextWrapping = TextWrapping.Wrap
            };
            stack.Children.Add(scopeBanner);

            // Pure Transparent Mode toggle
            stack.Children.Add(_pureModeCheck);

            // Headline Font Size slider + A- / A+
            stack.Children.Add(new TextBlock
            {
                Text = "核心大字字号（也可按住 Ctrl + 滚轮缩放）",
                FontSize = 11,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9AA4B2")),
                Margin = new Thickness(0, 0, 0, 4)
            });
            DockPanel fontRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            Button btnMinus = new Button
            {
                Content = "A-",
                FontSize = 10.5,
                Width = 24,
                Height = 20,
                Margin = new Thickness(0, 0, 4, 0),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#252B3B")),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btnMinus.Click += delegate
            {
                ApplyFontSizeChange(GetEffectiveCoreFontSize() - 2);
                _fontSizeSlider.Value = GetEffectiveCoreFontSize();
            };
            Button btnPlus = new Button
            {
                Content = "A+",
                FontSize = 10.5,
                Width = 24,
                Height = 20,
                Margin = new Thickness(4, 0, 4, 0),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#252B3B")),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btnPlus.Click += delegate
            {
                ApplyFontSizeChange(GetEffectiveCoreFontSize() + 2);
                _fontSizeSlider.Value = GetEffectiveCoreFontSize();
            };
            DockPanel.SetDock(btnMinus, Dock.Left);
            DockPanel.SetDock(_fontSizeValueText, Dock.Right);
            DockPanel.SetDock(btnPlus, Dock.Right);
            fontRow.Children.Add(btnMinus);
            fontRow.Children.Add(_fontSizeValueText);
            fontRow.Children.Add(btnPlus);
            fontRow.Children.Add(_fontSizeSlider);
            stack.Children.Add(fontRow);

            // Core text color shortcuts (especially crisp in Pure Transparent Mode!)
            stack.Children.Add(new TextBlock
            {
                Text = "大字颜色（透明背景自适应描边光晕，支持自定义取色）",
                FontSize = 11,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9AA4B2")),
                Margin = new Thickness(0, 0, 0, 5)
            });
            stack.Children.Add(_textColorPanel);

            // Opacity slider + quick multi-step presets (0% ~ 100%)
            stack.Children.Add(new TextBlock
            {
                Text = "贴纸底色透明度（0% 全透 ~ 100% 实色，支持滑动或点选）",
                FontSize = 11,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9AA4B2")),
                Margin = new Thickness(0, 0, 0, 4)
            });
            DockPanel opRow = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            DockPanel.SetDock(_opacityValueText, Dock.Right);
            opRow.Children.Add(_opacityValueText);
            opRow.Children.Add(_opacitySlider);
            stack.Children.Add(opRow);

            StackPanel opPresetRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            int[] opPercents = new int[] { 0, 15, 30, 50, 70, 85, 100 };
            foreach (int pct in opPercents)
            {
                int capturedPct = pct;
                Button pb = new Button
                {
                    Content = string.Format("{0}%", capturedPct),
                    FontSize = 10,
                    Padding = new Thickness(5, 2, 5, 2),
                    Margin = new Thickness(0, 0, 4, 0),
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#252B3B")),
                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CBD5E1")),
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand
                };
                pb.Click += delegate
                {
                    double val = capturedPct / 100.0;
                    _opacitySlider.Value = val;
                    ApplyOpacityChange(val);
                };
                opPresetRow.Children.Add(pb);
            }
            stack.Children.Add(opPresetRow);

            // Color swatches
            stack.Children.Add(new TextBlock
            {
                Text = "贴纸颜色",
                FontSize = 11,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9AA4B2")),
                Margin = new Thickness(0, 0, 0, 6)
            });
            WrapPanel colorsWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            foreach (string hex in PaletteColors)
            {
                string capturedHex = hex;
                Button swatch = new Button
                {
                    Width = 24,
                    Height = 24,
                    Margin = new Thickness(0, 0, 6, 4),
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(capturedHex)),
                    BorderBrush = Brushes.White,
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand
                };
                swatch.Click += delegate
                {
                    NoteData.ColorHex = capturedHex;
                    if (NoteData.IsGoalRoot) _controller.State.RootDefaultColorHex = capturedHex;
                    else _controller.State.BranchDefaultColorHex = capturedHex;
                    ApplyVisualStyle();
                    _controller.RedrawConnectors();
                    _controller.ScheduleSave();
                };
                colorsWrap.Children.Add(swatch);
            }
            stack.Children.Add(colorsWrap);

            // Shapes list
            stack.Children.Add(new TextBlock
            {
                Text = "贴纸形状（内置 + 自定义）",
                FontSize = 11,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9AA4B2")),
                Margin = new Thickness(0, 0, 0, 6)
            });
            stack.Children.Add(_shapeListPanel);

            // Custom shape editor button
            Button btnCustomShape = new Button
            {
                Content = "✏️ 手绘 / 自定义新形状...",
                Margin = new Thickness(0, 8, 0, 0),
                Padding = new Thickness(10, 6, 10, 6),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3B82F6")),
                Foreground = Brushes.White,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btnCustomShape.Click += delegate
            {
                pop.IsOpen = false;
                _controller.OpenCustomShapeEditor(NoteData.Id);
            };
            stack.Children.Add(btnCustomShape);

            card.Child = stack;
            pop.Child = card;
            return pop;
        }

        private static readonly string[,] CoreTextPresets = new string[,]
        {
            { "自动", "AUTO", "#E2E8F0" },
            { "深黑", "#111827", "#CBD5E1" },
            { "炭灰", "#334155", "#CBD5E1" },
            { "藏青", "#1D4ED8", "#60A5FA" },
            { "墨绿", "#047857", "#34D399" },
            { "暗红", "#B91C1C", "#F87171" },
            { "深紫", "#6D28D9", "#A78BFA" },
            { "焦糖", "#C2410C", "#FB923C" },
            { "亮白", "#FFFFFF", "#FFFFFF" },
            { "亮黄", "#FDE047", "#FDE047" },
            { "琥珀", "#F59E0B", "#F59E0B" },
            { "珊瑚", "#FB7185", "#FB7185" },
            { "霓虹粉", "#F472B6", "#F472B6" },
            { "电光紫", "#C084FC", "#C084FC" },
            { "天青蓝", "#38BDF8", "#38BDF8" },
            { "荧光绿", "#34D399", "#34D399" },
            { "薄荷青", "#2DD4BF", "#2DD4BF" }
        };

        private void RefreshTextColorChoices()
        {
            _textColorPanel.Children.Clear();
            string curKey = !string.IsNullOrEmpty(NoteData.TextColorHex) ? NoteData.TextColorHex : "AUTO";

            int count = CoreTextPresets.GetLength(0);
            for (int i = 0; i < count; i++)
            {
                string label = CoreTextPresets[i, 0];
                string colorKey = CoreTextPresets[i, 1];
                string labelHex = CoreTextPresets[i, 2];
                bool isActive = string.Equals(curKey, colorKey, StringComparison.OrdinalIgnoreCase);

                StackPanel chipInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (!string.Equals(colorKey, "AUTO", StringComparison.OrdinalIgnoreCase))
                {
                    Ellipse dot = new Ellipse
                    {
                        Width = 8,
                        Height = 8,
                        Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colorKey)),
                        Stroke = new SolidColorBrush(Color.FromArgb(140, 255, 255, 255)),
                        StrokeThickness = 0.8,
                        Margin = new Thickness(0, 0, 4, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    chipInner.Children.Add(dot);
                }
                chipInner.Children.Add(new TextBlock
                {
                    Text = label,
                    FontSize = 10.5,
                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(labelHex)),
                    VerticalAlignment = VerticalAlignment.Center
                });

                Button b = new Button
                {
                    Content = chipInner,
                    Padding = new Thickness(6, 3, 6, 3),
                    Margin = new Thickness(0, 0, 4, 4),
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isActive ? "#1D4ED8" : "#252B3B")),
                    BorderBrush = isActive ? Brushes.White : Brushes.Transparent,
                    BorderThickness = new Thickness(isActive ? 1 : 0),
                    Cursor = Cursors.Hand
                };
                string capturedKey = colorKey;
                b.Click += delegate
                {
                    ApplyTextColorChange(capturedKey);
                    RefreshTextColorChoices();
                };
                _textColorPanel.Children.Add(b);
            }

            // Custom Windows Color Picker button!
            Button customBtn = new Button
            {
                Content = "🎨 自选颜色",
                FontSize = 10.5,
                Padding = new Thickness(6, 3, 6, 3),
                Margin = new Thickness(0, 0, 4, 4),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            customBtn.Click += delegate
            {
                System.Windows.Forms.ColorDialog dlg = new System.Windows.Forms.ColorDialog();
                dlg.FullOpen = true;
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    System.Drawing.Color dc = dlg.Color;
                    string hex = string.Format("#{0:X2}{1:X2}{2:X2}", dc.R, dc.G, dc.B);
                    ApplyTextColorChange(hex);
                    RefreshTextColorChoices();
                }
            };
            _textColorPanel.Children.Add(customBtn);
        }

        private void ApplyTextColorChange(string colorKey)
        {
            NoteData.TextColorHex = colorKey;
            if (NoteData.IsGoalRoot) _controller.State.RootDefaultTextColorHex = colorKey;
            else _controller.State.BranchDefaultTextColorHex = colorKey;
            ApplyVisualStyle();
            _controller.ScheduleSave();
        }

        private double GetEffectiveCoreFontSize()
        {
            double fallback = NoteData.IsGoalRoot ? _controller.State.RootDefaultFontSize : _controller.State.BranchDefaultFontSize;
            double s = NoteData.CoreFontSize > 0 ? NoteData.CoreFontSize : fallback;
            if (s < 14) s = 24;
            return Math.Max(14, Math.Min(56, s));
        }

        private void ApplyOpacityChange(double newOpacity)
        {
            double clamped = Math.Max(0.0, Math.Min(1.0, Math.Round(newOpacity, 2)));
            NoteData.Opacity = clamped;
            if (NoteData.IsGoalRoot) _controller.State.RootDefaultOpacity = clamped;
            else _controller.State.BranchDefaultOpacity = clamped;
            _opacityValueText.Text = string.Format("{0}%", (int)Math.Round(clamped * 100));
            ApplyVisualStyle();
            _controller.ScheduleSave();
        }

        private void ApplyFontSizeChange(double newSize)
        {
            double clamped = Math.Max(14, Math.Min(56, Math.Round(newSize)));
            NoteData.CoreFontSize = clamped;
            if (NoteData.IsGoalRoot) _controller.State.RootDefaultFontSize = clamped;
            else _controller.State.BranchDefaultFontSize = clamped;
            _fontSizeValueText.Text = string.Format("{0}px", (int)clamped);
            ApplyVisualStyle();
            _controller.ScheduleSave();
        }

        private void ToggleStylePopup()
        {
            if (_stylePopup.IsOpen)
            {
                _stylePopup.IsOpen = false;
                return;
            }
            RefreshTextColorChoices();
            RefreshShapeChoices();
            _pureModeCheck.IsChecked = _controller.State.PureTransparentMode;
            double fs = GetEffectiveCoreFontSize();
            _fontSizeSlider.Value = fs;
            _fontSizeValueText.Text = string.Format("{0}px", (int)fs);
            _opacitySlider.Value = NoteData.Opacity;
            _opacityValueText.Text = string.Format("{0}%", (int)Math.Round(NoteData.Opacity * 100));
            _stylePopup.IsOpen = true;
        }

        private void RefreshShapeChoices()
        {
            _shapeListPanel.Children.Clear();
            List<CustomShapeDef> shapes = ShapeLibrary.GetAllShapes(_controller.State);
            foreach (CustomShapeDef def in shapes)
            {
                CustomShapeDef captured = def;
                bool active = string.Equals(NoteData.ShapeId, captured.Id, StringComparison.OrdinalIgnoreCase);
                Button chip = new Button
                {
                    Content = captured.Name,
                    FontSize = 11,
                    Padding = new Thickness(8, 4, 8, 4),
                    Margin = new Thickness(0, 0, 5, 5),
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(active ? "#2563EB" : "#252B3B")),
                    Foreground = Brushes.White,
                    BorderThickness = new Thickness(active ? 1 : 0),
                    BorderBrush = Brushes.White,
                    Cursor = Cursors.Hand
                };
                chip.Click += delegate
                {
                    NoteData.ShapeId = captured.Id;
                    if (NoteData.IsGoalRoot) _controller.State.RootDefaultShapeId = captured.Id;
                    else _controller.State.BranchDefaultShapeId = captured.Id;
                    ApplyVisualStyle();
                    RefreshShapeChoices();
                    _controller.ScheduleSave();
                };
                _shapeListPanel.Children.Add(chip);
            }
        }

        private Button CreateStageTab(string label, int targetStage)
        {
            Button b = new Button
            {
                Content = label,
                FontSize = 10,
                Padding = new Thickness(6, 1.5, 6, 1.5),
                Margin = new Thickness(0, 0, 4, 0),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            b.Click += delegate { JumpToRefineStage(targetStage); };
            return b;
        }

        private Button CreateIconButton(string glyph, string tooltip)
        {
            return new Button
            {
                Content = glyph,
                ToolTip = tooltip,
                Width = 22,
                Height = 22,
                FontSize = 12,
                Margin = new Thickness(2, 0, 0, 0),
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
        }

        public void SyncFromData()
        {
            _suppressTextSave = true;
            _titleBox.Text = NoteData.Title ?? "";
            _contentBox.Text = NoteData.Content ?? "";
            _suppressTextSave = false;

            int depth = _controller.GetNoteDepth(NoteData.Id);
            if (NoteData.IsGoalRoot || string.IsNullOrEmpty(NoteData.ParentId))
            {
                _badgeText.Text = "🎯 初始目标";
            }
            else
            {
                _badgeText.Text = string.Format("🌿 分支 L{0}", depth);
            }

            // Backward compatibility for notes saved before RefineStage existed
            if (NoteData.RefineStage == 0 && (!string.IsNullOrWhiteSpace(NoteData.Content) || !string.IsNullOrWhiteSpace(NoteData.Title)))
            {
                NoteData.RefineStage = 3;
                if (string.IsNullOrWhiteSpace(NoteData.RawText))
                {
                    NoteData.RawText = string.IsNullOrWhiteSpace(NoteData.Content) ? NoteData.Title : NoteData.Content;
                }
                if (string.IsNullOrWhiteSpace(NoteData.CoreSummary))
                {
                    NoteData.CoreSummary = TextRefiner.SummarizeCoreLocally(NoteData.RawText).Body;
                }
            }

            // Ensure displayed text matches current RefineStage
            _suppressTextSave = true;
            if (NoteData.RefineStage == 3 && !string.IsNullOrWhiteSpace(NoteData.CoreSummary))
            {
                _titleBox.Text = NoteData.CoreSummary;
                _contentBox.Text = NoteData.CoreSummary;
            }
            else if (NoteData.RefineStage == 2 && !string.IsNullOrWhiteSpace(NoteData.RefinedText))
            {
                _titleBox.Text = NoteData.Title ?? "";
                _contentBox.Text = NoteData.RefinedText;
            }
            else if (NoteData.RefineStage == 1 && !string.IsNullOrWhiteSpace(NoteData.RawText))
            {
                _titleBox.Text = NoteData.Title ?? "";
                _contentBox.Text = NoteData.RawText;
            }
            _suppressTextSave = false;

            UpdateChildIndicator();
            UpdateStatusBadge();
            UpdateEmptyOverlayVisibility();
            UpdateRefineStageUi();
            ApplyVisualStyle();
        }

        private bool IsInPureIdleState()
        {
            bool hasContent = !string.IsNullOrWhiteSpace(NoteData.Title) || !string.IsNullOrWhiteSpace(NoteData.Content);
            return _controller.State.PureTransparentMode
                && hasContent
                && !_isHovered
                && !_stylePopup.IsOpen
                && !_isContextMenuOpen
                && !_isDraggingNote
                && !_isResizing;
        }

        private void UpdateRefineStageUi()
        {
            bool hasContent = !string.IsNullOrWhiteSpace(NoteData.Title) || !string.IsNullOrWhiteSpace(NoteData.Content);
            bool pureIdle = IsInPureIdleState();

            _headerPanel.Visibility = pureIdle ? Visibility.Collapsed : Visibility.Visible;
            _footerPanel.Visibility = pureIdle ? Visibility.Collapsed : Visibility.Visible;
            _stageTabsPanel.Visibility = (!pureIdle && hasContent) ? Visibility.Visible : Visibility.Collapsed;

            if (_pureModeBtn != null)
            {
                _pureModeBtn.Content = _controller.State.PureTransparentMode ? "纯" : "卡";
                _pureModeBtn.ToolTip = _controller.State.PureTransparentMode
                    ? "当前：纯净透明模式（点我切回常驻卡片模式）"
                    : "当前：常规贴纸卡片（点我切为纯净透明大字模式）";
            }

            if (_isRefining)
            {
                _refineStepBtn.Content = "⏳ 提炼中...";
                _refineStepBtn.Background = new SolidColorBrush(Color.FromArgb(140, 59, 130, 246));
                _refineStepBtn.Foreground = Brushes.White;
                return;
            }

            int stage = hasContent ? Math.Max(1, NoteData.RefineStage) : 0;
            if (stage == 0)
            {
                _refineStepBtn.Content = "⚡ 抓取目标";
                _refineStepBtn.Background = new SolidColorBrush(Color.FromArgb(185, 37, 99, 235));
                _refineStepBtn.Foreground = Brushes.White;
            }
            else if (stage == 1)
            {
                _refineStepBtn.Content = "✨ 精准表达";
                _refineStepBtn.Background = new SolidColorBrush(Color.FromArgb(200, 124, 58, 237));
                _refineStepBtn.Foreground = Brushes.White;
            }
            else if (stage == 2)
            {
                _refineStepBtn.Content = "🎯 提炼10字";
                _refineStepBtn.Background = new SolidColorBrush(Color.FromArgb(205, 5, 150, 105));
                _refineStepBtn.Foreground = Brushes.White;
            }
            else
            {
                _refineStepBtn.Content = "↺ 看原文";
                _refineStepBtn.Background = new SolidColorBrush(Color.FromArgb(135, 71, 85, 105));
                _refineStepBtn.Foreground = Brushes.White;
            }

            // Style stage tabs
            StyleStageTab(_tabRawBtn, stage == 1, !string.IsNullOrWhiteSpace(NoteData.RawText));
            StyleStageTab(_tabRefinedBtn, stage == 2, !string.IsNullOrWhiteSpace(NoteData.RefinedText));
            StyleStageTab(_tabCoreBtn, stage == 3, !string.IsNullOrWhiteSpace(NoteData.CoreSummary));

            // Focus headline typography in Stage 3 ("核心") or Pure Idle!
            if (stage == 3 || pureIdle)
            {
                _titleBox.Visibility = Visibility.Collapsed;
                _contentBox.FontSize = GetEffectiveCoreFontSize();
                _contentBox.FontWeight = FontWeights.Bold;
                _contentBox.TextAlignment = TextAlignment.Center;
                _contentBox.HorizontalContentAlignment = HorizontalAlignment.Center;
                _contentBox.VerticalContentAlignment = VerticalAlignment.Center;
                _contentBox.VerticalScrollBarVisibility = pureIdle ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;
                if (pureIdle)
                {
                    SolidColorBrush curBrush = ResolveCoreTextBrush(true);
                    Color c = curBrush.Color;
                    bool isDarkText = (c.R * 0.299 + c.G * 0.587 + c.B * 0.114) < 145;
                    _contentBox.Effect = isDarkText ? _hudLightHalo : _hudDarkShadow;
                }
                else
                {
                    _contentBox.Effect = null;
                }
            }
            else
            {
                _titleBox.Visibility = Visibility.Visible;
                _contentBox.FontSize = 12;
                _contentBox.FontWeight = FontWeights.Normal;
                _contentBox.TextAlignment = TextAlignment.Left;
                _contentBox.HorizontalContentAlignment = HorizontalAlignment.Left;
                _contentBox.VerticalContentAlignment = VerticalAlignment.Top;
                _contentBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                _contentBox.Effect = null;
            }
        }

        private void StyleStageTab(Button btn, bool isActive, bool isReady)
        {
            if (isActive)
            {
                btn.Background = new SolidColorBrush(Color.FromArgb(215, 37, 99, 235));
                btn.Foreground = Brushes.White;
                btn.FontWeight = FontWeights.Bold;
            }
            else if (isReady)
            {
                btn.Background = new SolidColorBrush(Color.FromArgb(55, 0, 0, 0));
                btn.Foreground = _badgeText.Foreground;
                btn.FontWeight = FontWeights.Normal;
            }
            else
            {
                btn.Background = new SolidColorBrush(Color.FromArgb(24, 0, 0, 0));
                btn.Foreground = _badgeText.Foreground;
                btn.FontWeight = FontWeights.Normal;
            }
        }

        public void AdvanceRefineStep()
        {
            if (_isRefining) return;

            bool empty = string.IsNullOrWhiteSpace(NoteData.Title) && string.IsNullOrWhiteSpace(NoteData.Content);
            if (empty || NoteData.RefineStage == 0)
            {
                // Click 1: Auto-capture original spoken goal
                AutoFillGoal(false);
                return;
            }

            if (NoteData.RefineStage == 1)
            {
                // Click 2: Refine spoken speech into clear structured requirement
                JumpToRefineStage(2);
                return;
            }

            if (NoteData.RefineStage == 2)
            {
                // Click 3: Distill into ~10-char core one-liner
                JumpToRefineStage(3);
                return;
            }

            // Click 4: Cycle back to Stage 1 raw text
            JumpToRefineStage(1);
        }

        public void JumpToRefineStage(int targetStage)
        {
            if (_isRefining) return;

            if (targetStage == 1)
            {
                string raw = !string.IsNullOrWhiteSpace(NoteData.RawText) ? NoteData.RawText : NoteData.Content;
                if (string.IsNullOrWhiteSpace(raw))
                {
                    AutoFillGoal(false);
                    return;
                }
                _suppressTextSave = true;
                NoteData.RefineStage = 1;
                NoteData.Title = GoalExtractor.MakeConciseTitle(raw, 22);
                NoteData.Content = raw;
                _titleBox.Text = NoteData.Title;
                _contentBox.Text = NoteData.Content;
                _suppressTextSave = false;
                UpdateRefineStageUi();
                ShowToast("已切回第 1 层：原始口语发言");
                _controller.ScheduleSave();
                return;
            }

            if (targetStage == 2)
            {
                if (!string.IsNullOrWhiteSpace(NoteData.RefinedText))
                {
                    _suppressTextSave = true;
                    NoteData.RefineStage = 2;
                    NoteData.Content = NoteData.RefinedText;
                    NoteData.Title = GoalExtractor.MakeConciseTitle(NoteData.RefinedText.Replace("【核心目标】", ""), 20);
                    _titleBox.Text = NoteData.Title;
                    _contentBox.Text = NoteData.Content;
                    _suppressTextSave = false;
                    UpdateRefineStageUi();
                    ShowToast("已切到第 2 层：精准需求描述");
                    _controller.ScheduleSave();
                    return;
                }

                string sourceRaw = !string.IsNullOrWhiteSpace(NoteData.RawText) ? NoteData.RawText : NoteData.Content;
                if (string.IsNullOrWhiteSpace(sourceRaw))
                {
                    ShowToast("请先抓取或输入口语内容");
                    return;
                }

                NoteData.RawText = sourceRaw;
                _isRefining = true;
                UpdateRefineStageUi();

                TextRefiner.RefineRequirementAsync(sourceRaw, _controller.State, delegate(RefineResult res)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _isRefining = false;
                        _suppressTextSave = true;
                        NoteData.RefineStage = 2;
                        NoteData.RefinedText = res.Body;
                        NoteData.Title = string.IsNullOrWhiteSpace(res.Title) ? NoteData.Title : res.Title;
                        NoteData.Content = res.Body;
                        _titleBox.Text = NoteData.Title;
                        _contentBox.Text = NoteData.Content;
                        _suppressTextSave = false;
                        UpdateEmptyOverlayVisibility();
                        UpdateRefineStageUi();
                        ShowToast(res.NoteMessage);
                        _controller.ScheduleSave();
                    }));
                });
                return;
            }

            if (targetStage == 3)
            {
                if (!string.IsNullOrWhiteSpace(NoteData.CoreSummary))
                {
                    _suppressTextSave = true;
                    NoteData.RefineStage = 3;
                    NoteData.Title = NoteData.CoreSummary;
                    NoteData.Content = NoteData.CoreSummary;
                    _titleBox.Text = NoteData.Title;
                    _contentBox.Text = NoteData.Content;
                    _suppressTextSave = false;
                    UpdateRefineStageUi();
                    ShowToast("已切到第 3 层：10字核心一句话");
                    _controller.ScheduleSave();
                    return;
                }

                string src = !string.IsNullOrWhiteSpace(NoteData.RefinedText)
                    ? NoteData.RefinedText
                    : (!string.IsNullOrWhiteSpace(NoteData.RawText) ? NoteData.RawText : NoteData.Content);

                if (string.IsNullOrWhiteSpace(src))
                {
                    ShowToast("请先抓取或输入内容");
                    return;
                }

                _isRefining = true;
                UpdateRefineStageUi();

                TextRefiner.SummarizeCoreAsync(src, _controller.State, delegate(RefineResult res)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _isRefining = false;
                        _suppressTextSave = true;
                        NoteData.RefineStage = 3;
                        NoteData.CoreSummary = res.Body;
                        NoteData.Title = res.Body;
                        NoteData.Content = res.Body;
                        _titleBox.Text = NoteData.Title;
                        _contentBox.Text = NoteData.Content;
                        _suppressTextSave = false;
                        UpdateEmptyOverlayVisibility();
                        UpdateRefineStageUi();
                        ShowToast(res.NoteMessage);
                        _controller.ScheduleSave();
                    }));
                });
            }
        }

        public void UpdateChildIndicator()
        {
            int childCount = _controller.GetDirectChildCount(NoteData.Id);
            if (childCount > 0)
            {
                _collapseBtn.Visibility = Visibility.Visible;
                _collapseBtn.Content = NoteData.ChildrenCollapsed ? string.Format("▸{0}", childCount) : "▾";
                _collapseBtn.ToolTip = NoteData.ChildrenCollapsed ? "展开子分支贴纸" : "折叠子分支贴纸";
            }
            else
            {
                _collapseBtn.Visibility = Visibility.Collapsed;
            }
        }

        private void UpdateEmptyOverlayVisibility()
        {
            bool empty = string.IsNullOrWhiteSpace(NoteData.Title) && string.IsNullOrWhiteSpace(NoteData.Content);
            _emptyCtaOverlay.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            if (empty)
            {
                if (NoteData.IsGoalRoot || string.IsNullOrEmpty(NoteData.ParentId))
                {
                    _emptyCtaText.Text = "⚡ 点第1下：自动抓对话最初目标\n✨ 点第2下：把口语精准成清晰需求\n🎯 点第3下：提炼成10字左右核心句";
                }
                else
                {
                    _emptyCtaText.Text = "🌿 子话题分支贴纸\n点我抓取当前话题 → 再点精准化 → 再点10字总结";
                }
            }
        }

        private void UpdateStatusBadge()
        {
            if (NoteData.Status == "done")
            {
                _statusBtn.Content = "✓ 已完成";
                _statusBtn.Background = new SolidColorBrush(Color.FromArgb(65, 22, 163, 74));
            }
            else if (NoteData.Status == "parked")
            {
                _statusBtn.Content = "⏸ 暂存支线";
                _statusBtn.Background = new SolidColorBrush(Color.FromArgb(65, 234, 88, 12));
            }
            else
            {
                _statusBtn.Content = "● 进行中";
                _statusBtn.Background = new SolidColorBrush(Color.FromArgb(45, 37, 99, 235));
            }
        }

        private void CycleStatus()
        {
            if (NoteData.Status == "active") NoteData.Status = "done";
            else if (NoteData.Status == "done") NoteData.Status = "parked";
            else NoteData.Status = "active";

            UpdateStatusBadge();
            _controller.ScheduleSave();
        }

        public void ApplyVisualStyle()
        {
            CustomShapeDef shape = ShapeLibrary.FindShape(_controller.State, NoteData.ShapeId);
            _shapePath.Data = ShapeLibrary.ParseGeometrySafe(shape.PathData);

            bool pureIdle = IsInPureIdleState();

            if (pureIdle)
            {
                // Completely invisible hit-testable surface (alpha=1) so MouseEnter triggers smoothly!
                _shapePath.Fill = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
                _shapePath.Stroke = Brushes.Transparent;
                _shapePath.Effect = null;
                _foldAccentPath.Visibility = Visibility.Collapsed;
                _contentHost.Margin = new Thickness(8, 6, 8, 6);
                _contentHost.Opacity = 1.0;

                SolidColorBrush hudBrush = ResolveCoreTextBrush(true);
                _contentBox.Foreground = hudBrush;
                _contentBox.CaretBrush = hudBrush;
                UpdateRefineStageUi();
                return;
            }

            _contentHost.Margin = new Thickness(shape.PadLeft, shape.PadTop, shape.PadRight, shape.PadBottom);
            _shapePath.Effect = _cardShadow;

            Color baseColor;
            try
            {
                baseColor = (Color)ColorConverter.ConvertFromString(NoteData.ColorHex);
            }
            catch
            {
                baseColor = (Color)ColorConverter.ConvertFromString("#FFF3A8");
            }

            double op = Math.Max(0.0, Math.Min(1.0, NoteData.Opacity));
            // Keep alpha >= 1 even at 0% so transparent surface remains mouse-hoverable & draggable!
            byte fillAlpha = op <= 0.005 ? (byte)1 : (byte)Math.Round(op * 255);
            byte borderAlpha = op <= 0.005 ? (byte)0 : (byte)Math.Round(Math.Min(1.0, op * 0.9 + 0.1) * 255);

            bool isDark = (baseColor.R * 0.299 + baseColor.G * 0.587 + baseColor.B * 0.114) < 135;
            Color strokeColor = isDark
                ? Color.FromArgb(borderAlpha, 120, 140, 180)
                : Color.FromArgb(borderAlpha, (byte)Math.Max(0, baseColor.R - 45), (byte)Math.Max(0, baseColor.G - 45), (byte)Math.Max(0, baseColor.B - 45));

            _shapePath.Fill = new SolidColorBrush(Color.FromArgb(fillAlpha, baseColor.R, baseColor.G, baseColor.B));
            _shapePath.Stroke = borderAlpha == 0 ? Brushes.Transparent : new SolidColorBrush(strokeColor);
            _shapePath.Effect = op <= 0.05 ? null : _cardShadow;

            if (string.Equals(shape.Id, "sticky_fold", StringComparison.OrdinalIgnoreCase) && op > 0.05)
            {
                _foldAccentPath.Visibility = Visibility.Visible;
                _foldAccentPath.Fill = new SolidColorBrush(Color.FromArgb((byte)(fillAlpha * 0.55), strokeColor.R, strokeColor.G, strokeColor.B));
            }
            else
            {
                _foldAccentPath.Visibility = Visibility.Collapsed;
            }

            SolidColorBrush textBrush = isDark
                ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F1F5F9"))
                : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E2430"));
            SolidColorBrush subTextBrush = isDark
                ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CBD5E1"))
                : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155"));
            SolidColorBrush dividerBrush = isDark
                ? new SolidColorBrush(Color.FromArgb(70, 255, 255, 255))
                : new SolidColorBrush(Color.FromArgb(45, 0, 0, 0));

            _badgeText.Foreground = textBrush;
            _titleBox.Foreground = textBrush;
            _titleBox.CaretBrush = textBrush;
            _titleBox.BorderBrush = dividerBrush;
            _contentBox.Foreground = (NoteData.RefineStage == 3 && !string.Equals(NoteData.TextColorHex, "AUTO", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(NoteData.TextColorHex))
                ? ResolveCoreTextBrush(false)
                : subTextBrush;
            _contentBox.CaretBrush = textBrush;
            _statusBtn.Foreground = textBrush;
            _emptyCtaText.Foreground = textBrush;
            _emptyCtaOverlay.BorderBrush = dividerBrush;
            _emptyCtaOverlay.Background = isDark
                ? new SolidColorBrush(Color.FromArgb(50, 255, 255, 255))
                : new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));

            foreach (UIElement el in _toolbarButtons.Children)
            {
                Button b = el as Button;
                if (b != null) b.Foreground = textBrush;
            }

            // Keep text crisp even when background is fully transparent (0%)!
            _contentHost.Opacity = 0.82 + 0.18 * op;
            UpdateRefineStageUi();
        }

        private SolidColorBrush ResolveCoreTextBrush(bool isPureHud)
        {
            string hex = !string.IsNullOrWhiteSpace(NoteData.TextColorHex) ? NoteData.TextColorHex : "AUTO";
            if (!string.Equals(hex, "AUTO", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                }
                catch { }
            }
            // In Pure Transparent HUD mode, warm yellow for root and bright mint-cyan for branches!
            if (isPureHud)
            {
                return NoteData.IsGoalRoot
                    ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFF3A8"))
                    : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38BDF8"));
            }
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E2430"));
        }

        public void AutoFillGoal(bool forceClipboard)
        {
            bool preferClipboard = forceClipboard || !_controller.IsDockedToAntigravity();
            bool isRoot = NoteData.IsGoalRoot || string.IsNullOrEmpty(NoteData.ParentId);

            if (preferClipboard)
            {
                string clipTitle;
                string clipBody;
                if (GoalExtractor.TryExtractFromClipboard(out clipTitle, out clipBody))
                {
                    if (isRoot)
                    {
                        ApplyGoalAndDefaultCore(clipBody, NoteData.ConversationId);
                        ShowToast("已从剪贴板自动提炼核心目标");
                    }
                    else
                    {
                        ApplyGoalText(clipTitle, clipBody, NoteData.ConversationId);
                        ShowToast("已从剪贴板写入分支话题");
                    }
                    return;
                }
                else if (forceClipboard)
                {
                    ShowToast("剪贴板里还没有文字（请先复制你的首条提问）");
                    return;
                }
            }

            string convId = !string.IsNullOrWhiteSpace(NoteData.ConversationId)
                ? NoteData.ConversationId
                : _controller.ActiveConversationId;

            ConversationGoalInfo targetConv = (!string.IsNullOrWhiteSpace(convId) && !convId.StartsWith("window:", StringComparison.OrdinalIgnoreCase) && !convId.StartsWith("title:", StringComparison.OrdinalIgnoreCase))
                ? GoalExtractor.GetConversationGoalById(convId)
                : GoalExtractor.GetLatestConversationGoal();

            if (targetConv == null && _controller.IsDockedToAntigravity())
            {
                targetConv = GoalExtractor.GetLatestConversationGoal();
            }

            if (targetConv != null)
            {
                if (isRoot)
                {
                    ApplyGoalAndDefaultCore(targetConv.FirstGoalFull, targetConv.ConversationId);
                    ShowToast("已同步对话初始目标（核心）");
                }
                else
                {
                    ApplyGoalText(targetConv.LatestTopicTitle, targetConv.LatestTopicFull, targetConv.ConversationId);
                    ShowToast("已写入当前分支话题原文");
                }
                return;
            }

            ShowToast("请先复制你的首条提问到剪贴板，再点一下 ⚡");
        }

        public void ApplyGoalAndDefaultCore(string rawBody, string convId)
        {
            RefineResult refined = TextRefiner.RefineLocally(rawBody);
            RefineResult core = TextRefiner.SummarizeCoreLocally(refined.Body);

            _suppressTextSave = true;
            NoteData.RawText = rawBody;
            NoteData.RefinedText = refined.Body;
            NoteData.CoreSummary = core.Body;
            NoteData.RefineStage = 3;
            NoteData.Title = core.Body;
            NoteData.Content = core.Body;
            if (!string.IsNullOrEmpty(convId)) NoteData.ConversationId = convId;
            _titleBox.Text = core.Body;
            _contentBox.Text = core.Body;
            _suppressTextSave = false;
            UpdateEmptyOverlayVisibility();
            UpdateRefineStageUi();
            _controller.ScheduleSave();
        }

        public void ApplyGoalText(string title, string body, string convId)
        {
            _suppressTextSave = true;
            NoteData.RefineStage = 1;
            NoteData.RawText = body;
            NoteData.RefinedText = "";
            NoteData.CoreSummary = "";
            NoteData.Title = title;
            NoteData.Content = body;
            if (!string.IsNullOrEmpty(convId)) NoteData.ConversationId = convId;
            _titleBox.Text = title;
            _contentBox.Text = body;
            _suppressTextSave = false;
            UpdateEmptyOverlayVisibility();
            UpdateRefineStageUi();
            _controller.ScheduleSave();
        }

        private void AutoButton_RightClick(object sender, MouseButtonEventArgs e)
        {
            ContextMenu menu = new ContextMenu();
            List<ConversationGoalInfo> recent = GoalExtractor.GetRecentConversations(6);

            MenuItem reGrabItem = new MenuItem { Header = "⚡ 重新抓取当前对话原文" };
            reGrabItem.Click += delegate { AutoFillGoal(false); };
            menu.Items.Add(reGrabItem);

            MenuItem clipItem = new MenuItem { Header = "📋 从剪贴板导入目标（适用网页端 AI）" };
            clipItem.Click += delegate { AutoFillGoal(true); };
            menu.Items.Add(clipItem);

            MenuItem aiCfgItem = new MenuItem { Header = "🤖 配置 AI 精炼大模型接口（可选）" };
            aiCfgItem.Click += delegate { _controller.OpenAiSettings(); };
            menu.Items.Add(aiCfgItem);

            if (recent.Count > 0)
            {
                menu.Items.Add(new Separator());
                foreach (ConversationGoalInfo conv in recent)
                {
                    ConversationGoalInfo captured = conv;
                    MenuItem item = new MenuItem
                    {
                        Header = string.Format("🎯 [{0}] {1}", captured.LastUpdated.ToString("HH:mm"), captured.FirstGoalTitle)
                    };
                    item.Click += delegate
                    {
                        if (NoteData.IsGoalRoot)
                        {
                            _controller.SwitchActiveConversation(captured.ConversationId, captured.FirstGoalTitle, true);
                        }
                        else
                        {
                            ApplyGoalText(captured.FirstGoalTitle, captured.FirstGoalFull, captured.ConversationId);
                            ShowToast("已载入该对话原文");
                        }
                    };
                    menu.Items.Add(item);
                }
            }

            menu.IsOpen = true;
            e.Handled = true;
        }

        private void OpenQuickMenu(UIElement target)
        {
            ContextMenu menu = _controller.BuildGlobalContextMenu(NoteData.Id);
            menu.PlacementTarget = target;
            _isContextMenuOpen = true;
            menu.Closed += delegate
            {
                _isContextMenuOpen = false;
                if (!IsMouseOver)
                {
                    _isHovered = false;
                    ApplyVisualStyle();
                }
            };
            menu.IsOpen = true;
        }

        public void ShowToast(string message)
        {
            _toastText.Text = message;
            _toastBorder.Visibility = Visibility.Visible;
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        // --- Dragging logic ---
        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is Button) return;
            _isDraggingNote = true;
            _dragStartScreen = PointToScreen(e.GetPosition(this));
            _dragStartLeft = Left;
            _dragStartTop = Top;
            _lastDragLeft = Left;
            _lastDragTop = Top;
            ((UIElement)sender).CaptureMouse();
            e.Handled = true;
        }

        private void Header_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDraggingNote) return;
            Point curScreen = PointToScreen(e.GetPosition(this));
            double scaleX, scaleY;
            GetDpiScale(out scaleX, out scaleY);

            double newLeft = _dragStartLeft + (curScreen.X - _dragStartScreen.X) / scaleX;
            double newTop = _dragStartTop + (curScreen.Y - _dragStartScreen.Y) / scaleY;
            double deltaX = newLeft - _lastDragLeft;
            double deltaY = newTop - _lastDragTop;

            Left = newLeft;
            Top = newTop;
            _lastDragLeft = newLeft;
            _lastDragTop = newTop;

            _controller.OnNoteMovedByUser(NoteData.Id, deltaX, deltaY);
        }

        private void Header_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDraggingNote) return;
            _isDraggingNote = false;
            ((UIElement)sender).ReleaseMouseCapture();
            _controller.OnNoteDragEnded(NoteData.Id);
        }

        // --- Resizing logic ---
        private void ResizeGrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _isResizing = true;
            _resizeStartScreen = PointToScreen(e.GetPosition(this));
            _resizeStartW = Width;
            _resizeStartH = Height;
            ((UIElement)sender).CaptureMouse();
            e.Handled = true;
        }

        private void ResizeGrip_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isResizing) return;
            Point curScreen = PointToScreen(e.GetPosition(this));
            double scaleX, scaleY;
            GetDpiScale(out scaleX, out scaleY);

            double newW = Math.Max(200, Math.Min(680, _resizeStartW + (curScreen.X - _resizeStartScreen.X) / scaleX));
            double newH = Math.Max(160, Math.Min(620, _resizeStartH + (curScreen.Y - _resizeStartScreen.Y) / scaleY));
            Width = newW;
            Height = newH;
            NoteData.Width = newW;
            NoteData.Height = newH;
            _controller.RedrawConnectors();
        }

        private void ResizeGrip_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isResizing) return;
            _isResizing = false;
            ((UIElement)sender).ReleaseMouseCapture();
            _controller.ScheduleSave();
        }

        private void GetDpiScale(out double scaleX, out double scaleY)
        {
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                Matrix m = src.CompositionTarget.TransformToDevice;
                scaleX = m.M11;
                scaleY = m.M22;
                return;
            }
            Win32Helper.GetSystemDpiScale(out scaleX, out scaleY);
        }
    }
}
