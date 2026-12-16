using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace ChatStickies
{
    public static class ShapeLibrary
    {
        private static List<CustomShapeDef> _builtIns;

        public static List<CustomShapeDef> GetBuiltInShapes()
        {
            if (_builtIns != null) return _builtIns;

            _builtIns = new List<CustomShapeDef>();

            _builtIns.Add(MakeBuiltIn(
                "sticky_fold", "折角便签",
                "M 3,0 L 82,0 L 100,18 L 100,97 Q 100,100 97,100 L 3,100 Q 0,100 0,97 L 0,3 Q 0,0 3,0 Z",
                14, 12, 16, 12));

            _builtIns.Add(MakeBuiltIn(
                "rounded_glass", "圆角玻璃",
                "M 10,0 L 90,0 Q 100,0 100,10 L 100,90 Q 100,100 90,100 L 10,100 Q 0,100 0,90 L 0,10 Q 0,0 10,0 Z",
                16, 14, 16, 14));

            _builtIns.Add(MakeBuiltIn(
                "speech_bubble", "对话气泡",
                "M 9,0 L 91,0 Q 100,0 100,9 L 100,77 Q 100,86 91,86 L 34,86 L 14,100 L 21,86 L 9,86 Q 0,86 0,77 L 0,9 Q 0,0 9,0 Z",
                16, 12, 16, 30));

            _builtIns.Add(MakeBuiltIn(
                "torn_note", "手撕纸条",
                "M 2,0 L 98,0 Q 100,0 100,2 L 100,92 L 94,98 L 88,92 L 82,99 L 76,92 L 70,98 L 64,92 L 58,99 L 52,92 L 46,98 L 40,92 L 34,99 L 28,92 L 22,98 L 16,92 L 10,99 L 4,92 L 0,96 L 0,2 Q 0,0 2,0 Z",
                14, 12, 14, 22));

            _builtIns.Add(MakeBuiltIn(
                "ticket", "票券贴纸",
                "M 12,0 L 88,0 Q 100,0 100,12 L 100,40 Q 92,45 92,50 Q 92,55 100,60 L 100,88 Q 100,100 88,100 L 12,100 Q 0,100 0,88 L 0,60 Q 8,55 8,50 Q 8,45 0,40 L 0,12 Q 0,0 12,0 Z",
                20, 12, 20, 12));

            _builtIns.Add(MakeBuiltIn(
                "chamfer_hud", "切角卡片",
                "M 14,0 L 100,0 L 100,84 L 86,100 L 0,100 L 0,16 Z",
                18, 14, 18, 16));

            _builtIns.Add(MakeBuiltIn(
                "hexagon", "六边形",
                "M 15,0 L 85,0 L 100,50 L 85,100 L 15,100 L 0,50 Z",
                30, 14, 30, 14));

            _builtIns.Add(MakeBuiltIn(
                "cloud", "云朵贴纸",
                "M 22,86 C 8,86 0,76 0,64 C 0,54 6,46 14,43 C 12,26 24,10 42,10 C 52,10 61,15 66,22 C 72,18 82,20 87,28 C 96,32 100,42 100,54 C 100,72 88,86 72,86 Z",
                26, 26, 24, 26));

            _builtIns.Add(MakeBuiltIn(
                "badge_shield", "徽章书签",
                "M 8,0 L 92,0 Q 100,0 100,8 L 100,76 L 50,100 L 0,76 L 0,8 Q 0,0 8,0 Z",
                16, 12, 16, 36));

            return _builtIns;
        }

        private static CustomShapeDef MakeBuiltIn(string id, string name, string path, double pl, double pt, double pr, double pb)
        {
            CustomShapeDef def = new CustomShapeDef();
            def.Id = id;
            def.Name = name;
            def.PathData = path;
            def.PadLeft = pl;
            def.PadTop = pt;
            def.PadRight = pr;
            def.PadBottom = pb;
            def.IsBuiltIn = true;
            return def;
        }

        public static List<CustomShapeDef> GetAllShapes(AppState state)
        {
            List<CustomShapeDef> all = new List<CustomShapeDef>();
            all.AddRange(GetBuiltInShapes());
            if (state != null && state.CustomShapes != null)
            {
                all.AddRange(state.CustomShapes);
            }
            return all;
        }

        public static CustomShapeDef FindShape(AppState state, string shapeId)
        {
            List<CustomShapeDef> all = GetAllShapes(state);
            foreach (CustomShapeDef def in all)
            {
                if (string.Equals(def.Id, shapeId, StringComparison.OrdinalIgnoreCase))
                {
                    return def;
                }
            }
            return all[0];
        }

        public static Geometry ParseGeometrySafe(string pathData)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(pathData))
                {
                    return Geometry.Parse(GetBuiltInShapes()[0].PathData);
                }
                Geometry g = Geometry.Parse(pathData);
                return g;
            }
            catch
            {
                return Geometry.Parse(GetBuiltInShapes()[0].PathData);
            }
        }

        public static string BuildNormalizedPathFromPoints(List<Point> points)
        {
            if (points == null || points.Count < 3)
            {
                return "";
            }

            double minX = double.MaxValue;
            double minY = double.MaxValue;
            double maxX = double.MinValue;
            double maxY = double.MinValue;

            foreach (Point p in points)
            {
                if (p.X < minX) minX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.X > maxX) maxX = p.X;
                if (p.Y > maxY) maxY = p.Y;
            }

            double w = maxX - minX;
            double h = maxY - minY;
            if (w < 8 || h < 8)
            {
                return "";
            }

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < points.Count; i++)
            {
                double nx = ((points[i].X - minX) / w) * 100.0;
                double ny = ((points[i].Y - minY) / h) * 100.0;
                string cmd = i == 0 ? "M " : " L ";
                sb.Append(cmd);
                sb.Append(nx.ToString("0.##", CultureInfo.InvariantCulture));
                sb.Append(",");
                sb.Append(ny.ToString("0.##", CultureInfo.InvariantCulture));
            }
            sb.Append(" Z");
            return sb.ToString();
        }

        public static List<Point> SimplifyPolyline(List<Point> points, double tolerance)
        {
            if (points == null || points.Count < 4) return points;
            return DouglasPeucker(points, 0, points.Count - 1, tolerance);
        }

        private static List<Point> DouglasPeucker(List<Point> pts, int first, int last, double tol)
        {
            double maxDist = 0;
            int index = first;
            for (int i = first + 1; i < last; i++)
            {
                double d = PerpendicularDistance(pts[i], pts[first], pts[last]);
                if (d > maxDist)
                {
                    maxDist = d;
                    index = i;
                }
            }

            List<Point> res = new List<Point>();
            if (maxDist > tol)
            {
                List<Point> left = DouglasPeucker(pts, first, index, tol);
                List<Point> right = DouglasPeucker(pts, index, last, tol);
                for (int i = 0; i < left.Count - 1; i++) res.Add(left[i]);
                res.AddRange(right);
            }
            else
            {
                res.Add(pts[first]);
                res.Add(pts[last]);
            }
            return res;
        }

        private static double PerpendicularDistance(Point pt, Point lineStart, Point lineEnd)
        {
            double dx = lineEnd.X - lineStart.X;
            double dy = lineEnd.Y - lineStart.Y;
            double mag = Math.Sqrt(dx * dx + dy * dy);
            if (mag < 0.0001)
            {
                return Math.Sqrt(Math.Pow(pt.X - lineStart.X, 2) + Math.Pow(pt.Y - lineStart.Y, 2));
            }
            double area = Math.Abs(dy * pt.X - dx * pt.Y + lineEnd.X * lineStart.Y - lineEnd.Y * lineStart.X);
            return area / mag;
        }
    }
}
