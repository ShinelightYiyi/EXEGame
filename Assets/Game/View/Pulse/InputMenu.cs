using static Neon.Ink;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        void Bindings()
        {
            var b=d.Buttons;var hints=b.Draft;
            bool pad=b.EditingPad,recording=b.Listen>=0;
            Header("战斗按键","C O N T R O L S     /     P"+(b.Player+1),
                b.Dirty?"改动尚未应用":"仅保存在本机    /    联机对手不受影响");
            Button("玩家",90,174,301,62,"P"+(b.Player+1)+"    ⇄");
            Button("输入设备",408,174,369,62,pad?"手柄    ⇄":"键盘    ⇄");
            Button("换牌方式",794,174,716,62,hints.Toggle?"点按后选槽，再按取消":"按住换牌键，再选择槽位");
            int count=pad?8:12;
            float step=pad?91:64;
            for(int i=0;i<count;i++)
            {
                int index=pad?i+4:i;
                float x=90+(i%2)*718,y=269+i/2*step,h=step-9;
                bool listen=b.Listen==index;
                bool focus=Hit(x,y,702,h,out float m);
                PanelCut(x,y,702,h,listen?Blue:focus?Deck:Deep);
                if(focus||listen)p.Rect(x,y,4,h,Ice);
                float mid=y+h*.5f;
                Label((index+1).ToString("00"),x+27,mid,15,listen?Snow:Dust,L,true);
                Label(ButtonHints.Names[index],x+99+4*m,mid,21,Snow,L,true);
                if(listen)Label(pad?"请按手柄按钮":"请按键",x+670,mid,20,Snow,R,true);
                else
                {
                    string key=hints.Labels[index];
                    PanelCut(x+573,mid-18,103,36,focus?Snow:Rule,6);
                    Label(key,x+624,mid,19,focus?Void:Ice,C,true);
                }
            }
            Label(b.Feedback!=""?b.Feedback:pad?
                "使用 Xbox 键名。左摇杆或十字键移动，按下左右摇杆分别为 LS 和 RS。":
                "两位玩家共用键盘。重复绑定会互换，N 代表数字小键盘。M、T、1 到 4 和菜单键保留。",90,675,19,Fog);
            Label(recording?"ESC 或开始键取消录入":pad?"左摇杆与十字键固定":"方向键或鼠标选中动作",1510,675,18,Ice,R,true);
            Button("全部恢复默认",90,722,437,64,"P1   +   P2");
            Button("放弃改动",544,722,412,64,"ESC");
            Button("应用并返回",973,722,537,64,"SAVE",true);
            Footer(recording?"正在录入按键    /    ESC 取消":"选择动作后按 ENTER 或手柄 A 改键     ESC 放弃");
        }
    }
}
