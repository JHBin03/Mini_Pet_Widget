using System;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

enum Mood { Idle, Walk, Sleep, Happy, Snack, Held }

sealed class Girl : FrameworkElement
{
    public Mood Mood;
    public bool Leftward;
    public double Time, WalkDistance, MoodStarted;
    public bool WearingHelmet = true;
    static readonly BitmapSource[] Armored = LoadPoses("knight-actions", 5);
    static readonly BitmapSource[] Bare = LoadPoses("knight-unhelmeted-actions", 4);
    BitmapSource drawn;
    Rect drawnRect;
    Matrix inversePose;

    public bool ContainsSprite(Point p, bool headOnly)
    {
        if (drawn == null) return false;
        p = inversePose.Transform(p);
        double x = (p.X - drawnRect.Left) / drawnRect.Width;
        double y = (p.Y - drawnRect.Top) / drawnRect.Height;
        if (x < 0 || x >= 1 || y < 0 || y >= 1) return false;
        if (headOnly && !(Mood == Mood.Sleep ? x > 0.18 && x < 0.58 && y > 0.45 && y < 0.89 : y < 0.45))
            return false;
        var pixel = new byte[4];
        drawn.CopyPixels(new Int32Rect((int)(x * drawn.PixelWidth), (int)(y * drawn.PixelHeight), 1, 1), pixel, 4, 0);
        return pixel[3] > 32;
    }

    static BitmapSource[] LoadPoses(string name, int rows)
    {
        BitmapSource sheet;
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("MiniPet." + name + ".png"))
            sheet = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        sheet = new FormatConvertedBitmap(sheet, PixelFormats.Bgra32, null, 0);
        int width = sheet.PixelWidth / 3, height = sheet.PixelHeight / rows;
        var poses = new BitmapSource[rows * 3];
        for (int i = 0; i < poses.Length; i++)
        {
            poses[i] = new CroppedBitmap(sheet, new Int32Rect(i % 3 * width, i / 3 * height, width, height));
            poses[i].Freeze();
        }
        return poses;
    }

    protected override void OnRender(DrawingContext dc)
    {
        // Rows contain two walk phases per stride (six frames), snack, sleep, then idle/happy/held.
        int frame = 12;
        double elapsed = Math.Max(0, Time - MoodStarted);
        double angle = 0, lift = 0;
        double stride = (WalkDistance % 96) / 96;
        switch (Mood)
        {
            case Mood.Walk:
                frame = (int)(stride * 6);
                lift = 0.9 * (1 - Math.Cos(stride * 4 * Math.PI));
                break;
            case Mood.Snack:
                frame = 6 + Math.Min(2, (int)(elapsed / 0.7));
                break;
            case Mood.Sleep:
                int breath = (int)(elapsed / 0.75) % 4;
                frame = 9 + (breath == 3 ? 1 : breath);
                break;
            case Mood.Happy: frame = 13; lift = 3 * Math.Abs(Math.Sin(Time * 5)); break;
            case Mood.Held: frame = 14; angle = 5 * Math.Sin(Time * 4); lift = 4; break;
        }
        if (!WearingHelmet)
        {
            if (Mood == Mood.Walk)
            {
                int step = (int)(stride * 4);
                frame = step == 3 ? 1 : step;
            }
            else frame -= 3;
        }
        BitmapSource image = (WearingHelmet ? Armored : Bare)[frame];
        double scale = Math.Min(Width / image.Width, (Height - 6) / image.Height);
        double h = image.Height * scale;
        double w = image.Width * scale;
        dc.PushTransform(new ScaleTransform(Leftward ? -1 : 1, 1, Width / 2, 0));
        dc.PushTransform(new RotateTransform(angle, Width / 2, Height - 10));
        drawn = image;
        drawnRect = new Rect((Width - w) / 2, Height - h - lift, w, h);
        inversePose = new RotateTransform(angle, Width / 2, Height - 10).Value;
        inversePose.Append(new ScaleTransform(Leftward ? -1 : 1, 1, Width / 2, 0).Value);
        inversePose.Invert();
        dc.DrawImage(image, drawnRect);
        dc.Pop(); dc.Pop();
    }
}
