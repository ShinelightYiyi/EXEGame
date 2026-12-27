namespace Neon.Pulse
{
    public enum Command { Up, Left, Down, Right, Dash, Guard, Blade, Shot, First, Second, Swap, Ultimate }

    // Text only. The view assembly has no dependency on Unity's device layer.
    public sealed class ButtonHints
    {
        public static readonly string[] Names={"向上","向左","向下","向右","冲刺","格挡","刀击","连射","技能一","技能二","换牌","终式"};
        public readonly string[] Labels=new string[12];
        public bool Toggle, Pad;
        public string Move, Guide, Compact;
        public string this[Command command]=>Labels[(int)command];
        public string Guard=>this[Command.Guard];
        public string Swap=>this[Command.Swap];
        public string Ult=>this[Command.Ultimate];
        public string Skill(int slot)=>this[slot==0?Command.First:Command.Second];

        public void Refresh()
        {
            Move=Pad?"左摇杆":string.Concat(Labels[0],Labels[1],Labels[2],Labels[3]);
            if(Move=="↑←↓→")Move="方向键";
            string attack=Labels[6]+" / "+Labels[7],cards=Skill(0)+" / "+Skill(1);
            string swap=Toggle?"点按 "+Swap+" 换牌":Swap+" + 槽位 换牌";
            Guide=Move+" 移动     "+Labels[4]+" 冲刺     "+attack+" 刀枪     "+Guard+" 格挡     "+cards+" 出牌     "+swap+"     "+Ult+" 终式";
            Compact=Move+"    "+Labels[4]+" 冲刺    "+Guard+" 格挡    "+Labels[6]+"/"+Labels[7]+" 刀枪    "+
                Skill(0)+"/"+Skill(1)+" 出牌    "+Swap+(Toggle?" 点换":" 换牌")+"    "+Ult+" 终式";
        }
    }

    public sealed class BindingView
    {
        public readonly ButtonHints[] Keys={new(),new()},Pads={new(),new()};
        public readonly ButtonHints Draft=new();
        public bool Pad1,Pad2, EditingPad, Dirty;
        public int Player,Listen=-1;
        public string Feedback="";
        public ButtonHints One=>Pad1?Pads[0]:Keys[0];
        public ButtonHints Two=>Pad2?Pads[1]:Keys[1];
    }
}
