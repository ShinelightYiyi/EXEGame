using System;
using UnityEngine;
using static Neon.Pulse.Pigment;

namespace Neon.Pulse
{
    // The controller and presenter share the same mapping, including a partial
    // last page. Card buttons come first, followed by Back, Previous and Next.
    public readonly struct CatalogPage
    {
        public const int Size=12;
        public readonly int Index,Start,Visible,Pages;
        public CatalogPage(int count,int page)
        {
            count=Math.Max(0,count);
            Pages=Math.Max(1,1+(count-1)/Size);
            Index=Math.Min(Math.Max(0,page),Pages-1);
            Start=Index*Size;Visible=Math.Min(Size,count-Start);
        }
        public int Slot(int local)=>(uint)local<(uint)Visible?Start+local:-1;
        public int Change(int by)=>(Index+(by%Pages)+Pages)%Pages;
        public int Turn(int local)=>Pages<=1?0:local==Visible+1?-1:local==Visible+2?1:0;
    }

    public static class CardText
    {
        const string Closing="，。！？：、；）】》」』”’…,.!?;:%％)]";
        const string Opening="（【《「『“‘([";
        static int Width(char c)=>c<128?(c==' '?4:7):10;

        // Keep Chinese punctuation on the preceding line, keep numeric tokens
        // together and allow single explicit line breaks from the skill editor.
        public static string Line(string text,ref int from,int cells,bool last)
        {
            if(string.IsNullOrEmpty(text)||from>=text.Length)return "";
            int limit=Math.Max(1,cells)*10;
            int begin=from,cursor=begin,width=0,pause=-1;
            while(cursor<text.Length)
            {
                char c=text[cursor];
                if(c=='\r'||c=='\n')break;
                if(width+Width(c)>limit&&cursor>begin)break;
                width+=Width(c);cursor++;
                if("。！？；，".IndexOf(c)>=0&&width>=limit*.46f)pause=cursor;
            }
            if(cursor<text.Length&&text[cursor]!='\n'&&text[cursor]!='\r')
            {
                if(pause>=0&&!last)cursor=pause;
                else
                {
                    while(cursor>begin+1 && (Closing.IndexOf(text[cursor])>=0||Opening.IndexOf(text[cursor-1])>=0))cursor--;
                    int end=cursor;
                    while(cursor>begin&&char.IsDigit(text[cursor])&&char.IsDigit(text[cursor-1]))cursor--;
                    if(cursor==begin)cursor=end;
                }
            }
            from=cursor;
            if(from<text.Length&&text[from]=='\r')from++;
            if(from<text.Length&&text[from]=='\n')from++;
            while(from<text.Length&&text[from]==' ')from++;
            if(last&&from<text.Length)
            {
                from=text.Length;
                return text.Substring(begin,Math.Max(0,cursor-begin-1)).TrimEnd()+"…";
            }
            return text.Substring(begin,cursor-begin).Trim();
        }
    }

    public sealed partial class PulseUI
    {
        void CatalogNav()
        {
            var page=d.Catalog;
            if(page.Pages<=1)return;
            Button("上页",576,61,105,54);
            Label((page.Index+1)+"    /    "+page.Pages,791,89,21,Snow,C,true);
            Button("下页",898,61,105,54);
        }
    }
}
