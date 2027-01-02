using System.Runtime.InteropServices;

namespace ChargeTray;

static partial class Hid
{
    public const string Absent="Не подключён";

    public static Reading DualShock()
    {
        try
        {
            var paths=Paths();
            Reading fallback=new(Error:Absent);
            foreach(bool bt in new[]{false,true})
            foreach(string path in paths)
            {
                string id=path.Split('#').ElementAtOrDefault(1) ?? string.Empty;
                bool match=bt
                    ? id.EndsWith("_VID&0002054C_PID&05C4") || id.EndsWith("_VID&0002054C_PID&09CC")
                    : id is "VID_054C&PID_05C4" or "VID_054C&PID_09CC" or "VID_054C&PID_09CC&MI_03" or "VID_054C&PID_05C4&MI_03";
                if(!match)continue;
                try
                {
                    var result=ReadController(path,bt);
                    if(result.Percent!=null)return result;
                    fallback=result;
                }
                catch(Exception ex) when(ex is IOException or OperationCanceledException or UnauthorizedAccessException)
                {
                    fallback=new(Error:"Нет ответа");
                }
            }
            return fallback;
        }
        catch(IOException){return new(Error:"HID недоступен");}
    }

    static Reading ReadController(string path,bool bt)
    {
        using var h=Open(path,true);
        if(h.IsInvalid || !HidD_GetPreparsedData(h,out var d))return new(Error:"HID недоступен");
        ushort[] caps=new ushort[32];
        try
        {
            if(HidP_GetCaps(d,caps)<0 || caps[0]!=5 || caps[1]!=1 ||
                (bt ? caps[2] is not (78 or 547) : caps[2]!=64))
                return new(Error:"Неизвестный формат HID");
        }
        finally { HidD_FreePreparsedData(d); }

        using var stream=new FileStream(h,FileAccess.Read,caps[2],true);
        using var timeout=new CancellationTokenSource(2000);
        byte[] data=new byte[caps[2]];
        bool requested=false;
        while(!timeout.IsCancellationRequested)
        {
            int n=stream.ReadAsync(data.AsMemory(),timeout.Token).AsTask().GetAwaiter().GetResult();
            if(n==0)break;
            if(!bt && n==64 && data[0]==1)return Battery(data[30],"USB");
            if(bt && (n==78 || n==547) && data[0]==0x11 && ValidCrc(data))
                return Battery(data[32],"Bluetooth");
            // Basic Bluetooth reports omit battery status. Reading calibration enables extended reports.
            if(bt && data[0]==1 && !requested && caps[4]>=41)
            {
                requested=true;
                var calibration=new byte[41];
                calibration[0]=5;
                if(!HidD_GetFeature(h,calibration,calibration.Length))break;
            }
        }
        return new(Error:"Нет данных о заряде");
    }

    static bool ValidCrc(byte[] data)
    {
        uint crc=0xffffffff;
        for(int i=-1;i<74;i++)
        {
            crc^=i<0 ? 0xa1u : data[i];
            for(int bit=0;bit<8;bit++)
                crc=(crc>>1)^((crc&1)!=0 ? 0xedb88320u : 0u);
        }
        return ~crc==BitConverter.ToUInt32(data,74);
    }

    static Reading Battery(byte status,string connection)
    {
        int level=status&15;
        bool cable=(status&16)!=0;
        if(cable && level==11)return new(100,false,Connection:connection,Full:true);
        if(level>10)return new(Error:cable && level>=14 ? "Ошибка зарядки" : "Статус неизвестен",Connection:connection);
        return new(level*10,cable,Connection:connection);
    }
}
