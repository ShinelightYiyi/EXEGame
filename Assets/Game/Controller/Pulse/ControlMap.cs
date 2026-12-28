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
        int tapA,tapB,padA,padB;
        GamepadButton? padCapture;
        Key captured;
        // Preserve a full press/release pair arriving between render frames.
        // Always discard the latch at frame end, even when guarding is illegal.
        void CaptureEdge(InputEventPtr input,InputDevice device)
        {
            if(lostFocus||!input.IsA<StateEvent>()&&!input.IsA<DeltaStateEvent>())return;
            if(device is Gamepad pad)
            {
                bool Edge(GamepadButton button)
                {
                    var key=pad[button];
                    return key.ReadValueFromEvent(input,out float v)&&v>=key.pressPointOrDefault&&!key.isPressed;
                }
                if(d.Page==Panel.Bindings&&d.Buttons.Listen>=0&&d.Buttons.EditingPad&&!padCapture.HasValue)
                {
                    foreach(var btn in BattleBindings.Assignable)
                        if(Edge(btn)){padCapture=btn;break;}
                }
                if(d.Page!=Panel.Field)return;
                var all=Gamepad.all;
                int seat=0;
                if(d.Mode==Mode.Local)
                {
                    if(all.Count>0&&all[all.Count-1]==pad)seat=1;
                    else if(all.Count==0||all[0]!=pad)return;
                }
                int mask=0;
                for(int i=4;i<12;i++)
                    if(Edge(controls.PadAt(seat,(Command)i)))mask|=1<<i;
                if(seat==0)padA|=mask;else padB|=mask;
                return;
            }
            if(device is not Keyboard k)return;
            if(d.Page==Panel.Bindings&&d.Buttons.Listen>=0&&!d.Buttons.EditingPad&&captured==Key.None)
            {
                foreach(var key in k.allKeys)
                    if(key.ReadValueFromEvent(input,out float value)&&value>.5f&&key.ReadValue()<.5f)
                    {captured=key.keyCode;break;}
            }
            if(d.Page!=Panel.Field)return;
            int EdgeMask(int seat)
            {
                int mask=0;
                for(int i=0;i<12;i++)
                {
                    var key=k[controls.KeyAt(seat,(Command)i)];
                    if(key.ReadValueFromEvent(input,out float v)&&v>.5f&&key.ReadValue()<.5f)mask|=1<<i;
                }
                return mask;
            }
            tapA|=EdgeMask(0);
            if(d.Mode==Mode.Local)tapB|=EdgeMask(1);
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
                if(d.Edit==2&&d.PortText.Length<5)d.PortText+=ch;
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
                int cell,bool opponent,BattleBindings bindings,int pressed,int padPressed)
            {
                int seat=two?1:0;
                var hints=state.Buttons;
                bool padHints=two?hints.Pad2:hints.Pad1;
                bool shared=state.Mode==Mode.Local;
                bool Press(Command cmd,bool held=false)
                {
                    var key=k?[bindings.KeyAt(seat,cmd)];
                    var button=pad?[bindings.PadAt(seat,cmd)];
                    bool tapped=(pressed&(1<<(int)cmd))!=0;
                    if(tapped)padHints=false;
                    bool gamepadTap=(padPressed&(1<<(int)cmd))!=0;
                    if(gamepadTap)padHints=true;
                    return tapped||gamepadTap||held&&(key?.isPressed==true||button?.isPressed==true);
                }
                var dpad=pad?.dpad;
                var stick=pad==null?Vector2.zero:pad.leftStick.ReadValue();
                bool left=Held(dpad?.left)||stick.x<-.45f;
                bool right=Held(dpad?.right)||stick.x>.45f;
                bool up=Held(dpad?.up)||stick.y>.45f;
                bool down=Held(dpad?.down)||stick.y<-.45f;
                if(pad==null)padHints=false;
                else if(left||right||up||down)padHints=true;
                if(k!=null)
                {
                    bool Move(Command cmd,Key alias)
                    {
                        var key=k[bindings.KeyAt(seat,cmd)];
                        bool extra=!shared&&bindings.Free(alias,1)&&Held(k[alias]);
                        bool tapped=(pressed&(1<<(int)cmd))!=0;
                        if(tapped||extra)padHints=false;
                        return key.isPressed||tapped||extra;
                    }
                    left|=Move(Command.Left,Key.LeftArrow);right|=Move(Command.Right,Key.RightArrow);
                    up|=Move(Command.Up,Key.UpArrow);down|=Move(Command.Down,Key.DownArrow);
                }
                int x=(right?1:0)-(left?1:0),y=(down?1:0)-(up?1:0);
                if(x!=0&&y!=0)
                {
                    if(oldX==x)y=0;else x=0;
                }
                if(two)x=-x;
                bool middle=Down(mouse?.middleButton);
                bool block=Press(Command.Guard)||middle;
                bool dash=Press(Command.Dash)||!two&&Down(k?.leftShiftKey)&&bindings.Free(Key.LeftShift,shared?2:1);
                bool ult=Press(Command.Ultimate);
                ref bool armed=ref(two?ref state.Swap2:ref state.Swap);
                bool toggle=bindings.Toggle(seat);
                bool modifier=Press(Command.Swap,!toggle);
                if(toggle&&modifier&&state.Mode!=Mode.Offence)armed=!armed;
                bool swap=armed||!toggle&&modifier;
                bool first=Press(Command.First),second=Press(Command.Second);
                bool blade=Press(Command.Blade),shot=Press(Command.Shot,true);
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
                if(two)hints.Pad2=padHints;
                else hints.Pad1=padHints&&!middle&&!clicked;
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
                    armed=false;
                    return new Order(first?swap?Act.SwapLeft:Act.Left:swap?Act.SwapRight:Act.Right);
                }
                if(blade)return new Order(Act.Blade);
                if(shot)return new Order(Act.Shot);
                return default;
            }
        }
        Vector2Int previousNav;
        float navRepeat;
        Vector2Int Stick(Gamepad pad,float dt)
        {
            Vector2 v=pad?.leftStick.ReadValue()??Vector2.zero;
            if(v.sqrMagnitude<.12f){previousNav=Vector2Int.zero;return Vector2Int.zero;}
            if(v.sqrMagnitude<.36f)return Vector2Int.zero;
            Vector2Int dir=Mathf.Abs(v.x)>Mathf.Abs(v.y)?(v.x>0?Vector2Int.right:Vector2Int.left):
                (v.y>0?Vector2Int.up:Vector2Int.down);
            if(dir!=previousNav){previousNav=dir;navRepeat=.37f;return dir;}
            navRepeat-=dt;
            if(navRepeat>0)return Vector2Int.zero;
            navRepeat=.14f;return dir;
        }
        void ProcessInput(float dt,Mouse mouse)
        {
            var k=Keyboard.current;var pad=Gamepad.current;
            if(d.Page==Panel.Bindings&&d.Buttons.Listen>=0){RecordBinding(k,pad);return;}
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
            if(d.Page==Panel.Connect&&Held(k?.ctrlKey)&&Down(k?.vKey)){PasteInvitation();return;}
            if(d.Page==Panel.Connect&&d.Edit>=0)
            {
                ref string value=ref EditField();
                if(Down(k?.backspaceKey)&&value.Length>0)value=value.Substring(0,value.Length-1);
                if(Down(k?.deleteKey)||Held(k?.ctrlKey)&&Down(k?.aKey))value="";
                if(Down(k?.tabKey))d.Edit=d.Edit==0?2:d.Edit==2?1:0;
                if(confirm||escape)d.Edit=-1;
                return;
            }
            if(escape){Back();return;}
            if(d.Reviewing)
            {
                if(d.Mouse&&Down(mouse?.leftButton)&&ink.Pointer.x>=54&&ink.Pointer.x<=1546&&
                    ink.Pointer.y>=827&&ink.Pointer.y<=859){ReplayClick(ink.Pointer.x);return;}
                if(d.CanPractise&&(Down(k?.gKey)||Down(pad?.buttonWest)))BeginRehearsal();
                else if(confirm||Down(pad?.buttonEast))EndReplay();
                else if(Down(k?.pageUpKey)||Down(pad?.leftShoulder))MoveMoment(false);
                else if(Down(k?.pageDownKey)||Down(pad?.rightShoulder))MoveMoment(true);
                else if(Down(k?.homeKey)){FocusReplay(0);}
                else if(Down(k?.endKey)){FocusReplay(d.ReplayEnd);}
                else if(Down(k?.spaceKey)||Down(pad?.buttonSouth))d.FreezeReplay=!d.FreezeReplay;
                else if(Down(k?.leftArrowKey)||Down(pad?.dpad.left))SeekReplay(d.Fight.Tick-Fight.Hz);
                else if(Down(k?.rightArrowKey)||Down(pad?.dpad.right))SeekReplay(d.Fight.Tick+Fight.Hz);
                else if(Down(k?.tabKey)||Down(pad?.buttonNorth))
                    d.ReplayRate=d.ReplayRate<1?1:d.ReplayRate<1.5f?1.5f:.5f;
                return;
            }
            if(d.Page==Panel.Result&&d.Mode==Mode.Network&&(Down(k?.tabKey)||Down(pad?.buttonNorth)))
            {Activate(5);return;}
            if(d.Rehearsing)
            {
                if(Down(k?.tKey)||Down(pad?.selectButton)){RestartRehearsal();return;}
                if(d.Fight.Ended){if(confirm||Down(pad?.buttonEast))ReturnToReplay();return;}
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
                if(d.Mode is Mode.Training or Mode.Drill or Mode.Reading or Mode.Offence)
                {
                    if(Down(k?.tKey)||d.Mode==Mode.Offence&&Down(pad?.selectButton)){Restart();return;}
                    if(d.Mode==Mode.Offence&&confirm){NextOffence();return;}
                    if(d.Mode==Mode.Training)
                    {
                        if(confirm)SetTrainingPause(!d.FrameHold);
                        else if(d.StepKey&&Down(k?[Key.Period]))RequestTrainingStep();
                        if(d.FrameHold&&d.ClearKey&&Down(k?.backspaceKey)){ClearTrainingOrder();return;}
                        for(int i=0;i<4;i++)if(Down(k?[(Key)((int)Key.Digit1+i)]))
                            {Dummy(i);return;}
                    }
                    if(d.Mode==Mode.Drill&&confirm){NextLesson();return;}
                }
                if(d.Countdown>0||motion.IsPlaying(field.Ready))return;
                hover=d.Mouse?field.Pick(ink.Pointer,out other):-1;
                d.HeldCard=d.Mode is not (Mode.Reading or Mode.Offence)&&!d.Inspect&&d.Mode!=Mode.Local&&d.Mouse&&ink.Pointer.y>=705&&ink.Pointer.y<=824?
                    ink.Pointer.x>=362&&ink.Pointer.x<=667?0:ink.Pointer.x>=682&&ink.Pointer.x<=987?1:-1:-1;
                Gamepad p1=pad,p2=null;
                if(d.Mode==Mode.Local)
                {
                    var all=Gamepad.all;
                    p1=all.Count>1?all[0]:null;p2=all.Count>0?all[all.Count-1]:null;
                }
                float speed=d.PlayingDuel?1:d.Book.feel.pace*(d.Slow?.75f:1);
                Queue(ref first,primary.Poll(HoldingFrame?(advanceOne?1f/Fight.Hz:0):dt*speed,k,p1,mouse,d,false,hover,other,controls,tapA,padA));
                if(d.Mode==Mode.Local)Queue(ref second,secondary.Poll(dt,k,p2,null,d,true,-1,false,controls,tapB,padB));
                return;
            }
            if(Down(pad?.buttonEast)){Back();return;}
            int count=ui.Count;
            if(count==0)return;
            bool up=Down(k?.wKey)||Down(k?.upArrowKey)||Down(pad?.dpad.up);
            bool down=Down(k?.sKey)||Down(k?.downArrowKey)||Down(pad?.dpad.down);
            bool right=Down(k?.dKey)||Down(k?.rightArrowKey)||Down(pad?.dpad.right);
            bool left=Down(k?.aKey)||Down(k?.leftArrowKey)||Down(pad?.dpad.left);
            var stick=Stick(pad,dt);
            left|=stick.x<0;right|=stick.x>0;up|=stick.y>0;down|=stick.y<0;
            if(d.CatalogOpen&&d.Catalog.Pages>1)
            {
                float wheel=mouse?.scroll.ReadValue().y??0;
                if(Down(k?.pageUpKey)||Down(pad?.leftShoulder)||wheel>0){TurnPage(-1);return;}
                if(Down(k?.pageDownKey)||Down(pad?.rightShoulder)||wheel<0){TurnPage(1);return;}
            }
            if(d.Page==Panel.Response)
            {
                float wheel=mouse?.scroll.ReadValue().y??0;
                int ix=d.Mouse&&ui.Over>=0?ui.Over:d.Cursor;
                bool less=Down(k?.pageDownKey)||Down(pad?.leftShoulder)||wheel<0;
                bool more=Down(k?.pageUpKey)||Down(pad?.rightShoulder)||wheel>0;
                if((less||more)&&(uint)ix<ImpactMix.Count)
                {SetEffect(ix,d.DraftEffects[ix]+(less?-1:1));return;}
                if(Down(k?.tabKey)||Down(pad?.selectButton)){ResponseClick(9);return;}
            }
            if(left||right||up||down)
            {
                if(d.Mouse&&ui.Over>=0)d.Cursor=ui.Over;
                d.Mouse=false;
                if(d.Page==Panel.Mixer&&d.Cursor<4&&(left||right))
                {
                    SetLevel(d.Cursor,d.Mix[d.Cursor]+(left?-.05f:.05f));return;
                }
                d.Cursor=ui.Navigation.Move(d.Cursor,left?-1:right?1:0,up?-1:down?1:0);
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
