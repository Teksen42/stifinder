using System.Windows;
using System.Windows.Media;

namespace Stifinder.App.Controls;

/// <summary>The landscape for one day: height lines, every fifth one heavier as on a real map, and the highest point.</summary>
internal sealed record Landscape(Geometry Lines, Geometry HeavyLines, Point Summit);

/// <summary>Draws height lines through a made-up landscape. The same day always gives the same landscape.</summary>
internal static class Contours
{
    public const double Width = 1600;
    public const double Height = 560;
    private const int Columns = 133;
    private const int Rows = 47;
    private const int Levels = 15;

    public static Landscape Create(int seed)
    {
        var heights = MakeHeights(new Random(seed), out var summit);
        var light = new StreamGeometry();
        var heavy = new StreamGeometry();
        using (var thin = light.Open())
        using (var thick = heavy.Open())
        {
            for (var level = 1; level < Levels; level++)
            {
                foreach (var line in Trace(heights, (double)level / Levels))
                {
                    Draw(level % 5 == 0 ? thick : thin, line);
                }
            }
        }

        light.Freeze();
        heavy.Freeze();
        return new(light, heavy, summit);
    }

    private static double[,] MakeHeights(Random random, out Point summit)
    {
        // One clear summit to the right of the search field, and lower hills around it.
        var hills = new List<(double X, double Y, double Wide, double Tall, double Top)>
        {
            (0.77 + (random.NextDouble() * 0.1), 0.3 + (random.NextDouble() * 0.2), 0.10, 0.27, 1),
        };
        for (var i = 0; i < 8; i++)
        {
            hills.Add((random.NextDouble(), random.NextDouble(), 0.06 + (random.NextDouble() * 0.13), 0.2 + (random.NextDouble() * 0.3), 0.25 + (random.NextDouble() * 0.5)));
        }

        var tilt = random.NextDouble() * Math.Tau;
        var heights = new double[Columns, Rows];
        var (low, high) = (double.MaxValue, double.MinValue);
        summit = default;
        for (var x = 0; x < Columns; x++)
        {
            for (var y = 0; y < Rows; y++)
            {
                var (u, v) = ((double)x / (Columns - 1), (double)y / (Rows - 1));
                var height = (0.09 * Math.Sin((u * 9) + tilt)) + (0.07 * Math.Cos((v * 5) + (u * 4) + tilt));
                foreach (var hill in hills)
                {
                    var (dx, dy) = ((u - hill.X) / hill.Wide, (v - hill.Y) / hill.Tall);
                    height += hill.Top * Math.Exp(-0.5 * ((dx * dx) + (dy * dy)));
                }

                heights[x, y] = height;
                low = Math.Min(low, height);
                if (height > high)
                {
                    high = height;
                    summit = new Point(u * Width, v * Height);
                }
            }
        }

        for (var x = 0; x < Columns; x++)
        {
            for (var y = 0; y < Rows; y++)
            {
                heights[x, y] = (heights[x, y] - low) / (high - low);
            }
        }

        return heights;
    }

    /// <summary>
    /// Marching squares. Every crossing lies on an edge between two grid points, and an edge is shared by two
    /// squares, so the pieces can be joined into long lines by following the edges.
    /// </summary>
    private static List<List<Point>> Trace(double[,] heights, double level)
    {
        var points = new Dictionary<int, Point>();
        var next = new Dictionary<int, List<int>>();
        for (var x = 0; x < Columns - 1; x++)
        {
            for (var y = 0; y < Rows - 1; y++)
            {
                var crossings = new List<int>(4);
                Cross(x, y, x + 1, y);
                Cross(x + 1, y, x + 1, y + 1);
                Cross(x, y + 1, x + 1, y + 1);
                Cross(x, y, x, y + 1);
                for (var i = 0; i + 1 < crossings.Count; i += 2)
                {
                    Join(crossings[i], crossings[i + 1]);
                    Join(crossings[i + 1], crossings[i]);
                }

                void Cross(int ax, int ay, int bx, int by)
                {
                    var (a, b) = (heights[ax, ay], heights[bx, by]);
                    if (a < level == b < level)
                    {
                        return;
                    }

                    var id = (((ay * Columns) + ax) * 2) + (ay == by ? 1 : 2); // never 0, which means none below
                    var share = (level - a) / (b - a);
                    points[id] = new Point(
                        (ax + ((bx - ax) * share)) * Width / (Columns - 1),
                        (ay + ((by - ay) * share)) * Height / (Rows - 1));
                    crossings.Add(id);
                }
            }
        }

        var lines = new List<List<Point>>();
        var used = new HashSet<int>();

        // Open lines first, from their ends; what is left are closed rings.
        foreach (var start in next.Where(pair => pair.Value.Count == 1).Select(pair => pair.Key).Concat(next.Keys))
        {
            if (!used.Add(start))
            {
                continue;
            }

            var line = new List<Point> { points[start] };
            var here = start;
            while (next[here].Find(other => !used.Contains(other)) is var step && step != 0 && used.Add(step))
            {
                line.Add(points[step]);
                here = step;
            }

            if (next[here].Contains(start) && line.Count > 2)
            {
                line.Add(line[0]);
            }

            if (line.Count > 5)
            {
                lines.Add(line);
            }
        }

        return lines;

        void Join(int from, int to)
        {
            if (!next.TryGetValue(from, out var list))
            {
                next[from] = list = [];
            }

            list.Add(to);
        }
    }

    /// <summary>Curves through the middle of each piece, which takes the grid out of the lines.</summary>
    private static void Draw(StreamGeometryContext context, List<Point> line)
    {
        context.BeginFigure(line[0], isFilled: false, isClosed: false);
        for (var i = 1; i < line.Count - 1; i++)
        {
            var middle = new Point((line[i].X + line[i + 1].X) / 2, (line[i].Y + line[i + 1].Y) / 2);
            context.QuadraticBezierTo(line[i], middle, isStroked: true, isSmoothJoin: true);
        }

        context.LineTo(line[^1], isStroked: true, isSmoothJoin: true);
    }
}
