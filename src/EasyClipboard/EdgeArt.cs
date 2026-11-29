using System.Drawing.Drawing2D;

namespace EasyClipboard;

// Decorative window edges, drawn procedurally in the empty side and bottom margins.
internal static class EdgeArt
{
    public static readonly string[] Styles = ["None", "Vines", "Blossom", "Snow", "Stars", "Autumn", "Ocean", "Bamboo", "Fireflies"];
    public static string Label(string style) => style switch
    {
        "Vines" => "Vines and leaves",
        "Blossom" => "Cherry blossom",
        "Snow" => "Snowfall",
        "Stars" => "Stars",
        "Autumn" => "Autumn leaves",
        "Ocean" => "Ocean waves",
        "Bamboo" => "Bamboo",
        "Fireflies" => "Fireflies",
        _ => "None"
    };

    // Draws in the left, bottom and right margins; the top of the window is already busy.
    // sideTop: where the side art starts, so it stays clear of the busy header.
    public static void Draw(Graphics graphics, Rectangle outer, Padding margins, string style, int sideTop = 0)
    {
        if (style is "None" || Array.IndexOf(Styles, style) < 0 || SystemInformation.HighContrast) return;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var light = Program.LightTheme;
        // "Inward" points from the window edge into its margin band.
        var inset = Rectangle.Inflate(outer, -1, -1);
        (PointF From, PointF To, PointF Inward, int Band)[] edges =
        [
            (new(inset.Left, inset.Top + sideTop), new(inset.Left, inset.Bottom), new(1, 0), margins.Left),
            (new(inset.Left, inset.Bottom), new(inset.Right, inset.Bottom), new(0, -1), margins.Bottom),
            (new(inset.Right, inset.Bottom), new(inset.Right, inset.Top + sideTop), new(-1, 0), margins.Right),
        ];
        var random = new Random(7); // fixed seed: the same edge every repaint
        foreach (var (from, to, inward, band) in edges)
        {
            if (band < 6) continue;
            switch (style)
            {
                case "Vines": Vine(graphics, from, to, inward, band, light, random); break;
                case "Blossom": Branch(graphics, from, to, inward, band, light, random); break;
                case "Snow": Snow(graphics, from, to, inward, band, light, random); break;
                case "Autumn": Autumn(graphics, from, to, inward, band, light, random); break;
                case "Ocean": Ocean(graphics, from, to, inward, band, light, random); break;
                case "Bamboo": Bamboo(graphics, from, to, inward, band, light, random); break;
                case "Fireflies": Fireflies(graphics, from, to, inward, band, light, random); break;
                default: Stars(graphics, from, to, inward, band, light, random); break;
            }
        }
    }

    private static PointF Along(PointF from, PointF to, PointF inward, float t, float depth)
    {
        var length = Distance(from, to);
        var dx = (to.X - from.X) / length;
        var dy = (to.Y - from.Y) / length;
        return new(from.X + dx * t + inward.X * depth, from.Y + dy * t + inward.Y * depth);
    }

    private static float Distance(PointF a, PointF b) => MathF.Max(1, MathF.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)));

    private static void Vine(Graphics graphics, PointF from, PointF to, PointF inward, int band, bool light, Random random)
    {
        var length = Distance(from, to);
        var stem = light ? Color.FromArgb(86, 120, 70) : Color.FromArgb(98, 140, 84);
        var leaf = light ? Color.FromArgb(104, 150, 82) : Color.FromArgb(84, 128, 70);
        var points = new List<PointF>();
        for (float t = 0; t <= length; t += 4)
            points.Add(Along(from, to, inward, t, band * .5f + MathF.Sin(t / 22f) * band * .22f));
        using var pen = new Pen(stem, MathF.Max(1.2f, band * .1f)) { LineJoin = LineJoin.Round };
        if (points.Count > 1) graphics.DrawLines(pen, points.ToArray());
        using var brush = new SolidBrush(leaf);
        var angle = MathF.Atan2(to.Y - from.Y, to.X - from.X) * 180 / MathF.PI;
        var side = 1;
        for (float t = 10; t < length - 6; t += 22 + random.Next(0, 10))
        {
            var at = Along(from, to, inward, t, band * .5f + MathF.Sin(t / 22f) * band * .22f);
            var state = graphics.Save();
            graphics.TranslateTransform(at.X, at.Y);
            graphics.RotateTransform(angle + side * (40 + random.Next(0, 25)));
            graphics.FillEllipse(brush, 0, -band * .12f, band * .48f, band * .24f);
            graphics.Restore(state);
            side = -side;
        }
    }

    private static void Branch(Graphics graphics, PointF from, PointF to, PointF inward, int band, bool light, Random random)
    {
        var length = Distance(from, to);
        var wood = light ? Color.FromArgb(118, 86, 60) : Color.FromArgb(128, 96, 70);
        var petal = light ? Color.FromArgb(240, 168, 190) : Color.FromArgb(232, 160, 184);
        var heart = light ? Color.FromArgb(196, 84, 118) : Color.FromArgb(206, 96, 128);
        var points = new List<PointF>();
        for (float t = 0; t <= length; t += 6)
            points.Add(Along(from, to, inward, t, band * .32f + MathF.Sin(t / 47f) * band * .1f + (float)(random.NextDouble() - .5) * band * .05f));
        using var pen = new Pen(wood, MathF.Max(1.2f, band * .11f)) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        if (points.Count > 1) graphics.DrawLines(pen, points.ToArray());
        using var twig = new Pen(wood, MathF.Max(1, band * .08f)) { EndCap = LineCap.Round };
        using var petals = new SolidBrush(petal);
        using var centre = new SolidBrush(heart);
        var bottom = inward.Y != 0; // the long bottom edge gets about half the flowers of the sides
        for (float t = 12; t < length - 8; t += (bottom ? 44 + random.Next(0, 30) : 38 + random.Next(0, 26)))
        {
            var root = Along(from, to, inward, t, band * .32f + MathF.Sin(t / 47f) * band * .1f);
            var bloom = Along(from, to, inward, t + band * .3f, band * (random.Next(2) == 0 ? .18f : .6f));
            graphics.DrawLine(twig, root, bloom);
            var size = band * (random.Next(3) == 0 ? .16f : .22f); // some buds, some open flowers
            for (var p = 0; p < 5; p++)
            {
                var a = p * MathF.Tau / 5 + t;
                graphics.FillEllipse(petals, bloom.X + MathF.Cos(a) * size - size * .7f, bloom.Y + MathF.Sin(a) * size - size * .7f, size * 1.4f, size * 1.4f);
            }
            graphics.FillEllipse(centre, bloom.X - size * .35f, bloom.Y - size * .35f, size * .7f, size * .7f);
        }
        // Loose petals caught mid-fall, scattered inward from the branch (static).
        using var fallen = new SolidBrush(Color.FromArgb(200, petal));
        var angle = MathF.Atan2(to.Y - from.Y, to.X - from.X) * 180 / MathF.PI;
        for (float t = 8; t < length - 4; t += (bottom ? 30 + random.Next(0, 24) : 26 + random.Next(0, 20)))
        {
            var at = Along(from, to, inward, t, band * (.05f + (float)random.NextDouble() * .3f));
            var state = graphics.Save();
            graphics.TranslateTransform(at.X, at.Y);
            graphics.RotateTransform(angle + random.Next(0, 360));
            graphics.FillEllipse(fallen, -band * .09f, -band * .05f, band * .18f, band * .1f);
            graphics.Restore(state);
        }
    }

    private static void Snow(Graphics graphics, PointF from, PointF to, PointF inward, int band, bool light, Random random)
    {
        var length = Distance(from, to);
        var white = light ? Color.FromArgb(168, 186, 206) : Color.FromArgb(226, 234, 244); // pale blue-grey so it shows on a light window
        var bottom = inward.Y != 0;
        using var flake = new SolidBrush(white);
        using var crystal = new Pen(white, MathF.Max(1.2f, band * .08f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        if (bottom)
        {
            // A soft drift along the bottom edge.
            var drift = new List<PointF>();
            for (float t = 0; t <= length; t += 6)
                drift.Add(Along(from, to, inward, t, band * (.62f + MathF.Sin(t / 61f) * .14f + MathF.Sin(t / 23f) * .05f)));
            drift.Add(Along(from, to, inward, length, 0));
            drift.Add(Along(from, to, inward, 0, 0));
            using var snowBank = new SolidBrush(Color.FromArgb(light ? 190 : 215, white));
            graphics.FillPolygon(snowBank, drift.ToArray());
            // A lower, solid white layer in front, with its own waves, so the pile has depth.
            var front = new List<PointF>();
            for (float t = 0; t <= length; t += 6)
                front.Add(Along(from, to, inward, t, band * (.38f + MathF.Sin(t / 47f + 1.7f) * .1f + MathF.Sin(t / 19f) * .04f)));
            front.Add(Along(from, to, inward, length, 0));
            front.Add(Along(from, to, inward, 0, 0));
            using var frontBank = new SolidBrush(light ? Color.FromArgb(252, 253, 255) : Color.White);
            graphics.FillPolygon(frontBank, front.ToArray());
            return; // the pile stays plain; flakes fall only down the sides
        }
        for (float t = 6; t < length - 4; t += 18 + random.Next(0, 16))
        {
            var at = Along(from, to, inward, t, band * (.15f + (float)random.NextDouble() * .7f));
            if (random.Next(5) == 0)
            {
                // Now and then a six-armed crystal instead of a dot.
                var arm = band * .32f;
                for (var k = 0; k < 3; k++)
                {
                    var a = k * MathF.PI / 3 + .3f;
                    graphics.DrawLine(crystal, at.X - MathF.Cos(a) * arm, at.Y - MathF.Sin(a) * arm, at.X + MathF.Cos(a) * arm, at.Y + MathF.Sin(a) * arm);
                }
            }
            else
            {
                var size = band * (.14f + (float)random.NextDouble() * .12f);
                graphics.FillEllipse(flake, at.X - size / 2, at.Y - size / 2, size, size);
            }
        }
    }

    private static void Stars(Graphics graphics, PointF from, PointF to, PointF inward, int band, bool light, Random random)
    {
        var length = Distance(from, to);
        var gold = light ? Color.FromArgb(214, 168, 60) : Color.FromArgb(244, 222, 150);
        var pale = light ? Color.FromArgb(150, 160, 186) : Color.FromArgb(214, 222, 246);
        using var goldBrush = new SolidBrush(gold);
        using var paleBrush = new SolidBrush(pale);
        var moonSpace = 0f;
        if (inward.X < 0 && length > band * 4)
        {
            // Crescent moon low on the right edge (this edge runs from the bottom corner upward).
            var radius = band * .58f;
            var centre = Along(from, to, inward, band * 2.2f, band * .66f); // deep enough that the moon never touches the window edge
            using var disc = new GraphicsPath();
            disc.AddEllipse(centre.X - radius, centre.Y - radius, radius * 2, radius * 2);
            using var moon = new Region(disc);
            using var bite = new GraphicsPath();
            bite.AddEllipse(centre.X - radius * .45f, centre.Y - radius * 1.15f, radius * 2, radius * 2);
            moon.Exclude(bite);
            using var moonBrush = new SolidBrush(gold);
            graphics.FillRegion(moonBrush, moon);
            moonSpace = band * 3.2f;
        }
        for (float t = 6 + moonSpace; t < length - 4; t += 14 + random.Next(0, 18))
        {
            var at = Along(from, to, inward, t, band * (.15f + (float)random.NextDouble() * .7f));
            var kind = random.Next(7);
            if (kind == 0) FillStar(graphics, goldBrush, at, band * .4f, 5, .45f, random.Next(0, 72));          // five-point star
            else if (kind == 1) FillStar(graphics, paleBrush, at, band * .36f, 4, .3f, 0);                        // four-point twinkle
            else
            {
                var size = band * (.07f + (float)random.NextDouble() * .1f);                                    // distant dot
                graphics.FillEllipse(paleBrush, at.X - size / 2, at.Y - size / 2, size, size);
            }
        }
    }

    // Colours checked against the window canvas (#1D1D1D dark, #E2E2E2 light): each shape is 3:1 or more.

    // Maple leaf outline, tip up, about 2 units across: three big lobes, two small lower ones, a notched base.
    private static readonly PointF[] Maple =
    [
        new(0, -1), new(.14f, -.6f), new(.42f, -.78f), new(.36f, -.36f), new(.92f, -.44f), new(.62f, -.08f),
        new(.74f, .22f), new(.3f, .14f), new(.07f, .42f), new(-.07f, .42f), new(-.3f, .14f), new(-.74f, .22f),
        new(-.62f, -.08f), new(-.92f, -.44f), new(-.36f, -.36f), new(-.42f, -.78f), new(-.14f, -.6f),
    ];

    // Oak leaf outline, tip up: rounded lobes down each side (drawn as a smooth closed curve).
    private static readonly PointF[] Oak =
    [
        new(0, -1), new(.3f, -.82f), new(.2f, -.6f), new(.46f, -.46f), new(.24f, -.26f), new(.5f, -.06f),
        new(.28f, .14f), new(.42f, .38f), new(.12f, .52f), new(0, .58f), new(-.12f, .52f), new(-.42f, .38f),
        new(-.28f, .14f), new(-.5f, -.06f), new(-.24f, -.26f), new(-.46f, -.46f), new(-.2f, -.6f), new(-.3f, -.82f),
    ];

    private static void Autumn(Graphics graphics, PointF from, PointF to, PointF inward, int band, bool light, Random random)
    {
        var length = Distance(from, to);
        var wood = light ? Color.FromArgb(110, 74, 46) : Color.FromArgb(136, 98, 68);   // warm umber, a little darker than the blossom branch
        Color[] colours = light
            ? [Color.FromArgb(170, 50, 40), Color.FromArgb(168, 80, 44), Color.FromArgb(176, 112, 30), Color.FromArgb(150, 118, 40)]   // red, rust, amber, ochre
            : [Color.FromArgb(200, 70, 60), Color.FromArgb(204, 110, 70), Color.FromArgb(224, 164, 76), Color.FromArgb(200, 170, 96)];
        var down = MathF.Atan2(to.Y - from.Y, to.X - from.X) * 180 / MathF.PI;
        var bottom = inward.Y != 0;
        float Depth(float t) => band * .3f + MathF.Sin(t / 41f) * band * .1f + MathF.Sin(t / 13f) * band * .03f; // a gnarled wobble

        // Single leaves spread along the edge like the Stars frame: an even step with a little jitter, never in clumps.
        var cornerRoom = bottom ? band * 2.6f : 0; // leave the bottom corners for acorns and berries
        var first = band * .8f + cornerRoom;
        var last = length - band * .8f - cornerRoom;
        var count = Math.Max(1, (int)MathF.Round((last - first) / (band * 1.5f)));
        var step = count > 1 ? (last - first) / (count - 1) : 0;
        var spots = Enumerable.Range(0, count).Select(i => (count > 1 ? first + i * step : (first + last) / 2) + (float)(random.NextDouble() - .5) * step * .3f).ToArray();

        // The branch: unbroken along the bottom; on the sides, broken now and then into pieces.
        using var branch = new Pen(wood, MathF.Max(1.3f, band * .12f)) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var twig = new Pen(wood, MathF.Max(1, band * .07f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        var breaks = bottom ? [] : spots.Zip(spots.Skip(1), (x, y) => (x + y) / 2).Where((_, i) => i % 5 == 4).ToList();
        var gap = band * .4f;
        var starts = new[] { 0f }.Concat(breaks.Select(m => m + gap)).ToArray();
        var ends = breaks.Select(m => m - gap).Append(length).ToArray();
        for (var i = 0; i < starts.Length; i++)
        {
            var points = new List<PointF>();
            for (var t = starts[i]; t <= ends[i]; t += 7)
                points.Add(Along(from, to, inward, t, Depth(t) + (float)(random.NextDouble() - .5) * band * .06f));
            if (points.Count > 1) graphics.DrawLines(branch, points.ToArray());
        }
        bool InGap(float t) => breaks.Any(m => MathF.Abs(t - m) < gap + 3);

        void Leaf(PointF at, float turn, float size, int shape, Color colour)
        {
            using var brush = new SolidBrush(colour);
            var state = graphics.Save();
            graphics.TranslateTransform(at.X, at.Y);
            graphics.RotateTransform(turn);
            graphics.DrawLine(twig, 0, size * .25f, 0, size * 1.0f); // stem
            graphics.ScaleTransform(size, size);
            switch (shape)
            {
                case 0: graphics.FillPolygon(brush, Maple); break;
                case 1: graphics.FillClosedCurve(brush, Oak, FillMode.Alternate, .45f); break;
                default:
                    // Ginkgo: a small fan opening away from its stem.
                    using (var fan = new GraphicsPath()) { fan.AddPie(-.85f, -.75f, 1.7f, 1.7f, 220, 100); graphics.FillPath(brush, fan); }
                    break;
            }
            graphics.Restore(state);
        }

        // One leaf per spot, on a short twig, alternating sides of the branch; a few hang loose as if falling.
        var side = 1;
        foreach (var t in spots)
        {
            var shape = random.Next(5) switch { < 3 => 0, 3 => 1, _ => 2 }; // mostly maple
            var size = MathF.Max(4.5f, band * (shape == 2 ? .42f : .5f));
            var colour = colours[random.Next(colours.Length)];
            if (InGap(t) || random.Next(6) == 0)
            {
                var drift = Along(from, to, inward, t, MathF.Min(band - size - 2, Depth(t) + band * .45f));
                Leaf(drift, down + 270 + random.Next(-40, 40), size, shape, colour); // falling, not attached
                continue;
            }
            var root = Along(from, to, inward, t, Depth(t));
            var tip = Along(from, to, inward, t + band * .25f, Depth(t) + side * band * .24f);
            graphics.DrawLine(twig, root, tip);
            Leaf(tip, down + 180 + side * 90 + random.Next(-25, 25), size, shape, colour);
            side = -side;
        }

        if (!bottom) return;
        // Anchor both bottom corners: acorns at one, a red berry cluster at the other.
        Acorns(Along(from, to, inward, band * 1.3f, Depth(band * 1.3f) + band * .3f));
        graphics.DrawLines(branch, [Along(from, to, inward, 0, Depth(0)), Along(from, to, inward, band * 2.4f, Depth(band * 2.4f))]); // the acorns' branch
        Berries(length - band * 1.3f);

        void Acorns(PointF at)
        {
            var nut = light ? Color.FromArgb(176, 128, 70) : Color.FromArgb(196, 150, 92);
            var cap = light ? Color.FromArgb(104, 74, 44) : Color.FromArgb(130, 96, 64);
            foreach (var (dx, dy, spin) in new[] { (-band * .32f, 0f, -18f), (band * .3f, band * .06f, 22f) })
            {
                var state = graphics.Save();
                graphics.TranslateTransform(at.X + dx, at.Y + dy);
                graphics.RotateTransform(spin);
                var r = band * .22f;
                using (var body = new SolidBrush(nut)) graphics.FillEllipse(body, -r, -r * .6f, r * 2, r * 2.3f);
                using (var top = new SolidBrush(cap)) graphics.FillPie(top, -r * 1.15f, -r * 1.1f, r * 2.3f, r * 1.6f, 180, 180);
                graphics.DrawLine(twig, 0, -r * 1.1f, r * .2f, -r * 1.55f);
                graphics.Restore(state);
            }
        }

        // Berries hanging off the branch on short stems, with a leaf at the joint.
        void Berries(float t)
        {
            var berry = light ? Color.FromArgb(178, 40, 48) : Color.FromArgb(214, 70, 72);
            using var brush = new SolidBrush(berry);
            var joint = Along(from, to, inward, t, Depth(t));
            graphics.DrawLines(branch, [Along(from, to, inward, t - band * 1.2f, Depth(t - band * 1.2f)), joint, Along(from, to, inward, t + band * .9f, Depth(t + band * .9f))]); // the branch runs through here
            var r = MathF.Max(1.6f, band * .14f);
            foreach (var (along, depth) in new[] { (-.35f, .62f), (.05f, .78f), (.4f, .6f), (.15f, .45f) })
            {
                var at = Along(from, to, inward, t + band * along, Depth(t) + band * depth * .7f);
                graphics.DrawLine(twig, joint, at);
                graphics.FillEllipse(brush, at.X - r, at.Y - r, r * 2, r * 2);
            }
            Leaf(Along(from, to, inward, t - band * .6f, Depth(t) - band * .05f), down + 200, MathF.Max(4.5f, band * .5f), 0, colours[1]);
        }
    }

    private static void Ocean(Graphics graphics, PointF from, PointF to, PointF inward, int band, bool light, Random random)
    {
        var length = Distance(from, to);
        var deep = light ? Color.FromArgb(36, 98, 118) : Color.FromArgb(64, 140, 160);
        var mid = light ? Color.FromArgb(58, 128, 148) : Color.FromArgb(98, 170, 188);
        var foam = light ? Color.FromArgb(200, 226, 234) : Color.FromArgb(214, 232, 238); // only ever drawn on the darker water
        if (inward.Y != 0)
        {
            // Two rolling layers of waves along the bottom, with a foam line on the front crest.
            PointF[] Layer(float height, float wavelength, float phase)
            {
                var points = new List<PointF>();
                for (float t = 0; t <= length; t += 4)
                    points.Add(Along(from, to, inward, t, band * (height + MathF.Sin(t / wavelength + phase) * .12f + MathF.Sin(t / (wavelength * .43f)) * .04f)));
                return points.ToArray();
            }
            PointF[] Closed(PointF[] crest) => [.. crest, Along(from, to, inward, length, 0), Along(from, to, inward, 0, 0)];
            using (var back = new SolidBrush(mid)) graphics.FillPolygon(back, Closed(Layer(.72f, 38, 0)));
            var front = Layer(.46f, 29, 2.1f);
            using (var water = new SolidBrush(deep)) graphics.FillPolygon(water, Closed(front));
            using var crest = new Pen(foam, MathF.Max(1.2f, band * .07f)) { LineJoin = LineJoin.Round };
            graphics.DrawLines(crest, front);
            return;
        }
        // Bubbles rising up the sides: simple rings in mixed blues, bigger near the bottom.
        Color[] blues = light
            ? [deep, mid, Color.FromArgb(40, 110, 170), Color.FromArgb(70, 120, 190)]
            : [deep, mid, Color.FromArgb(110, 160, 220), Color.FromArgb(150, 200, 235)];
        for (float t = 12; t < length - 8; t += 22 + random.Next(0, 22))
        {
            var nearBottom = inward.X > 0 ? t / length : 1 - t / length; // the left edge runs downward, the right edge upward
            var size = band * (.2f + nearBottom * .26f + (float)random.NextDouble() * .12f);
            var at = Along(from, to, inward, t, size / 2 + 2 + (float)random.NextDouble() * MathF.Max(0, band - size - 4)); // never past the band
            using var rim = new Pen(blues[random.Next(blues.Length)], MathF.Max(1.2f, band * .07f));
            graphics.DrawEllipse(rim, at.X - size / 2, at.Y - size / 2, size, size);
        }
    }

    private static void Bamboo(Graphics graphics, PointF from, PointF to, PointF inward, int band, bool light, Random random)
    {
        var length = Distance(from, to);
        var stalk = light ? Color.FromArgb(96, 128, 64) : Color.FromArgb(132, 164, 100);
        var leaf = light ? Color.FromArgb(82, 122, 64) : Color.FromArgb(104, 146, 86);
        var node = light ? Color.FromArgb(70, 96, 46) : Color.FromArgb(96, 124, 70);
        var angle = MathF.Atan2(to.Y - from.Y, to.X - from.X) * 180 / MathF.PI;
        using var leafBrush = new SolidBrush(leaf);
        void Leaf(PointF at, float turn, float size)
        {
            var state = graphics.Save();
            graphics.TranslateTransform(at.X, at.Y);
            graphics.RotateTransform(angle + turn);
            graphics.FillEllipse(leafBrush, 0, -size * .11f, size, size * .22f);
            graphics.Restore(state);
        }
        if (inward.Y != 0)
        {
            // Along the bottom: low sprigs of leaves rather than a lying stalk.
            for (float t = 20; t < length - 20; t += 70 + random.Next(0, 40))
            {
                var root = Along(from, to, inward, t, band * .15f);
                for (var k = 0; k < 3; k++) Leaf(root, -150 + k * 45 + random.Next(-10, 10), band * (.6f + (float)random.NextDouble() * .2f));
            }
            return;
        }
        // Up each side: a segmented stalk with darker joints and leaves at some joints.
        var depth = band * .5f;
        using var stalkPen = new Pen(stalk, MathF.Max(2, band * .2f));
        graphics.DrawLine(stalkPen, Along(from, to, inward, 0, depth), Along(from, to, inward, length, depth));
        using var jointPen = new Pen(node, MathF.Max(1.5f, band * .08f));
        var side = 1;
        for (float t = 30 + random.Next(0, 20); t < length - 10; t += 44 + random.Next(0, 18))
        {
            graphics.DrawLine(jointPen, Along(from, to, inward, t, depth - band * .16f), Along(from, to, inward, t, depth + band * .16f));
            if (random.Next(3) == 0) continue;
            var joint = Along(from, to, inward, t, depth);
            Leaf(joint, side * (150 + random.Next(0, 20)), band * (.55f + (float)random.NextDouble() * .2f));
            side = -side;
        }
    }

    private static void Fireflies(Graphics graphics, PointF from, PointF to, PointF inward, int band, bool light, Random random)
    {
        var length = Distance(from, to);
        var glow = light ? Color.FromArgb(150, 108, 16) : Color.FromArgb(242, 214, 120);
        var grass = light ? Color.FromArgb(96, 128, 64) : Color.FromArgb(70, 100, 60);
        var bottom = inward.Y != 0;
        if (bottom)
        {
            // Tall grass along the bottom for the fireflies to drift over.
            using var blade = new Pen(grass, MathF.Max(1.2f, band * .07f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            for (float t = 4; t < length - 4; t += 6 + random.Next(0, 6))
            {
                var root = Along(from, to, inward, t, 0);
                var tip = Along(from, to, inward, t + random.Next(-6, 7), band * (.35f + (float)random.NextDouble() * .4f));
                graphics.DrawLine(blade, root, tip);
            }
        }
        using var halo = new SolidBrush(Color.FromArgb(light ? 60 : 70, glow));
        using var core = new SolidBrush(glow);
        for (float t = 10; t < length - 6; t += bottom ? 34 + random.Next(0, 30) : 24 + random.Next(0, 26))
        {
            var at = Along(from, to, inward, t, band * (bottom ? .45f + (float)random.NextDouble() * .4f : .2f + (float)random.NextDouble() * .6f));
            var size = band * (.1f + (float)random.NextDouble() * .08f);
            var glowSize = size * 3.2f;
            graphics.FillEllipse(halo, at.X - glowSize / 2, at.Y - glowSize / 2, glowSize, glowSize); // soft light around each one
            graphics.FillEllipse(core, at.X - size / 2, at.Y - size / 2, size, size);
        }
    }

    private static void FillStar(Graphics graphics, Brush brush, PointF centre, float radius, int points, float innerRatio, float spinDegrees)
    {
        var corners = new PointF[points * 2];
        var spin = spinDegrees * MathF.PI / 180 - MathF.PI / 2;
        for (var i = 0; i < corners.Length; i++)
        {
            var r = i % 2 == 0 ? radius : radius * innerRatio;
            var a = spin + i * MathF.PI / points;
            corners[i] = new(centre.X + MathF.Cos(a) * r, centre.Y + MathF.Sin(a) * r);
        }
        graphics.FillPolygon(brush, corners);
    }
}
