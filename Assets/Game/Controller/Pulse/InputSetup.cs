using UnityEngine;
using UnityEngine.InputSystem;

namespace Neon.Pulse
{
    public sealed partial class PulseGame
    {
        const string InputSlot="relay.controls.v1";
        BattleBindings controls, draft;
        bool isolated;
        public void SetBindings(BattleBindings settings,bool temporary=true)
        {
            isolated=temporary;
            controls=settings?.Copy()??new BattleBindings();
            for(int seat=0;seat<2;seat++)
            {
                controls.Present(seat,false,d.Buttons.Keys[seat]);
                controls.Present(seat,true,d.Buttons.Pads[seat]);
            }
            d.Swap=d.Swap2=false;tapA=tapB=0;
            primary.Reset();secondary.Reset();
        }
        void LoadBindings()
        {
            bool skip=Application.isBatchMode;
            BattleBindings.TryRead(skip?null:PlayerPrefs.GetString(InputSlot,""),out var saved);
            SetBindings(saved,skip);
        }
        void OpenBindings()
        {
            draft=controls.Copy();
            var b=d.Buttons;
            b.Player=0;b.EditingPad=b.Dirty=false;b.Listen=-1;b.Feedback="";
            draft.Present(0,false,b.Draft);
            Switch(Panel.Bindings);
        }
        void CloseBindings(bool apply)
        {
            if(apply)
            {
                if(!isolated&&!Automated)
                {
                    try
                    {
                        PlayerPrefs.SetString(InputSlot,draft.Encode());
                        PlayerPrefs.Save();
                    }
                    catch(PlayerPrefsException)
                    {
                        d.Buttons.Feedback="本机写入失败，请检查剩余磁盘空间。";return;
                    }
                }
                SetBindings(draft,isolated);
                if(d.Mode==Mode.Drill&&passed==0)d.Status=LessonHint();
            }
            draft=null;d.Buttons.Listen=-1;
            Switch(Panel.Settings);d.Cursor=3;
            if(apply)Message("已应用两位玩家的战斗按键");
        }
        void BindingClick(int index)
        {
            var b=d.Buttons;
            if(b.Listen>=0){b.Listen=-1;b.Feedback="已取消录入";return;}
            b.Feedback="";
            int count=b.EditingPad?8:12;
            if(index==0)b.Player=1-b.Player;
            else if(index==1)b.EditingPad=!b.EditingPad;
            else if(index==2){draft.ToggleSwap(b.Player);b.Dirty=true;}
            else if(index<3+count){b.Listen=index-3+(b.EditingPad?4:0);d.Cursor=index;}
            else switch(index-3-count)
            {
                case 0:
                    draft=new BattleBindings();b.Dirty=true;
                    b.Feedback="两位玩家的键盘和手柄已恢复预设，应用后生效。";break;
                case 1:CloseBindings(false);return;
                case 2:CloseBindings(true);return;
            }
            draft.Present(b.Player,b.EditingPad,b.Draft);
        }
        void RecordBinding(Keyboard k,Gamepad pad)
        {
            var b=d.Buttons;
            int prior=-1;
            bool ok=false;
            if(captured==Key.Escape||Down(k?.escapeKey)||Down(pad?.startButton)){b.Listen=-1;b.Feedback="已取消录入";return;}
            if(b.EditingPad)
            {
                if(pad==null)return;
                foreach(var button in BattleBindings.Assignable)
                    if(Down(pad[button])){ok=draft.Bind(b.Player,(Command)b.Listen,button,out prior);break;}
                if(!ok)return;
            }
            else
            {
                if(captured==Key.None)return;
                if(!draft.Bind(b.Player,(Command)b.Listen,captured,out prior))
                {
                    b.Feedback="该键由菜单、训练或系统使用，换一个键。";
                    return;
                }
            }
            draft.Present(b.Player,b.EditingPad,b.Draft);
            bool exchanged=prior>=0&&prior!=b.Player*12+b.Listen;
            b.Feedback=ButtonHints.Names[b.Listen]+"    "+b.Draft.Labels[b.Listen]+
                (exchanged?"    已与 P"+(1+prior/12)+" 的「"+ButtonHints.Names[prior%12]+"」互换":"    已设置");
            b.Listen=-1;b.Dirty=true;
        }
    }
}
