using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ChatStickies
{
    public class ShapeEditorWindow : Window
    {
        private readonly Canvas _drawCanvas;
        private readonly Path _previewPath;
        private readonly TextBox _nameBox;
        private readonly TextBox _svgBox;
        private readonly TextBlock _hintText;
        private readonly RadioButton _rbFreehand;
        private readonly RadioButton _rbPolygon;
        private readonly RadioButton _rbSvg;
        private readonly StackPanel _svgPanel;

        private readonly List<Point> _points = new List<Point>();
        private bool _isDrawingFreehand = false;
        private int _draggingVertexIndex = -1;
        private string _currentPathData = "";

        public CustomShapeDef ResultShape { get; private set; }

        public ShapeEditorWindow()
        {
            Title = "自定义贴纸形状编辑器";
            Width = 540;
            Height = 610;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#161922"));
            Foreground = Brushes.White;
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");

            Grid root = new Grid();
            root.Margin = new Thickness(16);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            // Header
            StackPanel header = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 10) };
            TextBlock titleText = new TextBlock
            {
                Text = "自定义你的贴纸形状",
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            };
            _hintText = new TextBlock
            {
                Text = "按住鼠标左键在画布上自由画出闭合外轮廓，松手后自动生成透明异形贴纸",
                FontSize = 12,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9AA4B2")),
                Margin = new Thickness(0, 4, 0, 0)
            };
            header.Children.Add(titleText);
            header.Children.Add(_hintText);
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // Mode bar
            DockPanel modeBar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            StackPanel radios = new StackPanel { Orientation = Orientation.Horizontal };
            _rbFreehand = CreateModeRadio("自由手绘", true);
            _rbPolygon = CreateModeRadio("多边形捏形", false);
            _rbSvg = CreateModeRadio("粘贴 SVG 路径", false);
            radios.Children.Add(_rbFreehand);
            radios.Children.Add(_rbPolygon);
            radios.Children.Add(_rbSvg);

            StackPanel quickBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button btnStar = CreateSmallButton("星形模板");
            btnStar.Click += delegate { LoadStarTemplate(); };
            Button btnHeart = CreateSmallButton("爱心模板");
            btnHeart.Click += delegate { LoadHeartTemplate(); };
            Button btnClear = CreateSmallButton("清空画布");
            btnClear.Click += delegate { ClearCanvas(); };
            quickBtns.Children.Add(btnStar);
            quickBtns.Children.Add(btnHeart);
            quickBtns.Children.Add(btnClear);

            DockPanel.SetDock(quickBtns, Dock.Right);
            modeBar.Children.Add(quickBtns);
            modeBar.Children.Add(radios);
            Grid.SetRow(modeBar, 1);
            root.Children.Add(modeBar);

            // Canvas + Preview row
            Grid midGrid = new Grid();
            midGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
            midGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border canvasBorder = new Border
            {
                Width = 332,
                Height = 332,
                CornerRadius = new CornerRadius(10),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2E3446")),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10131B")),
                ClipToBounds = true
            };
            _drawCanvas = new Canvas { Width = 330, Height = 330, Background = Brushes.Transparent, Cursor = Cursors.Cross };
            _drawCanvas.MouseLeftButtonDown += Canvas_MouseLeftButtonDown;
            _drawCanvas.MouseMove += Canvas_MouseMove;
            _drawCanvas.MouseLeftButtonUp += Canvas_MouseLeftButtonUp;
            _drawCanvas.MouseRightButtonDown += Canvas_MouseRightButtonDown;
            canvasBorder.Child = _drawCanvas;
            Grid.SetColumn(canvasBorder, 0);
            midGrid.Children.Add(canvasBorder);

            // Right live preview
            StackPanel previewPanel = new StackPanel
            {
                Margin = new Thickness(14, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            previewPanel.Children.Add(new TextBlock
            {
                Text = "实时贴纸预览",
                FontSize = 12,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A8B3C5")),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10)
            });

            Grid previewHost = new Grid { Width = 140, Height = 140, HorizontalAlignment = HorizontalAlignment.Center };
            _previewPath = new Path
            {
                Stretch = Stretch.Fill,
                Fill = new SolidColorBrush(Color.FromArgb(220, 255, 243, 168)),
                Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D4B84A")),
                StrokeThickness = 2
            };
            TextBlock sampleLabel = new TextBlock
            {
                Text = "🎯 初始目标\n贴纸预览",
                FontSize = 11,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#22252A")),
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            previewHost.Children.Add(_previewPath);
            previewHost.Children.Add(sampleLabel);
            previewPanel.Children.Add(previewHost);

            previewPanel.Children.Add(new TextBlock
            {
                Text = "小提示：\n• 多边形模式下可拖动圆点微调\n• 右键圆点可删除锚点\n• 透明边缘自动点击穿透",
                FontSize = 11,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7E8799")),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 16, 0, 0)
            });
            Grid.SetColumn(previewPanel, 1);
            midGrid.Children.Add(previewPanel);

            Grid.SetRow(midGrid, 2);
            root.Children.Add(midGrid);

            // SVG input panel (shown only in SVG mode)
            _svgPanel = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0) };
            _svgPanel.Children.Add(new TextBlock
            {
                Text = "粘贴 SVG Path 数据（例如 M 50,0 L 100,40 L 80,100 L 20,100 L 0,40 Z）：",
                FontSize = 11,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A8B3C5")),
                Margin = new Thickness(0, 0, 0, 4)
            });
            DockPanel svgRow = new DockPanel();
            Button btnApplySvg = CreateSmallButton("预览路径");
            btnApplySvg.Click += delegate { ApplySvgFromBox(); };
            DockPanel.SetDock(btnApplySvg, Dock.Right);
            _svgBox = new TextBox
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E2330")),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#353D52")),
                Padding = new Thickness(6, 4, 6, 4),
                Margin = new Thickness(0, 0, 8, 0),
                Text = "M 50,0 L 100,38 L 82,100 L 18,100 L 0,38 Z"
            };
            svgRow.Children.Add(btnApplySvg);
            svgRow.Children.Add(_svgBox);
            _svgPanel.Children.Add(svgRow);
            Grid.SetRow(_svgPanel, 3);
            root.Children.Add(_svgPanel);

            // Footer: Name + Save/Cancel
            DockPanel footer = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            StackPanel nameStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            nameStack.Children.Add(new TextBlock
            {
                Text = "形状名称：",
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 12,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#C5CEDB"))
            });
            _nameBox = new TextBox
            {
                Width = 170,
                Text = "我的贴纸 " + DateTime.Now.ToString("HHmm"),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E2330")),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#353D52")),
                Padding = new Thickness(6, 4, 6, 4)
            };
            nameStack.Children.Add(_nameBox);

            StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button btnCancel = new Button
            {
                Content = "取消",
                Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#262B3A")),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btnCancel.Click += delegate { DialogResult = false; Close(); };

            Button btnSave = new Button
            {
                Content = "保存并应用到此贴纸",
                Padding = new Thickness(16, 6, 16, 6),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3B82F6")),
                Foreground = Brushes.White,
                FontWeight = FontWeights.SemiBold,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btnSave.Click += SaveButton_Click;

            actions.Children.Add(btnCancel);
            actions.Children.Add(btnSave);

            DockPanel.SetDock(actions, Dock.Right);
            footer.Children.Add(actions);
            footer.Children.Add(nameStack);
            Grid.SetRow(footer, 4);
            root.Children.Add(footer);

            _rbFreehand.Checked += delegate { OnModeChanged(); };
            _rbPolygon.Checked += delegate { OnModeChanged(); };
            _rbSvg.Checked += delegate { OnModeChanged(); };

            LoadPentagonDefault();
        }

        private RadioButton CreateModeRadio(string text, bool isChecked)
        {
            return new RadioButton
            {
                Content = text,
                IsChecked = isChecked,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand
            };
        }

        private Button CreateSmallButton(string text)
        {
            return new Button
            {
                Content = text,
                FontSize = 11,
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(4, 0, 0, 0),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#252B3B")),
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D6DEE8")),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
        }

        private void OnModeChanged()
        {
            if (_rbSvg.IsChecked == true)
            {
                _svgPanel.Visibility = Visibility.Visible;
                _hintText.Text = "输入或粘贴任意 SVG Path 路径字符串，点击「预览路径」立即生效";
                ApplySvgFromBox();
            }
            else if (_rbPolygon.IsChecked == true)
            {
                _svgPanel.Visibility = Visibility.Collapsed;
                _hintText.Text = "左键点击画布添加顶点，拖动蓝色圆点捏出任意形状，右键圆点删除顶点";
                RedrawCanvas();
            }
            else
            {
                _svgPanel.Visibility = Visibility.Collapsed;
                _hintText.Text = "按住鼠标左键在画布上自由画出闭合外轮廓，松手后自动生成透明异形贴纸";
                RedrawCanvas();
            }
        }

        private void LoadPentagonDefault()
        {
            _points.Clear();
            _points.Add(new Point(165, 34));
            _points.Add(new Point(296, 128));
            _points.Add(new Point(248, 290));
            _points.Add(new Point(82, 290));
            _points.Add(new Point(34, 128));
            UpdatePathFromPoints();
            RedrawCanvas();
        }

        private void LoadStarTemplate()
        {
            _points.Clear();
            double cx = 165, cy = 165;
            double outerR = 138, innerR = 78;
            for (int i = 0; i < 10; i++)
            {
                double angle = -Math.PI / 2.0 + i * Math.PI / 5.0;
                double r = (i % 2 == 0) ? outerR : innerR;
                _points.Add(new Point(cx + r * Math.Cos(angle), cy + r * Math.Sin(angle)));
            }
            _rbPolygon.IsChecked = true;
            _nameBox.Text = "星芒贴纸";
            UpdatePathFromPoints();
            RedrawCanvas();
        }

        private void LoadHeartTemplate()
        {
            _rbSvg.IsChecked = true;
            _svgBox.Text = "M 50,96 C 20,76 0,55 0,30 C 0,12 14,0 30,0 C 40,0 46,6 50,14 C 54,6 60,0 70,0 C 86,0 100,12 100,30 C 100,55 80,76 50,96 Z";
            _nameBox.Text = "爱心贴纸";
            ApplySvgFromBox();
        }

        private void ClearCanvas()
        {
            _points.Clear();
            _currentPathData = "";
            _previewPath.Data = null;
            RedrawCanvas();
        }

        private void ApplySvgFromBox()
        {
            string raw = _svgBox.Text != null ? _svgBox.Text.Trim() : "";
            try
            {
                Geometry g = Geometry.Parse(raw);
                _currentPathData = raw;
                _previewPath.Data = g;
                RedrawCanvas();
            }
            catch
            {
                MessageBox.Show("SVG 路径格式不正确，请检查 M/L/C/Q/Z 语法。", "路径解析失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void Canvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_rbSvg.IsChecked == true) return;
            Point pos = e.GetPosition(_drawCanvas);

            if (_rbFreehand.IsChecked == true)
            {
                _points.Clear();
                _points.Add(pos);
                _isDrawingFreehand = true;
                _drawCanvas.CaptureMouse();
                RedrawCanvas();
            }
            else if (_rbPolygon.IsChecked == true)
            {
                int hit = FindHitVertex(pos, 11);
                if (hit >= 0)
                {
                    _draggingVertexIndex = hit;
                    _drawCanvas.CaptureMouse();
                }
                else
                {
                    _points.Add(pos);
                    UpdatePathFromPoints();
                    RedrawCanvas();
                }
            }
        }

        private void Canvas_MouseMove(object sender, MouseEventArgs e)
        {
            Point pos = e.GetPosition(_drawCanvas);
            pos.X = Math.Max(6, Math.Min(_drawCanvas.Width - 6, pos.X));
            pos.Y = Math.Max(6, Math.Min(_drawCanvas.Height - 6, pos.Y));

            if (_isDrawingFreehand && _rbFreehand.IsChecked == true)
            {
                if (_points.Count == 0 || Distance(_points[_points.Count - 1], pos) > 5)
                {
                    _points.Add(pos);
                    RedrawCanvas();
                }
            }
            else if (_draggingVertexIndex >= 0 && _rbPolygon.IsChecked == true)
            {
                _points[_draggingVertexIndex] = pos;
                UpdatePathFromPoints();
                RedrawCanvas();
            }
        }

        private void Canvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_isDrawingFreehand)
            {
                _isDrawingFreehand = false;
                _drawCanvas.ReleaseMouseCapture();
                if (_points.Count >= 4)
                {
                    List<Point> simplified = ShapeLibrary.SimplifyPolyline(_points, 4.5);
                    _points.Clear();
                    _points.AddRange(simplified);
                    UpdatePathFromPoints();
                }
                RedrawCanvas();
            }
            else if (_draggingVertexIndex >= 0)
            {
                _draggingVertexIndex = -1;
                _drawCanvas.ReleaseMouseCapture();
                UpdatePathFromPoints();
                RedrawCanvas();
            }
        }

        private void Canvas_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_rbPolygon.IsChecked != true) return;
            Point pos = e.GetPosition(_drawCanvas);
            int hit = FindHitVertex(pos, 12);
            if (hit >= 0 && _points.Count > 3)
            {
                _points.RemoveAt(hit);
                UpdatePathFromPoints();
                RedrawCanvas();
            }
        }

        private int FindHitVertex(Point p, double radius)
        {
            for (int i = 0; i < _points.Count; i++)
            {
                if (Distance(_points[i], p) <= radius) return i;
            }
            return -1;
        }

        private double Distance(Point a, Point b)
        {
            return Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
        }

        private void UpdatePathFromPoints()
        {
            string data = ShapeLibrary.BuildNormalizedPathFromPoints(_points);
            if (!string.IsNullOrEmpty(data))
            {
                _currentPathData = data;
                _previewPath.Data = ShapeLibrary.ParseGeometrySafe(data);
            }
        }

        private void RedrawCanvas()
        {
            _drawCanvas.Children.Clear();

            // Grid lines
            SolidColorBrush gridBrush = new SolidColorBrush(Color.FromArgb(40, 148, 163, 184));
            for (int i = 33; i < 330; i += 33)
            {
                _drawCanvas.Children.Add(new Line { X1 = i, Y1 = 0, X2 = i, Y2 = 330, Stroke = gridBrush, StrokeThickness = 1 });
                _drawCanvas.Children.Add(new Line { X1 = 0, Y1 = i, X2 = 330, Y2 = i, Stroke = gridBrush, StrokeThickness = 1 });
            }

            // Inner text safe-zone guide
            Rectangle guide = new Rectangle
            {
                Width = 190,
                Height = 160,
                Stroke = new SolidColorBrush(Color.FromArgb(65, 96, 165, 250)),
                StrokeDashArray = new DoubleCollection(new double[] { 4, 4 }),
                StrokeThickness = 1
            };
            Canvas.SetLeft(guide, 70);
            Canvas.SetTop(guide, 85);
            _drawCanvas.Children.Add(guide);

            if (_rbSvg.IsChecked == true && !string.IsNullOrEmpty(_currentPathData))
            {
                Path svgPreview = new Path
                {
                    Width = 260,
                    Height = 260,
                    Stretch = Stretch.Fill,
                    Data = ShapeLibrary.ParseGeometrySafe(_currentPathData),
                    Fill = new SolidColorBrush(Color.FromArgb(75, 59, 130, 246)),
                    Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#60A5FA")),
                    StrokeThickness = 2
                };
                Canvas.SetLeft(svgPreview, 35);
                Canvas.SetTop(svgPreview, 35);
                _drawCanvas.Children.Add(svgPreview);
                return;
            }

            if (_points.Count >= 2)
            {
                Polygon poly = new Polygon
                {
                    Points = new PointCollection(_points),
                    Fill = new SolidColorBrush(Color.FromArgb(70, 250, 204, 21)),
                    Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FACC15")),
                    StrokeThickness = 2
                };
                _drawCanvas.Children.Add(poly);
            }

            if (_rbPolygon.IsChecked == true)
            {
                for (int i = 0; i < _points.Count; i++)
                {
                    Ellipse dot = new Ellipse
                    {
                        Width = 12,
                        Height = 12,
                        Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38BDF8")),
                        Stroke = Brushes.White,
                        StrokeThickness = 1.5
                    };
                    Canvas.SetLeft(dot, _points[i].X - 6);
                    Canvas.SetTop(dot, _points[i].Y - 6);
                    _drawCanvas.Children.Add(dot);
                }
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            if (_rbSvg.IsChecked == true)
            {
                ApplySvgFromBox();
            }
            else
            {
                UpdatePathFromPoints();
            }

            if (string.IsNullOrWhiteSpace(_currentPathData))
            {
                MessageBox.Show("请先在画布上画出一个包含至少 3 个点的形状。", "还没有形状", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            CustomShapeDef def = new CustomShapeDef();
            def.Name = string.IsNullOrWhiteSpace(_nameBox.Text) ? "我的形状" : _nameBox.Text.Trim();
            def.PathData = _currentPathData;
            def.PadLeft = 24;
            def.PadTop = 22;
            def.PadRight = 24;
            def.PadBottom = 22;
            def.IsBuiltIn = false;

            ResultShape = def;
            DialogResult = true;
            Close();
        }
    }
}
