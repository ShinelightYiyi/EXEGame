using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Neon.Pulse
{
    // A binding changes only the client's controls. Replays and LAN orders
    // contain actions, never equipment identifiers, scan codes or key names.
    [Serializable]
    public sealed class BattleBindings
    {
        const int KeysPerSeat=12, ButtonsPerSeat=8;
        [SerializeField] int version=1;
        [SerializeField] Key[] keys={
            Key.W,Key.A,Key.S,Key.D,Key.Space,Key.F,Key.J,Key.K,Key.U,Key.I,Key.R,Key.Q,
            Key.UpArrow,Key.LeftArrow,Key.DownArrow,Key.RightArrow,Key.Numpad0,Key.Numpad3,
            Key.Numpad1,Key.Numpad2,Key.Numpad4,Key.Numpad5,Key.Numpad7,Key.Numpad6
        };
        [SerializeField] GamepadButton[] buttons={
            GamepadButton.South,GamepadButton.LeftShoulder,GamepadButton.East,GamepadButton.RightShoulder,
            GamepadButton.West,GamepadButton.North,GamepadButton.LeftTrigger,GamepadButton.RightTrigger,
            GamepadButton.South,GamepadButton.LeftShoulder,GamepadButton.East,GamepadButton.RightShoulder,
            GamepadButton.West,GamepadButton.North,GamepadButton.LeftTrigger,GamepadButton.RightTrigger
        };
        [SerializeField] bool[] toggle={false,false};
        public static readonly GamepadButton[] Assignable={
            GamepadButton.South,GamepadButton.East,GamepadButton.West,GamepadButton.North,
            GamepadButton.LeftShoulder,GamepadButton.RightShoulder,GamepadButton.LeftTrigger,
            GamepadButton.RightTrigger,GamepadButton.LeftStick,GamepadButton.RightStick
        };

        public Key KeyAt(int seat,Command op)=>keys[seat*KeysPerSeat+(int)op];
        public GamepadButton PadAt(int seat,Command op)=>buttons[seat*ButtonsPerSeat+(int)op-4];
        public bool Toggle(int seat)=>toggle[seat];
        public void ToggleSwap(int seat)=>toggle[seat]=!toggle[seat];
        public bool Free(Key alias,int seats)=>Array.IndexOf(keys,alias,0,seats*KeysPerSeat)<0;
        public string Encode()=>JsonUtility.ToJson(this);
        public BattleBindings Copy()
        {
            var copy=(BattleBindings)MemberwiseClone();
            copy.keys=(Key[])keys.Clone();copy.buttons=(GamepadButton[])buttons.Clone();copy.toggle=(bool[])toggle.Clone();
            return copy;
        }
        public static bool TryRead(string json,out BattleBindings result)
        {
            result=new BattleBindings();
            if(string.IsNullOrEmpty(json)||json.Length>2048)return false;
            try
            {
                // FromJson may run field initializers, so an incomplete document
                // must start from an explicitly invalid record before decoding.
                var b=new BattleBindings{version=0,keys=null,buttons=null,toggle=null};
                JsonUtility.FromJsonOverwrite(json,b);
                if(b.version!=1||b.toggle?.Length!=2||
                   b.keys?.Length!=2*KeysPerSeat||b.buttons?.Length!=2*ButtonsPerSeat)return false;
                for(int i=0;i<b.keys.Length;i++)
                    if(!Allowed(b.keys[i])||Array.IndexOf(b.keys,b.keys[i])!=i)return false;
                for(int i=0;i<b.buttons.Length;i++)
                    if(Array.IndexOf(Assignable,b.buttons[i])<0||
                        Array.IndexOf(b.buttons,b.buttons[i],i/ButtonsPerSeat*ButtonsPerSeat)!=i)return false;
                result=b;return true;
            }
            catch(ArgumentException){return false;}
        }
        static bool Allowed(Key k)
        {
            if(k==Key.T||k==Key.M)return false; // restart and mute
            return k==Key.Space||k>=Key.Backquote&&k<=Key.Z||k>=Key.Digit5&&k<=Key.RightShift||
                   k==Key.LeftCtrl||k==Key.RightCtrl||k>=Key.LeftArrow&&k<=Key.Delete||
                   k>=Key.NumpadDivide&&k<=Key.F12;
        }
        // Swapping an existing assignment keeps every command reachable,
        // even when two people share one keyboard. Discard cancels all edits.
        public bool Bind(int seat,Command op,Key key,out int previous)
        {
            previous=-1;
            if((uint)seat>1||(uint)op>=KeysPerSeat||!Allowed(key))return false;
            int i=seat*KeysPerSeat+(int)op;
            previous=Array.IndexOf(keys,key);
            if(previous>=0)keys[previous]=keys[i];
            keys[i]=key;return true;
        }
        public bool Bind(int seat,Command op,GamepadButton button,out int previous)
        {
            previous=-1;
            if((uint)seat>1||op<Command.Dash||(uint)op>=KeysPerSeat||Array.IndexOf(Assignable,button)<0)return false;
            int first=seat*ButtonsPerSeat,i=first+(int)op-4;
            int at=Array.IndexOf(buttons,button,first,ButtonsPerSeat);
            if(at>=0){buttons[at]=buttons[i];previous=seat*KeysPerSeat+4+at-first;}
            buttons[i]=button;return true;
        }
        public void Present(int seat,bool pad,ButtonHints hints)
        {
            hints.Toggle=Toggle(seat);hints.Pad=pad;
            for(int i=0;i<KeysPerSeat;i++)
                hints.Labels[i]=!pad?Label(KeyAt(seat,(Command)i)):i<4?"左摇杆":Label(PadAt(seat,(Command)i));
            hints.Refresh();
        }
        static string Label(GamepadButton b)=>b switch
        {
            GamepadButton.South=>"A",GamepadButton.East=>"B",GamepadButton.West=>"X",GamepadButton.North=>"Y",
            GamepadButton.LeftShoulder=>"LB",GamepadButton.RightShoulder=>"RB",
            GamepadButton.LeftTrigger=>"LT",GamepadButton.RightTrigger=>"RT",
            GamepadButton.LeftStick=>"LS",GamepadButton.RightStick=>"RS",_=>"?"
        };
        static string Label(Key k)
        {
            if(k>=Key.Digit5&&k<=Key.Digit0)return k==Key.Digit0?"0":((int)k-(int)Key.Digit1+1).ToString();
            if(k>=Key.Numpad0&&k<=Key.Numpad9)return "N"+((int)k-(int)Key.Numpad0);
            return k switch
            {
                Key.LeftArrow=>"←",Key.RightArrow=>"→",Key.UpArrow=>"↑",Key.DownArrow=>"↓",Key.Space=>"空格",
                Key.LeftShift=>"左⇧",Key.RightShift=>"右⇧",Key.LeftCtrl=>"LC",Key.RightCtrl=>"RC",
                Key.Minus=>"-",Key.Equals=>"=",Key.Comma=>",",Key.Period=>".",Key.Quote=>"'",
                Key.Semicolon=>";",Key.Slash=>"/",Key.Backslash=>"\\",Key.Backquote=>"`",
                Key.LeftBracket=>"[",Key.RightBracket=>"]",Key.Backspace=>"退格",Key.PageDown=>"Pg↓",Key.PageUp=>"Pg↑",
                Key.Home=>"首",Key.End=>"尾",Key.Insert=>"Ins",Key.Delete=>"Del",Key.NumpadPlus=>"N+",Key.NumpadMinus=>"N-",
                Key.NumpadMultiply=>"N*",Key.NumpadDivide=>"N/",Key.NumpadPeriod=>"N.",Key.NumpadEquals=>"N=",
                _=>k.ToString()
            };
        }
    }
}
