using System.Drawing.Drawing2D;

namespace EasyClipboard;

// Demo mode: the same few made-up items every launch, spread over the current week, so the list,
// preview and calendar look like the README pictures. Only ever written to the demo's own folder.
internal static class DemoHistory
{
    // (day of week from Monday, hour, minute, text or null for a photo, photo palette)
    private static readonly (int Day, int Hour, int Minute, string? Text, int Palette)[] Items =
    [
        (0, 10, 10, "Grocery list:\r\neggs\r\nmilk\r\nbasil\r\nlemons", 0),
        (0, 12, 56, null, 1),
        (0, 15, 22, "Order #4471 ships tomorrow", 0),
        (1, 10, 48, "Call the dentist back before Friday", 0),
        (1, 13, 1, null, 3),
        (1, 15, 54, "Dinner at 7, table for four", 0),
        (1, 18, 51, null, 0),
        (2, 10, 28, null, 2),
        (2, 12, 35, "Meeting moved to Thursday 2:30 PM", 0),
        (3, 9, 4, "Order #4471 ships tomorrow", 0),
        (3, 13, 27, null, 0),
        (3, 16, 32, "def greet(name):\r\n    return f\"Hello, {name}\"", 0),
        (4, 12, 14, null, 1),
        (4, 16, 3, "Grocery list:\r\neggs\r\nmilk\r\nbasil\r\nlemons", 0),
        (4, 19, 53, null, 2),
        (5, 9, 41, null, 0),
        (5, 13, 11, "https://example.com/recipes/lemon-pasta", 0),
        (6, 11, 20, "Wi-Fi name: Guest-5G", 0),
        (6, 14, 5, null, 3),
    ];

    public static void Reset(HistoryBank bank)
    {
        bank.Clear();
        var week = CalendarView.StartOfWeek(DateTime.Today);
        foreach (var (day, hour, minute, text, palette) in Items)
        {
            var when = new DateTimeOffset(week.AddDays(day).AddHours(hour).AddMinutes(minute));
            bank.Save(text is null
                ? new ClipItem(Guid.NewGuid(), when, "image/png", null, Landscape(palette), null, Guid.NewGuid().ToString("N"), Applied: true)
                : new ClipItem(Guid.NewGuid(), when, "text/plain", text, null, null, Guid.NewGuid().ToString("N"), Applied: true));
        }
    }

    // A flat landscape: sky, sun and two mountain ridges, in one of four times of day.
    private static byte[] Landscape(int palette)
    {
        (Color Top, Color Bottom, Color Back, Color Front)[] palettes =
        [
            (Color.FromArgb(242, 150, 100), Color.FromArgb(150, 110, 170), Color.FromArgb(110, 80, 120), Color.FromArgb(50, 45, 70)),   // sunset
            (Color.FromArgb(150, 210, 190), Color.FromArgb(220, 235, 200), Color.FromArgb(110, 130, 130), Color.FromArgb(55, 70, 75)),   // morning
            (Color.FromArgb(110, 170, 230), Color.FromArgb(190, 225, 245), Color.FromArgb(100, 120, 150), Color.FromArgb(45, 60, 80)),   // midday
            (Color.FromArgb(40, 40, 90), Color.FromArgb(170, 100, 110), Color.FromArgb(80, 60, 90), Color.FromArgb(30, 30, 50)),         // dusk
        ];
        var (top, bottom, back, front) = palettes[palette];
        const int width = 800, height = 500;
        using var bitmap = new Bitmap(width, height);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var sky = new LinearGradientBrush(new Rectangle(0, 0, width, height), top, bottom, 90f)) graphics.FillRectangle(sky, 0, 0, width, height);
            using (var sun = new SolidBrush(Color.FromArgb(250, 236, 190))) graphics.FillEllipse(sun, 520, 120, 90, 90);
            using (var brush = new SolidBrush(back))
                graphics.FillPolygon(brush, [new Point(0, 360), new Point(220, 220), new Point(380, 330), new Point(560, 200), new Point(800, 340), new Point(800, 500), new Point(0, 500)]);
            using (var brush = new SolidBrush(front))
                graphics.FillPolygon(brush, [new Point(0, 430), new Point(160, 360), new Point(330, 420), new Point(520, 340), new Point(800, 430), new Point(800, 500), new Point(0, 500)]);
        }
        using var stream = new MemoryStream();
        bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        return stream.ToArray();
    }
}
