using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ChatStickies
{
    public class ConnectorOverlayWindow : Window
    {
        private readonly Canvas _canvas;

        public ConnectorOverlayWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            IsHitTestVisible = false;
            Focusable = false;
            ShowActivated = false;

            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;

            _canvas = new Canvas
            {
                Background = Brushes.Transparent,
                IsHitTestVisible = false
            };
            Content = _canvas;

            SourceInitialized += delegate
            {
                IntPtr hWnd = new WindowInteropHelper(this).Handle;
                Win32Helper.MakeWindowClickThrough(hWnd);
            };
        }

        public void SyncVirtualScreenBounds()
        {
            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;
        }

        public void RedrawConnections(Dictionary<string, StickyNoteWindow> windows, bool showConnectors)
        {
            _canvas.Children.Clear();
            if (!showConnectors || windows == null || windows.Count < 2)
            {
                return;
            }

            double originX = Left;
            double originY = Top;

            foreach (KeyValuePair<string, StickyNoteWindow> kv in windows)
            {
                StickyNoteWindow childWin = kv.Value;
                if (childWin == null || childWin.Visibility != Visibility.Visible) continue;
                string parentId = childWin.NoteData.ParentId;
                if (string.IsNullOrEmpty(parentId)) continue;

                StickyNoteWindow parentWin;
                if (!windows.TryGetValue(parentId, out parentWin)) continue;
                if (parentWin == null || parentWin.Visibility != Visibility.Visible) continue;

                Point pCenter = new Point(
                    parentWin.Left + parentWin.ActualWidth / 2.0 - originX,
                    parentWin.Top + parentWin.ActualHeight / 2.0 - originY);
                Point cCenter = new Point(
                    childWin.Left + childWin.ActualWidth / 2.0 - originX,
                    childWin.Top + childWin.ActualHeight / 2.0 - originY);

                // Pick anchor edges depending on relative direction
                Point startPt;
                Point endPt;
                double dx = cCenter.X - pCenter.X;
                double dy = cCenter.Y - pCenter.Y;

                if (Math.Abs(dx) >= Math.Abs(dy))
                {
                    if (dx >= 0)
                    {
                        startPt = new Point(parentWin.Left + parentWin.ActualWidth - 10 - originX, pCenter.Y);
                        endPt = new Point(childWin.Left + 10 - originX, cCenter.Y);
                    }
                    else
                    {
                        startPt = new Point(parentWin.Left + 10 - originX, pCenter.Y);
                        endPt = new Point(childWin.Left + childWin.ActualWidth - 10 - originX, cCenter.Y);
                    }
                }
                else
                {
                    if (dy >= 0)
                    {
                        startPt = new Point(pCenter.X, parentWin.Top + parentWin.ActualHeight - 10 - originY);
                        endPt = new Point(cCenter.X, childWin.Top + 10 - originY);
                    }
                    else
                    {
                        startPt = new Point(pCenter.X, parentWin.Top + 10 - originY);
                        endPt = new Point(cCenter.X, childWin.Top + childWin.ActualHeight - 10 - originY);
                    }
                }

                // Cubic bezier control points
                double curve = Math.Max(36, Math.Min(120, Math.Sqrt(dx * dx + dy * dy) * 0.38));
                Point cp1;
                Point cp2;
                if (Math.Abs(dx) >= Math.Abs(dy))
                {
                    double dir = dx >= 0 ? 1 : -1;
                    cp1 = new Point(startPt.X + dir * curve, startPt.Y);
                    cp2 = new Point(endPt.X - dir * curve, endPt.Y);
                }
                else
                {
                    double dir = dy >= 0 ? 1 : -1;
                    cp1 = new Point(startPt.X, startPt.Y + dir * curve);
                    cp2 = new Point(endPt.X, endPt.Y - dir * curve);
                }

                Color accent = ParseAccentColor(childWin.NoteData.ColorHex);
                PathGeometry geom = new PathGeometry();
                PathFigure fig = new PathFigure { StartPoint = startPt, IsClosed = false };
                fig.Segments.Add(new BezierSegment(cp1, cp2, endPt, true));
                geom.Figures.Add(fig);

                // Soft outer glow stroke
                Path glowPath = new Path
                {
                    Data = geom,
                    Stroke = new SolidColorBrush(Color.FromArgb(70, accent.R, accent.G, accent.B)),
                    StrokeThickness = 6.5,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                _canvas.Children.Add(glowPath);

                // Main dashed connector
                Path mainPath = new Path
                {
                    Data = geom,
                    Stroke = new SolidColorBrush(Color.FromArgb(215, accent.R, accent.G, accent.B)),
                    StrokeThickness = 2.4,
                    StrokeDashArray = new DoubleCollection(new double[] { 5, 3 }),
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                _canvas.Children.Add(mainPath);

                // Anchor dots
                DrawDot(startPt, Color.FromArgb(220, 255, 255, 255), accent, 7);
                DrawDot(endPt, accent, Colors.White, 9);
            }
        }

        private void DrawDot(Point pt, Color fill, Color stroke, double size)
        {
            Ellipse dot = new Ellipse
            {
                Width = size,
                Height = size,
                Fill = new SolidColorBrush(fill),
                Stroke = new SolidColorBrush(stroke),
                StrokeThickness = 1.6
            };
            Canvas.SetLeft(dot, pt.X - size / 2.0);
            Canvas.SetTop(dot, pt.Y - size / 2.0);
            _canvas.Children.Add(dot);
        }

        private Color ParseAccentColor(string hex)
        {
            try
            {
                Color c = (Color)ColorConverter.ConvertFromString(hex);
                // Darken pastel colors slightly so connector stands out on light/dark chat windows
                if ((c.R + c.G + c.B) > 600)
                {
                    return Color.FromRgb(
                        (byte)Math.Max(0, c.R - 55),
                        (byte)Math.Max(0, c.G - 55),
                        (byte)Math.Max(0, c.B - 55));
                }
                return Color.FromRgb(96, 165, 250);
            }
            catch
            {
                return Color.FromRgb(250, 204, 21);
            }
        }
    }
}
