using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Reflection;
using Forms = System.Windows.Forms;

sealed class MiniPet : Window
{
    const double PetScale = 1.30;
    readonly Girl girl = new Girl { Width=186, Height=148, Cursor=Cursors.Hand,
        LayoutTransform=new ScaleTransform(PetScale, PetScale) };
    readonly TextBlock words = new TextBlock { TextWrapping=TextWrapping.Wrap, FontSize=13,
        FontFamily=new FontFamily("Malgun Gothic"), Foreground=Brushes.SaddleBrown };
    readonly Border bubble = new Border();
    readonly Random random = new Random();
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
    readonly MenuItem quietItem = new MenuItem { Header="혼잣말 끄기", IsCheckable=true };
    readonly MenuItem sleepItem = new MenuItem();
    readonly string settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MiniPet","settings.txt");
    Mood mood;
    bool quiet, pinnedSleep, pressed, dragging, menuOpen;
    Window helmet;
    bool headPress, movingHelmet;
    double pressTime;
    double walkX;
    Point helmetStart, helmetDown;
    Point down, start;
    int direction, turns;
    double lastX, lastStroke, target, nextState, nextChat, bubbleUntil, previousTick;
    double Now { get { return clock.Elapsed.TotalSeconds; } }
    Rect Area { get { return SystemParameters.WorkArea; } }
    static double Clamp(double n,double lo,double hi) { return Math.Max(lo,Math.Min(n,hi)); }
    Point Pointer()
    {
        return PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice.Transform(PointToScreen(Mouse.GetPosition(this)));
    }
    void Place(double x,double y)
    {
        Rect a=Area;
        Left=Clamp(x,a.Left,a.Right-Width);
        Top=Clamp(y,a.Top,a.Bottom-Height);
    }
    void ReadSettings()
    {
        Place(Area.Right-Width-30,Area.Bottom-Height);
        try {
            if(!File.Exists(settings)) return;
            string[] lines=File.ReadAllLines(settings);
            double x,y;
            if(lines.Length>=3 && double.TryParse(lines[0],NumberStyles.Float,CultureInfo.InvariantCulture,out x)
                && double.TryParse(lines[1],NumberStyles.Float,CultureInfo.InvariantCulture,out y)
                && !double.IsNaN(x) && !double.IsNaN(y)) {
                Place(x,y); quiet=lines[2]=="1";
                double floorX;
                if(lines.Length==4 && double.TryParse(lines[3],NumberStyles.Float,CultureInfo.InvariantCulture,out floorX)
                    && !double.IsNaN(floorX) && !double.IsInfinity(floorX)) {
                    girl.WearingHelmet=false;
                    GroundHelmet(floorX);
                }
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    void Save()
    {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(settings));
            var lines=new System.Collections.Generic.List<string> { Left.ToString("R",CultureInfo.InvariantCulture),
                Top.ToString("R",CultureInfo.InvariantCulture),quiet?"1":"0" };
            if(!girl.WearingHelmet) lines.Add(helmet.Left.ToString("R",CultureInfo.InvariantCulture));
            File.WriteAllLines(settings,lines);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    MiniPet()
    {
        Title="미니펫 · 보리"; Width=18+girl.Width*PetScale; Height=60+girl.Height*PetScale;
        WindowStartupLocation=WindowStartupLocation.Manual; WindowStyle=WindowStyle.None;
        AllowsTransparency=true; Background=Brushes.Transparent; Topmost=true;
        ShowInTaskbar=false; ShowActivated=false; ResizeMode=ResizeMode.NoResize;
        var canvas=new Canvas();
        Content=canvas;
        bubble.Child=words; bubble.Background=Brushes.FloralWhite; bubble.BorderBrush=Brushes.BurlyWood;
        bubble.BorderThickness=new Thickness(1); bubble.CornerRadius=new CornerRadius(12,12,12,3);
        bubble.Padding=new Thickness(10,6,10,6); bubble.MaxWidth=190;
        bubble.IsHitTestVisible=false;
        Canvas.SetLeft(bubble,22+girl.Width*(PetScale-1)/2); Canvas.SetBottom(bubble,145*PetScale);
        Canvas.SetLeft(girl,9); Canvas.SetBottom(girl,0);
        canvas.Children.Add(girl); canvas.Children.Add(bubble);
        helmet=CreateHelmet();
        ReadSettings();
        Loaded+=delegate { helmet.Owner=this; if(!girl.WearingHelmet) helmet.Show(); };
        var menu=new ContextMenu();
        var snack=new MenuItem { Header="간식 주기" };
        snack.Click+=delegate { React(Mood.Snack,girl.WearingHelmet?"앗, 투구에 부스러기가 들었소!":"볼이 빵빵해졌소!","반은 순찰 끝에 먹겠소!"); };
        sleepItem.Click+=delegate {
            if(mood==Mood.Sleep) React(Mood.Idle,"벌써 내 불침번이 끝났소?","꿈에서 기사단장이 날 찾았소!");
            else { pinnedSleep=true; Set(Mood.Sleep,0); Say("망토 덮고 딱 오 분만 쉬겠소…"); }
        };
        quietItem.IsChecked=quiet;
        quietItem.Click+=delegate { quiet=quietItem.IsChecked; Save(); };
        var quit=new MenuItem { Header="종료" }; quit.Click+=delegate { Close(); };
        menu.Items.Add(snack); menu.Items.Add(sleepItem); menu.Items.Add(quietItem);
        menu.Items.Add(new Separator()); menu.Items.Add(quit); girl.ContextMenu=menu;
        menu.Opened+=delegate { menuOpen=true; sleepItem.Header=mood==Mood.Sleep?"깨우기":"재우기"; };
        menu.Closed+=delegate { menuOpen=false; };
        girl.MouseLeftButtonDown+=delegate {
            down=Pointer(); start=new Point(Left,Top); pressed=girl.CaptureMouse(); dragging=false;
            pressTime=Now;
            headPress=girl.WearingHelmet && girl.ContainsSprite(Mouse.GetPosition(girl),true);
        };
        girl.MouseMove+=MoveMouse;
        girl.MouseLeftButtonUp+=delegate {
            if(!pressed) return;
            bool moved=dragging, asleep=mood==Mood.Sleep; pressed=dragging=false; girl.ReleaseMouseCapture();
            if(moved) { React(Mood.Idle,"좋소! 여기가 내 초소요!",girl.WearingHelmet?"보시오! 투구도 꼭 붙어 있소!":"사뿐히 내려왔소!"); Save(); }
            else if(asleep) React(Mood.Idle,"기사님! 아, 나를 불렀소?","하암… 등불은 아직 켜져 있소?");
            else React(Mood.Happy,"보리 기사, 대령했소!","방금 내 경례 보았소?");
        };
        girl.LostMouseCapture+=delegate { pressed=dragging=false; };
        tray.Icon=System.Drawing.SystemIcons.Application; tray.Text="미니펫 · 보리";
        var trayMenu=new Forms.ContextMenuStrip();
        var visibility=trayMenu.Items.Add("숨기기");
        trayMenu.Opening+=delegate { visibility.Text=IsVisible?"숨기기":"다시 보기"; };
        visibility.Click+=delegate { Toggle(); };
        trayMenu.Items.Add("종료").Click+=delegate { Close(); };
        tray.ContextMenuStrip=trayMenu; tray.DoubleClick+=delegate { Toggle(); }; tray.Visible=true;
        IsVisibleChanged+=delegate {
            CompositionTarget.Rendering-=Tick;
            if(IsVisible) { previousTick=Now; CompositionTarget.Rendering+=Tick; }
        };
        Closed+=delegate { CompositionTarget.Rendering-=Tick; tray.Visible=false; tray.Dispose(); trayMenu.Dispose(); Save(); };
        Set(Mood.Idle,3); Say("어서 오시오! 나 오늘 기사 같소?"); nextChat=30;
    }
    Window CreateHelmet()
    {
        BitmapSource sprite;
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("MiniPet.fallen-helmet.png"))
            sprite=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
        var item=new Window { Width=76, Height=68, AllowsTransparency=true, Background=null,
            WindowStyle=WindowStyle.None, ResizeMode=ResizeMode.NoResize, ShowActivated=false,
            ShowInTaskbar=false, Topmost=true, WindowStartupLocation=WindowStartupLocation.Manual,
            Cursor=Cursors.Hand, Content=new Image { Source=sprite, Stretch=Stretch.Uniform } };
        item.MouseLeftButtonDown+=delegate {
            BeginHelmetDrag(Pointer());
        };
        item.MouseMove+=delegate {
            if(!movingHelmet) return;
            Vector offset=Pointer()-helmetDown;
            item.Left=helmetStart.X+offset.X; item.Top=helmetStart.Y+offset.Y;
        };
        item.MouseLeftButtonUp+=delegate {
            if(!movingHelmet) return;
            bool equip=girl.ContainsSprite(Mouse.GetPosition(girl),false);
            movingHelmet=false;
            item.ReleaseMouseCapture();
            if(equip) {
                girl.WearingHelmet=true; item.Hide();
                Say("딱 맞소! 다시 순찰을 나가겠소!");
            } else GroundHelmet(item.Left);
            Save();
        };
        item.LostMouseCapture+=delegate {
            if(movingHelmet) { movingHelmet=false; GroundHelmet(item.Left); Save(); }
        };
        return item;
    }
    void GroundHelmet(double x)
    {
        helmet.Left=Clamp(x,Area.Left,Area.Right-helmet.Width);
        helmet.Top=Area.Bottom-helmet.Height;
    }
    void BeginHelmetDrag(Point pointer)
    {
        helmetDown=pointer;
        helmetStart=new Point(helmet.Left,helmet.Top);
        movingHelmet=helmet.CaptureMouse();
    }
    void RemoveHelmet(Point pointer)
    {
        pressed=headPress=false;
        girl.WearingHelmet=false;
        helmet.Left=pointer.X-helmet.Width/2;
        helmet.Top=pointer.Y-helmet.Height/2;
        helmet.Show();
        BeginHelmetDrag(pointer);
        if(!movingHelmet) {
            girl.ReleaseMouseCapture();
            GroundHelmet(helmet.Left);
        }
        Say("앗, 내 투구! 귀가 시원하구려!");
        Save();
    }
    void Toggle()
    {
        if(IsVisible) { helmet.Hide(); Hide(); }
        else { Place(Left,Top); Show(); if(!girl.WearingHelmet) helmet.Show(); }
    }
    void MoveMouse(object sender,MouseEventArgs e)
    {
        if(pressed) {
            Point p=Pointer(); Vector delta=p-down;
            if(headPress && !dragging && Now-pressTime>=0.4 && delta.Y<=0 && Math.Abs(delta.X)<=Math.Max(12,-delta.Y)) {
                if(delta.Y<=-20) RemoveHelmet(p);
                return;
            }
            if(!dragging && delta.Length>=5) {
                if(headPress) start=new Point(Left,Top);
                dragging=true; pinnedSleep=false; Set(Mood.Held,1); Say("우와, 말도 없이 하늘을 나는구려!");
            }
            if(dragging) Place(start.X+delta.X,start.Y+delta.Y);
            return;
        }
        if(menuOpen || mood==Mood.Happy || mood==Mood.Snack) return;
        double x=e.GetPosition(girl).X;
        if(Now-lastStroke>0.7) { direction=turns=0; lastX=x; }
        double dx=x-lastX;
        lastStroke=Now;
        if(Math.Abs(dx)<5) return;
        int sign=Math.Sign(dx);
        if(direction!=0 && sign!=direction) turns++;
        direction=sign; lastX=x;
        if(turns>=3) { turns=direction=0; React(Mood.Happy,"헤헤, 귀에는 갑옷이 없소!","한 번 더 쓰다듬어 주시오!"); }
    }
    void Set(Mood value,double duration) { girl.MoodStarted=Now; girl.Mood=mood=value; nextState=Now+duration; }
    void Say(string line) { words.Text=line; bubble.Visibility=Visibility.Visible; bubbleUntil=Now+3; }
    void React(Mood value,params string[] lines)
    {
        pinnedSleep=false; Set(value,3.2);
        int i=random.Next(lines.Length);
        if(lines[i]==words.Text) i=(i+1)%lines.Length;
        Say(lines[i]);
    }
    void Tick(object sender, EventArgs args)
    {
        double now=Now, dt=Math.Min(0.1,now-previousTick); previousTick=now;
        if(!IsVisible) return;
        girl.Time=now; girl.InvalidateVisual();
        if(now>bubbleUntil) bubble.Visibility=Visibility.Collapsed;
        if(dragging || (pressed && !headPress) || menuOpen || pinnedSleep) return;
        if(mood==Mood.Walk) {
            double distance=target-walkX, step=94*dt;
            if(Math.Abs(distance)<=step) { Place(target,Top); Set(Mood.Idle,random.Next(2,5)); }
            else {
                walkX+=Math.Sign(distance)*step;
                Place(walkX,Top);
                girl.WalkDistance+=step;
            }
        } else if(now>=nextState) {
            if(mood!=Mood.Idle) Set(Mood.Idle,random.Next(1,4));
            else if(random.Next(5)==0) Set(Mood.Sleep,random.Next(5,10));
            else {
                Rect a=Area;
                double offset=random.Next(65,200)*(random.Next(2)==0?-1:1);
                target=Clamp(Left+offset,a.Left,a.Right-Width);
                if(Math.Abs(target-Left)<12) target=Clamp(Left-offset,a.Left,a.Right-Width);
                walkX=Left; girl.WalkDistance=0; girl.Leftward=target<Left; Set(Mood.Walk,0);
            }
        }
        if(now>=nextChat && (mood==Mood.Idle || mood==Mood.Walk || mood==Mood.Sleep)) {
            nextChat=now+random.Next(28,55);
            if(!quiet && now>bubbleUntil) Say(mood==Mood.Walk?"왼발, 오른발… 이 발이 맞소?":mood==Mood.Sleep?"으음… 나도 기사단에 끼워 주시오…":"망토를 휙! 제법 기사 같지 않소?");
        }
    }
    [STAThread] static void Main() { new Application().Run(new MiniPet()); }
}
