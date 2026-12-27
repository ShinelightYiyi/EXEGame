using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace Neon.Pulse
{
    public sealed partial class PulseGame
    {
        Keyboard tracked;
        bool guardA,guardB;
        // Preserve a full press/release pair arriving between render frames.
        // Always discard the latch at frame end, even when guarding is illegal.
        void GuardEdge(InputEventPtr input,InputDevice device)
        {
            if(device is not Keyboard k||d.Page!=Panel.Field||lostFocus||
                !input.IsA<StateEvent>()&&!input.IsA<DeltaStateEvent>())return;
            if(k.fKey.ReadValueFromEvent(input,out float a)&&a>.5f&&k.fKey.ReadValue()<.5f)guardA=true;
            if(k.numpad3Key.ReadValueFromEvent(input,out float b)&&b>.5f&&k.numpad3Key.ReadValue()<.5f)guardB=true;
        }
        void TrackText()
        {
            var k=Keyboard.current;
            if(k==tracked)return;
            if(tracked!=null)tracked.onTextInput-=Type;
            tracked=k;
            if(k!=null)k.onTextInput+=Type;
        }
        void Type(char ch)
        {
            if(lostFocus||d.Edit<0||Automated)return;
            if(d.Page==Panel.Presets)
            {
                if(ch>='0'&&ch<='9'&&d.SeedInput.Length<10)d.SeedInput+=ch;
                return;
            }
            if(d.Page!=Panel.Connect)return;
            if(ch>='0'&&ch<='9'||d.Edit==0&&ch=='.')
            {
                if(d.Edit==0&&d.Address.Length<15)d.Address+=ch;
                if(d.Edit==1&&d.RoomCode.Length<6)d.RoomCode+=ch;
            }
        }
        static bool Down(ButtonControl b)=>b!=null&&b.wasPressedThisFrame;
        static bool Held(ButtonControl b)=>b!=null&&(b.isPressed||b.wasPressedThisFrame);
        sealed class Controls
        {
            float repeat;
            int oldX,oldY;
            public void Reset(){repeat=0;oldX=oldY=0;}
            public Order Poll(float dt,Keyboard k,Gamepad pad,Mouse mouse,ScreenData state,bool two,
                int cell,bool opponent)
            {
                bool shared=state.Mode==Mode.Local;
                var dpad=pad?.dpad;
                var stick=pad==null?Vector2.zero:pad.leftStick.ReadValue();
                bool left=Held(dpad?.left)||stick.x<-.45f;
                bool right=Held(dpad?.right)||stick.x>.45f;
                bool up=Held(dpad?.up)||stick.y>.45f;
                bool down=Held(dpad?.down)||stick.y<-.45f;
                if(k!=null)
                {
                    if(!two){left|=Held(k.aKey);right|=Held(k.dKey);up|=Held(k.wKey);down|=Held(k.sKey);}
                    if(two||!shared)
                    {left|=Held(k.leftArrowKey);right|=Held(k.rightArrowKey);up|=Held(k.upArrowKey);down|=Held(k.downArrowKey);}
                }
                int x=(right?1:0)-(left?1:0),y=(down?1:0)-(up?1:0);
                if(x!=0&&y!=0)
                {
                    if(oldX==x)y=0;else x=0;
                }
                if(two)x=-x;
                bool middle=Down(mouse?.middleButton);
                bool block=Down(pad?.leftShoulder)||Down(two?k?.numpad3Key:k?.fKey)||middle;
                bool dash=Down(pad?.buttonSouth)||(two?Down(k?.numpad0Key):Down(k?.spaceKey)||Down(k?.leftShiftKey));
                bool ult=Down(pad?.rightTrigger)||Down(two?k?.numpad6Key:k?.qKey);
                bool swap=Held(pad?.leftTrigger)||Held(two?k?.numpad7Key:k?.rKey)||!two&&state.Swap;
                bool first=Down(pad?.buttonWest)||Down(two?k?.numpad4Key:k?.uKey);
                bool second=Down(pad?.buttonNorth)||Down(two?k?.numpad5Key:k?.iKey);
                bool blade=Down(pad?.buttonEast)||Down(two?k?.numpad1Key:k?.jKey);
                bool shot=Held(pad?.rightShoulder)||Held(two?k?.numpad2Key:k?.kKey);
                bool clicked=false;
                if(mouse!=null)
                {
                    bool primary=Down(mouse.leftButton),alt=Down(mouse.rightButton);
                    if(alt&&state.Swap){state.Swap=false;return default;}
                    if(opponent&&cell>=0)
                    {
                        blade|=primary;shot|=Held(mouse.rightButton);
                    }
                    else if(cell>=0&&(primary||alt))
                    {
                        int from=state.Player.Cell;
                        int dx=Board.X(cell)-Board.X(from),dy=Board.Y(cell)-Board.Y(from);
                        if(Math.Abs(dx)>Math.Abs(dy))dy=0;else dx=0;
                        x=Math.Sign(dx);y=Math.Sign(dy);dash|=alt;clicked=true;
                    }
                }
                repeat-=dt*Fight.Hz;
                bool step=(x!=0||y!=0)&&(clicked||x!=oldX||y!=oldY||
                    repeat<=0&&!ult&&!first&&!second&&!blade);
                oldX=x;oldY=y;
                if(block)return new Order(Act.Guard);
                if(dash||step)
                {
                    repeat=state.Book.rules.repeatTicks;
                    return new Order(dash?Act.Dash:Act.Step,x,y);
                }
                if(ult)return new Order(Act.Finish);
                if(first||second)
                {
                    if(!two)state.Swap=false;
                    return new Order(first?swap?Act.SwapLeft:Act.Left:swap?Act.SwapRight:Act.Right);
                }
                if(blade)return new Order(Act.Blade);
                if(shot)return new Order(Act.Shot);
                return default;
            }
        }
        void ProcessInput(float dt,Mouse mouse)
        {
            var k=Keyboard.current;var pad=Gamepad.current;
            if(Down(k?.mKey))Mute();
            bool escape=Down(k?.escapeKey)||Down(pad?.startButton);
            bool confirm=Down(k?.enterKey)||Down(k?.numpadEnterKey);
            if(d.Page==Panel.Presets&&d.Edit>=0)
            {
                if(Down(k?.backspaceKey)&&d.SeedInput.Length>0)d.SeedInput=d.SeedInput.Substring(0,d.SeedInput.Length-1);
                if(Down(k?.deleteKey)||Held(k?.ctrlKey)&&Down(k?.aKey))d.SeedInput="";
                if(confirm||escape||Down(pad?.buttonEast)||Down(pad?.buttonSouth))
                {
                    d.Edit=-1;d.Cursor=0;
                }
                return;
            }
            if(d.Page==Panel.Connect&&d.Edit>=0)
            {
                ref string value=ref(d.Edit==0?ref d.Address:ref d.RoomCode);
                if(Down(k?.backspaceKey)&&value.Length>0)value=value.Substring(0,value.Length-1);
                if(Down(k?.deleteKey)||Held(k?.ctrlKey)&&Down(k?.aKey))value="";
                if(Down(k?.tabKey))d.Edit=1-d.Edit;
                if(confirm||escape)d.Edit=-1;
                return;
            }
            if(escape){Back();return;}
            if(d.Reviewing)
            {
                if(confirm||Down(pad?.buttonEast))EndReplay();
                else if(Down(k?.spaceKey)||Down(pad?.buttonSouth))d.FreezeReplay=!d.FreezeReplay;
                else if(Down(k?.leftArrowKey)||Down(pad?.dpad.left))SeekReplay(d.Fight.Tick-Fight.Hz);
                else if(Down(k?.rightArrowKey)||Down(pad?.dpad.right))SeekReplay(d.Fight.Tick+Fight.Hz);
                else if(Down(k?.tabKey)||Down(pad?.buttonNorth))
                    d.ReplayRate=d.ReplayRate<1?1:d.ReplayRate<1.5f?1.5f:.5f;
                return;
            }
            if(Down(k?.tabKey))
            {
                if(d.Page==Panel.Library){Back();return;}
                if(d.Page==Panel.Field&&d.Mode==Mode.Training||
                   d.Trip!=null&&(d.Page==Panel.Loot||d.Page==Panel.Briefing||d.Page==Panel.Field&&d.Mode==Mode.Journey))
                {OpenLibrary(Shelf.Browse);return;}
            }
            if(d.Page==Panel.Field)
            {
                d.Inspect=d.PlayingDuel&&(Held(k?.tabKey)||Held(pad?.selectButton));
                if(d.Mode==Mode.Training||d.Mode==Mode.Drill)
                {
                    if(Down(k?.tKey)){Restart();return;}
                    if(d.Mode==Mode.Training)
                    {
                        for(int i=0;i<4;i++)if(Down(k?[(Key)((int)Key.Digit1+i)]))
                            {Dummy(i);return;}
                    }
                    if(d.Mode==Mode.Drill&&confirm){NextLesson();return;}
                }
                if(d.Countdown>0||motion.IsPlaying(field.Ready))return;
                hover=d.Mouse?field.Pick(ink.Pointer,out other):-1;
                d.HeldCard=!d.Inspect&&d.Mode!=Mode.Local&&d.Mouse&&ink.Pointer.y>=705&&ink.Pointer.y<=824?
                    ink.Pointer.x>=362&&ink.Pointer.x<=667?0:ink.Pointer.x>=682&&ink.Pointer.x<=987?1:-1:-1;
                Gamepad p1=pad,p2=null;
                if(d.Mode==Mode.Local)
                {
                    var all=Gamepad.all;
                    p1=all.Count>1?all[0]:null;p2=all.Count>0?all[all.Count-1]:null;
                }
                float speed=d.PlayingDuel?1:d.Book.feel.pace*(d.Slow?.75f:1);
                Queue(ref first,guardA?new Order(Act.Guard):primary.Poll(dt*speed,k,p1,mouse,d,false,hover,other));
                if(d.Mode==Mode.Local)Queue(ref second,guardB?new Order(Act.Guard):secondary.Poll(dt,k,p2,null,d,true,-1,false));
                return;
            }
            if(Down(pad?.buttonEast)){Back();return;}
            int count=ui.Count;
            if(count==0)return;
            bool up=Down(k?.wKey)||Down(k?.upArrowKey)||Down(pad?.dpad.up);
            bool down=Down(k?.sKey)||Down(k?.downArrowKey)||Down(pad?.dpad.down);
            bool right=Down(k?.dKey)||Down(k?.rightArrowKey)||Down(pad?.dpad.right);
            bool left=Down(k?.aKey)||Down(k?.leftArrowKey)||Down(pad?.dpad.left);
            if(d.CatalogOpen&&d.Catalog.Pages>1)
            {
                float wheel=mouse?.scroll.ReadValue().y??0;
                if(Down(k?.pageUpKey)||Down(pad?.leftShoulder)||wheel>0){TurnPage(-1);return;}
                if(Down(k?.pageDownKey)||Down(pad?.rightShoulder)||wheel<0){TurnPage(1);return;}
            }
            int step=d.Page==Panel.Library?3:d.Page==Panel.Loadout?6:1;
            if(left||right||up||down)
            {
                d.Mouse=false;
                int dir=left?-1:right?1:up?-step:step;
                d.Cursor=((d.Cursor+dir)%count+count)%count;
            }
            if(confirm||Down(k?.spaceKey)||Down(pad?.buttonSouth))
            {
                d.Mouse=false;Activate(Mathf.Clamp(d.Cursor,0,count-1));return;
            }
            if(k!=null)for(int i=0;i<Math.Min(9,count);i++)
                if(Down(k[(Key)((int)Key.Digit1+i)])){Activate(i);return;}
        }
        static void Queue(ref Order current,Order incoming)
        {
            if(incoming.Key==Act.Idle)return;
            if(current.Key==Act.Idle||current.Key==Act.Shot||incoming.Key==Act.Guard)current=incoming;
        }
    }
}
