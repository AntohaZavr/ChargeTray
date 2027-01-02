using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Drawing.Drawing2D;

namespace ChargeTray;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        using var single=new Mutex(true,@"Local\ChargeTray.Graphite",out bool first);
        if (!first) return;
        ApplicationConfiguration.Initialize();
        using var app=new Tray(args.Contains("--check"),args.Contains("--pin"));
        Application.Run(app);
    }
}

sealed class Tray : ApplicationContext
{
    readonly TrayWindow window=new();
    readonly ToolStripMenuItem[] toggles=[new("Показывать мышь"),new("Показывать наушники"),new("Показывать DS4")];
    readonly ToolStripMenuItem startup=new("Запускать вместе с Windows");
    const string Settings=@"Software\ChargeTray";
    const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static string Command => $"\"{Path.Combine(AppContext.BaseDirectory,"ChargeTray.exe")}\"";
    int mask=7;
    readonly string[] labels=["Мышь","Наушники","DS4"];
    readonly Color[] colors=[Color.FromArgb(95,210,255),Color.FromArgb(213,169,255),Color.SpringGreen];
    readonly ContextMenuStrip menu=new();
    readonly NotifyIcon fallback=new(){Icon=SystemIcons.Application,Text="ChargeTray"};
    readonly ToolStripSeparator statusSeparator=new();
    readonly ToolStripMenuItem[] rows=[new(),new(),new()];
    readonly ToolStripMenuItem refresh=new("Обновить сейчас");
    static readonly int[] intervals=[1,2,3,5,10,15,30,60];
    readonly ToolStripMenuItem frequency=new("Интервал опроса");
    readonly System.Windows.Forms.Timer[] timers=[new(),new(),new()];
    readonly bool[] busy=new bool[3];
    readonly Reading?[] last=new Reading?[3];
    int seconds=1;
    readonly bool check;
    bool closed;

    public Tray(bool check,bool pin)
    {
        this.check=check;
        if(!check)
        {
            using var settings=Registry.CurrentUser.OpenSubKey(Settings);
            if(settings?.GetValue("Visible") is int saved && saved is >=1 and <=7)mask=saved;
            if(settings?.GetValue("IntervalSeconds") is int value && intervals.Contains(value))seconds=value;
        }
        window.OpenMenu+=ShowMenu;
        fallback.MouseClick+=(_,_)=>ShowMenu();
        menu.Opening+=(_,_)=>SyncMenu();
        for(int i=0;i<rows.Length;i++)
        {
            rows[i].Click+=(_,_)=>RefreshNow();
            menu.Items.Add(rows[i]);
            int index=i;
            toggles[i].Click+=(_,_)=>Guard(()=>SetMask(mask^(1<<index)));
            Update(i,new(Error:"Проверка…"));
        }
        menu.Items.Add(statusSeparator);
        menu.Items.Add(refresh);
        refresh.Click+=(_,_)=>RefreshNow();
        foreach(int value in intervals)
        {
            string unit=value switch {1=>"секунда",2 or 3=>"секунды",_=>"секунд"};
            var item=new ToolStripMenuItem($"{value} {unit}"){Tag=value};
            item.Click+=(_,_)=>Guard(()=>SetInterval(value));
            frequency.DropDownItems.Add(item);
        }
        menu.Items.Add(frequency);
        MarkInterval();
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Закрепить все значки",null,(_,_)=>Guard(Pin));
        foreach(var toggle in toggles)menu.Items.Add(toggle);
        menu.Items.Add("Настройки панели задач…",null,(_,_)=>Guard(OpenSettings));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(startup);
        startup.Click+=(_,_)=>Guard(ToggleStartup);
        menu.Items.Add("Выход",null,(_,_)=>ExitThread());
        SyncVisibility();
        for(int i=0;i<rows.Length;i++)
        {
            int index=i;
            timers[i].Tick+=(_,_)=>{
                if(pin && !check){pin=false;Guard(Pin);}
                Poll(index);
            };
            timers[i].Interval=500;
            timers[i].Start();
        }
    }

    static void Guard(Action action)
    {
        try { action(); }
        catch(Exception ex){MessageBox.Show(ex.Message,"ChargeTray",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }

    static void OpenSettings()=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:taskbar"){UseShellExecute=true});

    void ShowMenu()
    {
        if(!menu.Visible)menu.Show(Cursor.Position);
    }

    void SyncMenu()
    {
        for(int i=0;i<rows.Length;i++)
        {
            toggles[i].Checked=(mask&(1<<i))!=0;
            toggles[i].Enabled=mask!=(1<<i);
        }
        using var run=Registry.CurrentUser.OpenSubKey(Run);
        startup.Checked=string.Equals(run?.GetValue("ChargeTray") as string,Command,StringComparison.OrdinalIgnoreCase);
    }

    void ToggleStartup()
    {
        using var run=Registry.CurrentUser.CreateSubKey(Run);
        if(startup.Checked)run.DeleteValue("ChargeTray",false);
        else run.SetValue("ChargeTray",Command);
        SyncMenu();
    }

    void SetMask(int next)
    {
        if(next is <1 or >7)return;
        using var settings=Registry.CurrentUser.CreateSubKey(Settings);
        settings.SetValue("Visible",next);
        mask=next;
        SyncVisibility();
        SyncMenu();
    }

    void Pin()
    {
        SetMask((1<<rows.Length)-1);
        try { if(!window.Pin())OpenSettings(); }
        finally { SyncVisibility(); }
    }

    void MarkInterval()
    {
        frequency.Text=$"Интервал опроса · {seconds} с";
        foreach(ToolStripMenuItem item in frequency.DropDownItems)
            item.Checked=Equals(item.Tag,seconds);
    }

    void SetInterval(int value)
    {
        using var settings=Registry.CurrentUser.CreateSubKey(Settings);
        settings.SetValue("IntervalSeconds",value);
        seconds=value;
        MarkInterval();
        RefreshNow();
    }

    void RefreshNow()
    {
        for(int i=0;i<rows.Length;i++)Poll(i);
    }

    async void Poll(int i)
    {
        if(busy[i]||closed)return;
        busy[i]=true;
        var timer=timers[i];
        timer.Stop();

        var start=Environment.TickCount64;
        var result=await Task.Run(()=>i==2 ? Hid.DualShock() : Hid.Poll(i==0));
        if(closed)return;
        busy[i]=false;
        if(last[i]!=result)
        {
            last[i]=result;
            Update(i,result);
            SyncVisibility();
        }
        if(check)
        {
            if(last.Any(x=>x==null))return;
            Console.WriteLine(string.Join(Environment.NewLine,rows.Take(last[2]?.Error==Hid.Absent ? 2 : 3).Select(r=>r.Text)));
            ExitThread();
            return;
        }
        refresh.Text=$"Обновить сейчас  ·  {DateTime.Now:HH:mm:ss}";

        // Schedule from the start of each poll. Never queue overlapping reads.
        int retry=result.Error switch {
            null=>0,
            "Нет приёмника" or "USB · заряд недоступен"=>10,
            _=>5
        };
        timer.Interval=(int)Math.Max(1,1000L*Math.Max(seconds,retry)-(Environment.TickCount64-start));
        timer.Start();
    }

    static bool Connected(Reading? r) => r is { Percent: not null } or
        { Connection: not null } or { Error: "USB · заряд недоступен" };

    void SyncVisibility()
    {
        if(check)return;
        bool anyConnected=false, anyVisible=false;
        for(int i=0;i<rows.Length;i++)
        {
            bool connected=Connected(last[i]);
            rows[i].Available=toggles[i].Available=connected;
            bool visible=connected && (mask&(1<<i))!=0;
            window.Show(i,visible);
            anyConnected|=connected;
            anyVisible|=visible;
        }
        statusSeparator.Available=anyConnected;
        fallback.Text=anyConnected ? "ChargeTray · Значки скрыты" : "ChargeTray · Нет подключённых устройств";
        fallback.Visible=!anyVisible;
    }

    void Update(int i,Reading r)
    {
        rows[i].Text=$"{labels[i]}   {r.Summary}";
        if(!check)window.Set(i,Badge(i,r),rows[i].Text!);
    }

    [DllImport("user32")] static extern bool DestroyIcon(nint icon);

    Icon Badge(int i,Reading r)
    {
        int size=SystemInformation.SmallIconSize.Width;
        using var bmp=new Bitmap(size,size);
        using var g=Graphics.FromImage(bmp);
        g.ScaleTransform(size/32f,size/32f);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        Color accent=colors[i];
        using var bg=new SolidBrush(Color.FromArgb(20,25,37));
        g.FillRoundedRectangle(bg,new RectangleF(0,0,32,32),new SizeF(7,7));
        using var stripe=new SolidBrush(accent);
        g.FillRoundedRectangle(stripe,new RectangleF(4,2,24,4),new SizeF(2,2));
        bool charging=r.Charging==true;
        if(charging)
        {
            PointF[] bolt=[new(7,8),new(0,21),new(4,21),new(2,31),new(10,16),new(6,16)];
            g.FillPolygon(Brushes.Gold,bolt);
        }
        var text=r.Percent?.ToString()??"–";
        using var font=new Font("Segoe UI",24,FontStyle.Bold,GraphicsUnit.Pixel);
        using var digits=new GraphicsPath();
        digits.AddString(text,font.FontFamily,(int)font.Style,24,Point.Empty,StringFormat.GenericTypographic);
        var bounds=digits.GetBounds();
        float left=charging?10:2;
        float width=Math.Min(30-left,bounds.Width*1.14f);
        float height=r.Percent==null?4:19;
        float x=left+(30-left-width)/2;
        using var transform=new Matrix(width/bounds.Width,0,0,height/bounds.Height,
            x-bounds.X*width/bounds.Width,18.5f-height/2-bounds.Y*height/bounds.Height);
        digits.Transform(transform);
        using var ink=new SolidBrush(r.Percent==null ? Color.Silver :
            r.Percent<=20&&!charging ? Color.Salmon : accent);
        g.FillPath(ink,digits);
        var handle=bmp.GetHicon();
        try { using var icon=Icon.FromHandle(handle);return (Icon)icon.Clone(); }
        finally { DestroyIcon(handle); }
    }

    protected override void ExitThreadCore()
    {
        closed=true;
        foreach(var timer in timers)timer.Dispose();
        if(!busy[1])Hid.Reset();
        window.Dispose();
        fallback.Dispose();
        menu.Dispose();
        base.ExitThreadCore();
    }
}





