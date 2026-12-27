using System;
using System.Globalization;
using System.Security.Cryptography;
using UnityEngine;

namespace Neon.Pulse
{
    public sealed partial class PulseGame
    {
        static string NextRoomCode()
        {
            using var source=RandomNumberGenerator.Create();
            var bytes=new byte[4];
            source.GetBytes(bytes);
            return (BitConverter.ToUInt32(bytes,0)%1000000).ToString("D6",CultureInfo.InvariantCulture);
        }
        void BeginConnectionSetup()
        {
            d.RoomCode=NextRoomCode();
            d.PortText=Port.ToString(CultureInfo.InvariantCulture);
            d.LocalOnly=LoopbackOnly;
            d.PinLocal=LoopbackOnly;
            d.Status="仅用于可信的本机或局域网。邀请内含地址和房间码，请只分享给对手。";
            Go(Panel.Connect);
        }
        public bool LoadInvitation(string value)
        {
            if(d.Page!=Panel.Connect||Busy)return false;
            if(!RoomInvite.TryRead(value,out var invite)||
                LoopbackOnly&&!invite.Address.StartsWith("127.",StringComparison.Ordinal))return false;
            d.Address=invite.Address;d.PortText=invite.Port.ToString(CultureInfo.InvariantCulture);
            d.RoomCode=invite.Code;d.Edit=-1;d.Cursor=3;
            return true;
        }
        public bool TryInvitation(out string value)
        {
            value="";
            if(d.Page!=Panel.Room||!d.Host||d.Rejoin||d.Countdown>0||
               !RoomInvite.TryCreate(d.RoomAddress,Port,d.RoomCode,out var invitation))return false;
            value=invitation.ToString();
            return true;
        }
        void PasteInvitation()
        {
            if(Automated||Application.isBatchMode)return;
            try
            {
                if(LoadInvitation(GUIUtility.systemCopyBuffer))
                    Message("已填入邀请，请核对地址和端口后再加入");
                else Message("邀请无效，需要 NR 开头的本机或局域网邀请",2);
            }
            catch(Exception){Message("无法读取剪贴板，可以手动填写");}
        }
        void RoomAction(int action)
        {
            if(action==0){Back();return;}
            if(!TryInvitation(out string invite))return;
            if(action==1&&!Automated&&!Application.isBatchMode)
            {
                try{GUIUtility.systemCopyBuffer=invite;Message("邀请已复制，内含地址、端口与房间码");}
                catch(Exception){Message("复制失败，可手动分享房间信息");}
            }
            if(action==2)
            {
                var all=net.Room.LocalAddresses;
                int begin=Array.IndexOf(all,d.RoomAddress);
                for(int i=1;i<all.Length;i++)
                {
                    var address=all[(begin+i)%all.Length];
                    if(address.StartsWith("127.",StringComparison.Ordinal))continue;
                    d.RoomAddress=address;
                    d.Peers=string.Join("     ",Array.FindAll(all,ip=>ip!=address&&!ip.StartsWith("127.",StringComparison.Ordinal)));
                    return;
                }
            }
        }
        ref string EditField()
        {
            if(d.Edit==0)return ref d.Address;
            if(d.Edit==2)return ref d.PortText;
            return ref d.RoomCode;
        }
    }
}
