using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Text;

namespace ChargeTray;

record Reading(int? Percent = null, bool? Charging = null, int? Millivolts = null, string? Error = null, string? Connection = null, bool Full = false)
{
    public string Summary => (Connection==null ? "" : Connection+" · ") + (Error ?? $"{Percent}% · " +
        (Full ? "Заряжен" : Charging switch { true => "Зарядка", false => "От батареи", null => "Статус неизвестен" }) +
        (Millivolts is int m ? $" · {m} мВ" : ""));
}

static partial class Hid
{
    [DllImport("cfgmgr32", CharSet=CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_List_SizeW(out int length, ref Guid cls, string? id, int flags);
    [DllImport("cfgmgr32", CharSet=CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_ListW(ref Guid cls, string? id, [Out] char[] paths, int length, int flags);
    [DllImport("kernel32",CharSet=CharSet.Unicode)]
    static extern SafeFileHandle CreateFile(string path,uint access,int share,nint security,int mode,int flags,nint template);
    [DllImport("hid")] static extern bool HidD_GetAttributes(SafeFileHandle h,[In,Out] byte[] a);
    [DllImport("hid")] static extern bool HidD_GetProductString(SafeFileHandle h,[Out] byte[] b,int n);
    [DllImport("hid")] static extern bool HidD_GetPreparsedData(SafeFileHandle h,out nint d);
    [DllImport("hid")] static extern bool HidD_FreePreparsedData(nint d);
    [DllImport("hid")] static extern int HidP_GetCaps(nint d,[Out] ushort[] c);
    [DllImport("hid")] static extern int HidP_GetValueCaps(int t,[Out] byte[] b,ref ushort n,nint d);
    [DllImport("hid")] static extern bool HidD_SetFeature(SafeFileHandle h,byte[] b,int n);
    [DllImport("hid")] static extern bool HidD_GetFeature(SafeFileHandle h,[In,Out] byte[] b,int n);

    static string[] Paths()
    {
        Guid cls = new("4d1e55b2-f16f-11cf-88cb-001111000030");
        for (int attempt=0; attempt<3; attempt++)
        {
            if (CM_Get_Device_Interface_List_SizeW(out int len, ref cls,null,0)!=0) continue;
            var buf = new char[len];
            if (CM_Get_Device_Interface_ListW(ref cls,null,buf,len,0)==0)
                return new string(buf).ToUpperInvariant().Split('\0',StringSplitOptions.RemoveEmptyEntries);
        }
        throw new IOException("HID enumeration");
    }

    static SafeFileHandle Open(string path, bool input=false) =>
        CreateFile(path,input ? 0x80000000u : 0,3,0,3,input ? 0x40000000 : 0,0);

    static bool Matches(SafeFileHandle h, int page,int usage,int input,int feature,int report)
    {
        if (h.IsInvalid || !HidD_GetPreparsedData(h,out var d)) return false;
        try
        {
            ushort[] caps=new ushort[32];
            byte[] value=new byte[72];
            ushort n=1;
            return HidP_GetCaps(d,caps)>=0 && caps[1]==page && caps[0]==usage &&
                caps[2]==input && caps[3]==0 && caps[4]==feature &&
                HidP_GetValueCaps(input>0 ? 0 : 2,value,ref n,d)>=0 && n==1 && value[2]==report;
        }
        finally { HidD_FreePreparsedData(d); }
    }

    // Only the headset worker owns this handle. Never reuse it across receiver changes.
    static SafeFileHandle? receiver;
    static string? receiverPath;
    public static void Reset()
    {
        receiver?.Dispose();
        receiver=null;
        receiverPath=null;
    }

    public static Reading Poll(bool mouse)
    {
        try
        {
            var paths=Paths();
            if(mouse)return MousePower(paths);
            var result=Graphite(paths);
            if(result.Error!=null)Reset();
            return result;
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or UnauthorizedAccessException)
        {
            if(!mouse)Reset();
            return new(Error:"Нет ответа");
        }
    }

    // Areson GetPower: separate input and feature collections on the same receiver.
    static Reading MousePower(string[] paths)
    {
        var p=paths.FirstOrDefault(x=>x.Contains("#VID_25A7&PID_FA07&MI_01&COL05#"));
        if (p==null) return new(Error:"Нет приёмника");
        var q=p.Replace("&COL05#","&COL07#").Replace("&0004#","&0006#");
        if (!paths.Contains(q)) return new(Error:"Нет интерфейса");
        using var h=Open(p,true);
        using var f=Open(q);
        if (!Matches(h,0xff01,0,17,0,9) || !Matches(f,0xff02,2,0,17,8)) return new(Error:"HID недоступен");
        using var stream=new FileStream(h,FileAccess.Read,17,true);
        var cmd=new byte[17];
        cmd[0]=8; cmd[1]=4; cmd[16]=0x49;
        if (!HidD_SetFeature(f,cmd,17)) throw new IOException();
        using var timeout=new CancellationTokenSource(2000);
        byte[] b=new byte[17];
        while (stream.ReadAsync(b.AsMemory(),timeout.Token).AsTask().GetAwaiter().GetResult()==17)
        {
            if (b[0]==9 && b[1]==4 && b[2]==0 && b[5]==2 && b[6]<=10 && b.Sum(x=>(int)x)%256==0x55)
                return new(b[6]*10,b[7]!=0);
        }
        throw new IOException();
    }

    static byte[] Ask(SafeFileHandle h, params byte[] request)
    {
        var data=new byte[64];
        request.CopyTo(data,0);
        if (!HidD_SetFeature(h,data,64)) throw new IOException();
        Thread.Sleep(300);
        var reply=new byte[64];
        reply[0]=0xaa;
        if (!HidD_GetFeature(h,reply,64)) throw new IOException();
        return reply;
    }

    // Fixed Graphite 0309 telemetry only. Stop on any unexpected identity or layout.
    static Reading Graphite(string[] paths)
    {
        var wired=paths.Any(x=>x.Contains("#VID_0D8C&PID_0379&MI_00&"));
        var devices=paths.Where(x=>x.Contains("#VID_4C4A&PID_4155&MI_00&COL02#")).ToArray();
        if (devices.Length==0) return new(Error:wired ? "USB · заряд недоступен" : "Нет приёмника");
        if (devices.Length>1) return new(Error:"Несколько приёмников");
        if(wired)return new(Error:"USB · заряд недоступен");
        if(receiverPath==devices[0] && receiver!=null)return Measure(receiver);
        Reset();
        var h=receiver=Open(devices[0]);
        var attr=new byte[12]; attr[0]=12;
        var name=new byte[254];
        if (!Matches(h,0xff22,1,0,64,0xaa) || !HidD_GetAttributes(h,attr) ||
            Convert.ToHexString(attr,4,6)!="4A4C55411200" || !HidD_GetProductString(h,name,name.Length) ||
            Encoding.Unicode.GetString(name).TrimEnd('\0')!="Graphite 2 Pro Wireless")
            return new(Error:"Приёмник недоступен");
        var version=Ask(h,0xaa,1,0);
        if (Convert.ToHexString(version,0,12)!="AA0100000309FF2512041708") return new(Error:"Неизвестный ответ");
        var layout=Ask(h,0xaa,3,0,1,4,1,0,0xf9,0xf8);
        if (Convert.ToHexString(layout,0,9)!="AA0304C0F90001F9F8") throw new IOException();
        receiverPath=devices[0];
        return Measure(h);
    }

    static Reading Measure(SafeFileHandle h)
    {
        var state=Ask(h,0xaa,3,0,1,32,1,0,0xa1,0xba);
        int mv=BitConverter.ToUInt16(state,33);
        if (Convert.ToHexString(state,0,3)!="AA0320" || mv is <2000 or >5000) throw new IOException();
        var level=Ask(h,0xaa,3,0,1,1,1,0,0xa2,0x4d);
        if (Convert.ToHexString(level,0,3)!="AA0301" || level[3]>100) throw new IOException();
        return new(level[3],state[3] switch { 0=>false,1=>true,_=>null },mv);
    }
}

