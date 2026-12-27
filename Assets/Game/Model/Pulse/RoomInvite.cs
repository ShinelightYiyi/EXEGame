using System;
using System.Globalization;

namespace Neon.Pulse
{
    // A copyable description of a private game room, never a URL or a
    // command. Parsing it is side-effect free and never starts a connection.
    public readonly struct RoomInvite
    {
        public readonly string Address,Code;
        public readonly int Port;
        RoomInvite(string address,int port,string code)
        {
            Address=address;Port=port;Code=code;
        }
        public override string ToString()=>"NR "+Address+":"+Port.ToString(CultureInfo.InvariantCulture)+" #"+Code;

        public static bool ValidCode(string value)
        {
            if(value?.Length!=6)return false;
            foreach(char c in value)if(c<'0'||c>'9')return false;
            return true;
        }
        public static bool ValidPort(string value,out int port)
        {
            port=0;
            if(string.IsNullOrEmpty(value))return false;
            foreach(char c in value)if(c<'0'||c>'9')return false;
            return value.Length<=5&&value[0]!='0'&&
                int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out port)&&port>=1024&&port<=65535;
        }
        public static bool Local(string value)
        {
            if(string.IsNullOrEmpty(value)||value.Length>15)return false;
            int a=0,b=0,part=0,start=0,n=0;
            for(int i=0;i<=value.Length;i++)
            {
                if(i<value.Length&&value[i]!='.')
                {
                    if(value[i]<'0'||value[i]>'9'||i-start>=3)return false;
                    n=n*10+value[i]-'0';
                    continue;
                }
                if(n>255||start==i||i-start>1&&value[start]=='0'||part>=4)return false;
                if(part==0)a=n;
                if(part==1)b=n;
                part++;n=0;start=i+1;
            }
            return part==4&&(a==127||a==10||a==172&&b>=16&&b<=31||a==192&&b==168||a==169&&b==254);
        }
        public static bool TryCreate(string address,int port,string code,out RoomInvite invite)
        {
            invite=default;
            if(!Local(address)||port<1024||port>65535||!ValidCode(code))return false;
            invite=new RoomInvite(address,port,code);return true;
        }
        public static bool TryRead(string text,out RoomInvite invite)
        {
            invite=default;
            if(string.IsNullOrEmpty(text)||text.Length>64)return false;
            text=text.Trim();
            if(!text.StartsWith("NR ",StringComparison.OrdinalIgnoreCase))return false;
            int colon=text.IndexOf(':',3),hash=text.IndexOf(" #",StringComparison.Ordinal);
            if(colon<=3||hash<=colon+1||hash+8!=text.Length||
                !ValidPort(text.Substring(colon+1,hash-colon-1),out int port))return false;
            return TryCreate(text.Substring(3,colon-3),port,text.Substring(hash+2),out invite);
        }
    }
}
