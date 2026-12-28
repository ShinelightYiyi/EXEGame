using UnityEngine;
using Neon.MotionLab;
using static UnityEngine.Mathf;
using static Neon.Ink;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    public sealed partial class PulseUI
    {
        void Trio(int index,float x,float y,float w,float h,out bool active)
        {
            active=Hit(x,y,w,h,out float heatValue);
            if(active&&last!=index)hover[index]=field.PlayCue(MotionIds.Hover);
            var appear=motion.Sample(deal,index);
            var focus=motion.Sample(hover[index]);
            var take=chosen==index?motion.Sample(confirm):MotionFrame.Rest;
            float a=appear.Alpha;
            Vector2 center=new(x+w*.5f,y+h*.5f);
            var pose=new DealPose(center,w,h,appear,active?focus.Scale:1,active?focus.Y:heatValue*-10,Reduced);
            float s=pose.Scale;
            Vector2 move=pose.Move;
            if(chosen==index)
            {
                s*=take.Scale;
                // The detailed face stays in place. Only its emblem flies.
                a*=take.Alpha*(1-SmoothStep(0,1,take.Progress*3.6f));
            }
            else if(chosen>=0)a*=1-SmoothStep(0,1,motion.Sample(confirm).Progress*4);
            if(!Reduced&&appear.Trail>0&&chosen<0)
            {
                var edge=center+move+new Vector2(-w*.5f*s+3,0);
                float tail=Clamp01(appear.Trail);
                p.Line(edge+Vector2.up*h*.37f*s,edge-Vector2.up*h*.46f*s,5,Alpha(Ice,tail*a));
                p.Diamond(edge-Vector2.up*h*.46f*s,4+6*tail,Alpha(Snow,tail*a));
            }
            p.Group(center,move,s,a);
            PanelCut(x+5,y+9,w,h,Alpha(Void,.77f),22);
            PanelCut(x,y,w,h,active?Rgb(0x24354b):Deep,22);
            p.Rect(x,y,w-22,4,active?Snow:Rule);
            p.Rect(x,y,4,h,active?Blue:Deck);
            p.Line(new(x+w-22,y+1),new(x+w-1,y+22),3,active?Snow:Rule);
            Label("0"+(index+1),x+28,y+36,17,active?Snow:Dust,L,true);
            if(active)p.Diamond(new(x+w-32,y+h-30),7,Ice);
        }
        void Copy(string value,float x,float y,int count,int size=18)
        {
            if(string.IsNullOrWhiteSpace(value))return;
            int start=0;
            for(int i=0;i<3&&start<value.Length;i++)
                Label(CardText.Line(value,ref start,count,i==2),x,y+i*(size+8),size,Fog);
        }
        void ContinueRun()
        {
            bool replace=d.Page==Panel.ReplaceRun;
            var save=d.Saved;
            Header(replace?"确认新远征":"断层远征","单人    /    远征进度","自动保存到本机");
            PanelCut(200,216,1200,382,Deep,25);
            p.Rect(200,216,1175,4,replace?Crimson:Ice);
            if(save!=null)
            {
                string node=save.node switch{Node.Spoils=>"领取奖励",Node.Route=>"选择路线",Node.Shop=>"改装车间",_=>"战斗准备"};
                Label("0"+(save.sector+1)+"    /    04        "+node,254,277,21,Ice,L,true);
                Label(Journey.Name(save.sector),251,349,45,Snow,L,true);
                Label("生命   "+save.life+" / "+d.Book.feel.health+"      终式   "+save.fuel+" / "+d.Book.rules.ultMax+
                    "      信用点   "+save.money,254,418,21,Fog);
                Label("种子   "+save.seed,1342,277,18,Dust,R,true);
                for(int i=0;i<save.deck.Length;i++)
                {
                    var s=d.Book.Find(save.deck[i]);
                    float x=275+i*118;
                    Emblem(s,x+33,516,82);
                    p.Rect(x,564,66,2,Of(s.Category));
                }
            }
            else Label("旧进度不可用",800,394,35,Rose,C,true);
            string tip=replace?"确认后将覆盖本机的上一条进度。":save!=null?
                "远征在战间自动保存。战斗中离开，回来后从本场开头继续。":"可以先返回主菜单检查战斗库。开始新远征会覆盖原进度。";
            Label(d.SlotIssue!=""?d.SlotIssue+"    /    "+tip:tip,800,649,20,Fog,C);
            if(replace)
            {
                Button("保留原进度",448,711,334,67,"ESC",true);
                Button("覆盖并出发",816,711,334,67);
            }
            else
            {
                Button("继续远征",259,711,399,67,"ENTER",save!=null,save==null);
                Button("开始新远征",683,711,360,67);
                Button("返回",1068,711,273,67,"ESC");
            }
            Footer();
        }
        void Presets()
        {
            Header("选择起手构筑","01    /    远征准备","4 场战斗     ·     3 次选牌     ·     1 次改装");
            var sets=d.Book.openings??new OpeningSets();
            for(int i=0;i<3;i++)
            {
                float x=90+i*481;
                Trio(i,x,212,455,493,out bool active);
                Label(i==0?"推荐起手":i==1?"主动压制":"空间控制",x+421,249,16,Ice,R,true);
                var list=sets.Adventure(d.Book,i);
                var first=list.Count>0?d.Book.Find(list[0]):null;
                var second=list.Count>1?d.Book.Find(list[1]):null;
                Emblem(second??first,x+227,377,190);
                Label(DuelTrim(sets.names[i],16),x+36,506,37,Snow,L,true);
                Copy(sets.tips[i],x+36,556,19);
                string line=DuelTrim(first?.title??"?",11)+"  /  "+DuelTrim(second?.title??"?",11);
                Label(line,x+36,636,18,Snow,L,true);
                Label(active?"选用构筑    →":list.Count+" 张起始牌",x+36,672,17,active?Ice:Dust,L,true);
                p.EndGroup();
            }
            Button("返回主菜单",92,744,238);
            string seed=d.SeedInput.Length==0?"随机":d.SeedInput;
            if(d.Edit>=0&&(Reduced||Sin(Time*5)>0))seed+="|";
            Button(d.Edit>=0?"输入种子":"远征种子",958,744,367,54,seed,d.Edit>=0);
            Button("随机",1341,744,164);
            Footer(d.Edit>=0?"输入数字     DEL 清空     ENTER 完成":"同种子与同样的选择可复现牌序     /     ENTER 确认     ESC 返回");
        }
        void Brief()
        {
            var j=d.Trip;
            Header(j.Zone,"0"+(j.Sector+1)+"    /    04",j.Life+" 生命    ·    "+j.Fuel+" 终式蓄能    ·    "+j.Money+" 信用点");
            PanelCut(81,192,818,510,Deep);
            Label("敌方情报",120,236,21,Fog,L,true);
            var spec=d.Book.enemies[j.Sector];
            Label(spec.title,120,307,43,Snow,L,true);
            Label(j.Danger?"危险路线":"常规路线",855,237,18,j.Danger?Rose:Dust,R,true);
            var boss=poster.B;boss.Stage=j.Sector;boss.Enemy=spec;
            portrait.Draw(poster,boss,new(681,527),true,Time,j.Sector==3?2.3f:3.1f,Reduced);
            Skill[] skills={spec.normal,spec.special,spec.ultimate};
            for(int i=0;i<skills.Length;i++)
            {
                var s=skills[i];
                if(s==null||s.beats.Count==0||i==2&&spec.eliteOnly&&!j.Danger)continue;
                float y=393+i*57;
                var beat=s.beats[0];
                Playfield.Stamp(p,new(136,y),beat.kind,13,Of(beat.kind));
                Label(s.title,170,y,21,Snow,L,true);
                Label(i==2?"先挡后移":Type(beat.kind),304,y,17,Of(beat.kind));
            }
            RuleLine(120,567,738);
            Label("起手白圈     /     "+spec.normal.beats[0].power+" 伤     ·     "+(spec.normal.beats[0].tick*1000/120)+" ms",120,601,20,Fog);
            Label(j.Sector switch{0=>"观察白圈闭合，按下 "+d.Keys.Guard+" 完美格挡获得 1 点。",1=>j.Danger?"浮游哨会在另一行支援。":"两次普攻后接红色重炮。",2=>"白刃纵切锁定列，横移一步离开。",_=>"留意终式蓄势，红色横扫后立刻横移。"},120,652,19,Dust);
            Label("本场起手",952,218,24,Snow,L,true);
            Label(j.OpeningPoints+" 技能点",1511,218,19,Ice,R,true);
            for(int i=0;i<2;i++)
            {
                float y=259+i*147;
                var card=j.Opening(i);
                PanelCut(951,y,561,128,Deck);
                Emblem(card,1026,y+65,97);
                Label(d.Keys.Skill(i)+"     "+card.title,1109,y+41,24,Snow,L,true);
                Label(card.cost+" 点    /    "+Type(card.Category),1109,y+88,18,Of(card.Category));
            }
            Label("持有模块",953,597,20,Fog,L,true);
            string names="";
            foreach(var c in new[]{Charm.Echo,Charm.Adapter,Charm.Skyway})
                if((j.EquippedCharms&(int)c)!=0)names+=Journey.Label(c)+"     ";
            Label(names==""?"无":names,953,645,20,Ice,L,true);
            if(j.Contract!=JourneyContract.None)
            {
                Label("委托    "+JobName(j.Contract),1512,597,19,Ice,R,true);
                Label(JobGoal(j.Contract),953,688,17,Snow);
            }
            Button("开始战斗",1137,742,375,58,"ENTER",true);
            Button("对调起手",940,742,181,58);
            Button("查看牌组",81,742,199,58);
            Footer("种子    "+j.Seed+"     /     进入战斗前可按 TAB 查看完整牌组");
        }
        void Routes()
        {
            var j=d.Trip;
            Header("选择路线","0"+(j.Sector+2)+"    /    04",Journey.Name(j.Sector+1)+"    ·    "+j.Life+" 生命");
            if(j.OfferedContract!=JourneyContract.None){RouteOptions(j);return;}
            for(int i=0;i<2;i++)
            {
                float x=90+i*727;
                Trio(i,x,211,687,500,out bool hot);
                Color c=i==0?Ice:Crimson;
                Label(i==0?"常规线":"危险线",x+55,330,39,Snow,L,true);
                Label(i==0?j.Max==j.Life?"生命已满":"恢复 "+Min(j.Max-j.Life,j.Settings.normalHeal)+" 生命":"立即装配  ·  "+Journey.Label(j.Prize),x+55,417,26,c,L,true);
                Label(i==0?"维持常规敌阵，补充生命后进入下一战。":Journey.Detail(j.Prize),x+55,470,20,Fog);
                RuleLine(x+55,528,567);
                Label(i==0?"敌人     "+d.Book.enemies[j.Sector+1].title:j.Sector switch
                    {0=>"额外敌人     浮游哨",1=>"刃螳强化     生命 +"+j.Settings.eliteHealth+(d.Book.enemies[2].ultEvery>0?"，解锁大招":""),_=>"首领强化     生命 +"+j.Settings.bossHealth},x+55,573,20,Snow,L,true);
                Label("战后信用点    +"+(i==0?j.Settings.normalRevenue:j.Settings.dangerRevenue),x+55,650,19,c);
                p.EndGroup();
            }
            Footer("危险线模块将保留至本次远征结束     /     ENTER 前往");
        }
        void Rewards()
        {
            var j=d.Trip;
            var mix=j.Composition;
            var rules=j.Book.rules;
            bool full=mix.Count>=9;
            int n=j.Offers.Count;
            float start=91+(3-n)*241;
            Header("战后选牌","区域肃清    /    +"+j.Revenue+" 信用点",
                "生命   "+j.Life+" / "+j.Max+"       终式   "+j.Fuel+" / "+rules.ultMax);
            if(chosen<0)
            {
                Label("牌组   "+mix.Count+" / 9 张      红弧   "+mix.Red+"      白刃   "+mix.White+
                    "      起手能付   "+mix.Affordable+" 张",91,179,18,Fog,L,true);
                Label("开场有 "+rules.startPoints+" 点     ·     普攻命中和完美格挡可攒点",1506,179,17,Dust,R);
            }
            if(n==0)Label("已收集全部技能，可跳过领取修复。",800,462,26,Snow,C,true);
            for(int i=0;i<n;i++)RewardCard(j,i,start+i*482,mix,full);
            if(chosen>=0)
            {
                if(chosen<n)CollectCard(j.Book.Find(j.Offers[chosen]),new(start+chosen*482+226,306));
                return;
            }
            if(j.Node!=Node.Spoils)return;

            // Keep the established add, skip and browse indices. The optional
            // swap row comes last for keyboard and controller navigation.
            int skip=j.RewardHealing(true),take=j.RewardHealing(false);
            Button(skip>0?"跳过  ·  恢复 "+skip+" 生命":"跳过选牌",91,741,328,57);
            Button("查看牌组",1230,741,276,57,"TAB");
            if(n>0)
            {
                Label("拿牌后   "+(j.Life+take)+" 生命       /       跳过后   "+(j.Life+skip)+" 生命",
                    814,769,20,skip>take?Snow:Ice,C,true);
                if(full)Label("牌组已满，选择新牌后再指定要换出的旧牌。",800,685,19,Ice,C,true);
                else for(int i=0;i<n;i++)
                    Button("替换旧牌",start+i*482,656,451,56,"保持 "+mix.Count+" 张      ["+(n+3+i)+"]");
            }
            Footer("菱形为示例站位     /     多段牌选中后分段展示     /     换牌时按 ESC 返回");
        }
        void Shop()
        {
            var j=d.Trip;
            Header("改装车间","02    /    中途补给",j.Money+" 信用点    ·    "+j.Life+" / "+j.Max+" 生命");
            string[] titles={"修复机体","强化技能","精简牌组"};
            string[] ids={"guard","arc","wisp"};
            string[] lines={"","伤害段 +2，护盾或增幅 +3，封格延长 0.5 秒。每张牌强化一次。","移除一张牌，加快循环。至少保留 5 张牌和一张低费起手牌。"};
            int[] price={j.Settings.repairCost,j.Settings.upgradeCost,j.Settings.removeCost};
            for(int i=0;i<3;i++)
            {
                float x=91+i*482;
                bool active=Hit(x,213,451,465,out _);
                PanelCut(x,213,451,465,active?Deck:Deep);
                p.Rect(x,213,439,4,active?Ice:Rule);
                Emblem(d.Book.Find(ids[i]),x+225,342,161);
                Label(titles[i],x+33,473,29,Snow,L,true);
                if(i==0)
                {
                    var safe=new RoutePreview(j,false);
                    var danger=new RoutePreview(j,true);
                    Label("入场生命      /      不修  →  修复",x+33,517,17,Dust,L,true);
                    RepairLine("常规与委托",safe,x,553);
                    RepairLine("危险",danger,x,585);
                }
                else Copy(lines[i],x+33,524,19);
                Label(price[i]+"  信用点",x+33,638,20,price[i]<=j.Money?Ice:Rose,L,true);
            }
            var safeRoute=new RoutePreview(j,false);
            int actual=Min(j.Max-j.Life,j.Settings.repairHp);
            string tip=actual==0?"生命已满，无法再修复。":
                "现在修复 +"+actual+"    /    常规与委托额外恢复 "+j.Settings.normalHeal+
                (safeRoute.Gain==0?"，这两条路线无需付费就能满血。":"，危险路线没有免费治疗。");
            Label(tip,94,766,19,safeRoute.Gain==0?Ice:Fog,L,true);
            Button("离开车间",1142,737,362,62,"继续",true);Footer();
        }
        void RepairLine(string name,RoutePreview route,float x,float y)
        {
            Label(name,x+33,y,18,Fog);
            Label(route.WithoutRepair+"  →  "+route.WithRepair,x+304,y,18,Snow,R,true);
            Label(route.Gain>0?"+"+route.Gain:"持平",x+412,y,18,route.Gain>0?Ice:Dust,R,true);
        }
    }
}
