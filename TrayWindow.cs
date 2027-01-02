using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace ChargeTray;

// Hidden top-level window receives TaskbarCreated when Explorer restarts.
sealed class TrayWindow : NativeWindow, IDisposable
{
    static readonly Guid[] ids = [
        new("C60240E4-97A4-4209-AF8C-59B6622095D3"),
        new("A2962B2C-CCB8-4A4D-8BFE-0ED5FD036158"),
        new("87D40436-DF61-47EC-AF54-4A845ED24116")
    ];
    const int Callback = 0x8001;
    const uint Add=0, Modify=1, Delete=2, GuidFlag=0x20;
    readonly uint recreated=RegisterWindowMessage("TaskbarCreated");
    readonly Icon?[] images=new Icon?[ids.Length];
    readonly string[] tips=["","",""];
    readonly bool[] shown=new bool[ids.Length];
    public event Action? OpenMenu;

    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct Data
    {
        public int size;
        public nint hwnd;
        public uint id, flags, callback;
        public nint icon;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string tip;
        public uint state, mask;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string info;
        public uint version;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string title;
        public uint infoFlags;
        public Guid guid;
        public nint balloon;
    }

    [DllImport("shell32",CharSet=CharSet.Unicode)] static extern bool Shell_NotifyIcon(uint op,ref Data data);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
    [DllImport("user32")] static extern bool SetForegroundWindow(nint hwnd);

    public TrayWindow() => CreateHandle(new CreateParams { Caption="ChargeTray.Host",Style=0 });
    bool Send(int i,uint op)
    {
        var data=new Data { size=Marshal.SizeOf<Data>(), hwnd=Handle, id=(uint)i+1,
            flags=op==Delete ? GuidFlag : GuidFlag|7, callback=Callback, guid=ids[i],
            tip=tips[i], info="",title="",icon=images[i]?.Handle??0 };
        return Shell_NotifyIcon(op,ref data);
    }

    public void Set(int i,Icon icon,string tip,bool visible)
    {
        using var old=images[i];
        images[i]=icon;
        tips[i]=tip;
        Show(i,visible);
    }

    public void Show(int i,bool visible)
    {
        if(!visible)
        {
            if(shown[i])Send(i,Delete);
            shown[i]=false;
            return;
        }
        shown[i]=shown[i] ? Send(i,Modify)||Send(i,Add) : Send(i,Add)||Send(i,Modify);
    }

    // Explorer's Windows 11 preference is undocumented. Register even a disconnected DS4 before looking up its GUID.
    public bool Pin()
    {
        for(int i=0;i<ids.Length;i++)if(!shown[i])Show(i,true);
        using var root=Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings");
        if(root==null)return false;
        var found=new HashSet<Guid>();
        foreach(string name in root.GetSubKeyNames())
        {
            using var k=root.OpenSubKey(name);
            if(!Guid.TryParse(k?.GetValue("IconGuid") as string,out Guid guid)||!ids.Contains(guid))continue;
            using var entry=root.OpenSubKey(name,true);
            if(entry==null)continue;
            entry.SetValue("IsPromoted",1,RegistryValueKind.DWord);
            if(entry.GetValue("IsPromoted") is 1)found.Add(guid);
        }
        for(int i=0;i<ids.Length;i++){ Show(i,false); Show(i,true); }
        return found.Count==ids.Length && shown.All(x=>x);
    }

    protected override void WndProc(ref Message m)
    {
        if(m.Msg==recreated && recreated!=0)
        {
            for(int i=0;i<ids.Length;i++)if(shown[i]){shown[i]=false; Show(i,true);}
        }
        else if(m.Msg==Callback && (int)m.LParam is 0x202 or 0x205 or 0x401)
        {
            SetForegroundWindow(Handle);
            OpenMenu?.Invoke();
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        for(int i=0;i<ids.Length;i++){Show(i,false);images[i]?.Dispose();}
        DestroyHandle();
    }
}
