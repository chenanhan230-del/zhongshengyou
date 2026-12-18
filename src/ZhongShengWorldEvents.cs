using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Reflection;
using LitJson;
using UnityEngine;

namespace ZhongShengWorldEvents
{
    public static class Loader
    {
        static Engine host;
        public static void Init()
        {
            if (host != null) return;
            var go = new GameObject("ZhongShengWorldEvents");
            UnityEngine.Object.DontDestroyOnLoad(go);
            host = go.AddComponent<Engine>();
        }
    }

    // Future generators submit JSON to the same parser on the main thread.
    public interface IEventProposalSource { string Propose(string scene, string window); }

    internal sealed class Rule
    {
        internal string Id, Area, Window, Skill, Mood, Requires, Unlock, Note;
        internal int Priority, Cooldown, MinAge, MaxAge, Stars, Heart, Hostility, Modifier, Minutes;
        internal float Friendship;
        internal int[] Scenes;
        internal string[] Lines;
        internal JsonData Conditions;

        internal static void Check(JsonData d, string keys)
        {
            if (d == null || !d.IsObject) throw new FormatException("需要 JSON 对象");
            foreach (string k in d.Keys)
                if (!keys.Split(' ').Contains(k) || d[k] == null) throw new FormatException("未知字段或空值 " + k);
        }
        internal static bool Has(JsonData d, string k) { return d.Keys.Contains(k); }
        internal static string Text(JsonData d, string key, string fallback = null)
        {
            if (!Has(d,key) && fallback != null) return fallback;
            if (!Has(d,key) || !d[key].IsString) throw new FormatException(key);
            string v = ((string)d[key]).Trim();
            if (v.Length < 1 || v.Length > 48 || v.IndexOfAny(new[]{'<','>','\n','\r'}) >= 0) throw new FormatException(key);
            return v;
        }
        internal static int Int(JsonData d, string k, int min, int max, int fallback = 0)
        {
            if (!Has(d,k)) return fallback;
            if (!d[k].IsInt || (int)d[k] < min || (int)d[k] > max) throw new FormatException(k);
            return (int)d[k];
        }
        static double Number(JsonData v, double min, double max)
        {
            double n = v.IsDouble ? (double)v : v.IsInt ? (int)v : double.NaN;
            if (double.IsNaN(n) || n < min || n > max) throw new FormatException("数值超限");
            return n;
        }
        internal static string IdField(JsonData d, string key)
        {
            var id = Text(d,key,key == "id" ? null : "");
            if (id != "" && !Regex.IsMatch(id, @"^[a-zA-Z][a-zA-Z0-9_.-]{0,39}$")) throw new FormatException(key);
            return id;
        }
        internal Rule(JsonData d)
        {
            Check(d,"id priority cooldown conditions outcomes");
            Id = IdField(d,"id");
            Priority = Int(d,"priority",-100,100);
            Cooldown = Int(d,"cooldown",1,10080,120);
            var c = Conditions = d["conditions"];
            Check(c,"minAge maxAge area sceneIds window minFriendship maxFriendship minHeart maxHeart minHostility maxHostility rival crush moodlet skill stars requires");
            Area = Text(c,"area","any");
            Window = Text(c,"window","");
            if (!new[]{"any","school","neighborhood"}.Contains(Area) ||
                !new[]{"","Free","BeforeSchool","Recess","AfterSchool","RestDay"}.Contains(Window))
                throw new FormatException("area/window");
            MinAge = Int(c,"minAge",0,120);
            MaxAge = Int(c,"maxAge",MinAge,120,120);
            if (Has(c,"sceneIds"))
            {
                var ids = c["sceneIds"];
                if (!ids.IsArray || ids.Count < 1 || ids.Count > 128) throw new FormatException("sceneIds");
                Scenes = new int[ids.Count];
                for (int i=0;i<ids.Count;i++)
                    if (ids[i] != null && ids[i].IsInt && (int)ids[i] >= 0) Scenes[i]=(int)ids[i];
                    else throw new FormatException("scene ID");
            }
            foreach (var key in new[]{"rival","crush"})
                if (Has(c,key) && !c[key].IsBoolean) throw new FormatException(key);
            foreach (var axis in new[]{"Friendship","Heart","Hostility"})
            {
                double min = axis == "Friendship" ? -5 : 0, max = axis == "Friendship" ? 5 : 100;
                if (Has(c,"min"+axis)) min = Number(c["min"+axis],min,max);
                if (Has(c,"max"+axis)) Number(c["max"+axis],min,max);
            }
            Requires = IdField(c,"requires");
            Skill = Text(c,"skill","");
            Stars = Int(c,"stars",0,7,1);
            if (Skill == "" && Has(c,"stars")) throw new FormatException("没有 skill");
            Mood = Text(c,"moodlet","");
            var o = d["outcomes"];
            Check(o,"lines friendship heart hostility moodlet mood minutes unlock");
            Unlock = IdField(o,"unlock");
            Note = Text(o,"moodlet");
            Modifier = Int(o,"mood",-20,20);
            Minutes = Int(o,"minutes",1,1440,90);
            Heart = Int(o,"heart",-10,10);
            Hostility = Int(o,"hostility",-20,20);
            Friendship = Has(o,"friendship") ? (float)Number(o["friendship"],-.2,.2) : 0;
            var lines = o["lines"];
            if (lines == null || !lines.IsArray || lines.Count < 2 || lines.Count > 6) throw new FormatException("lines");
            Lines = new string[lines.Count];
            for (int i=0;i<Lines.Length;i++)
            {
                var line = lines[i];
                if (line == null || !line.IsString || string.IsNullOrEmpty(((string)line).Trim()) ||
                    ((string)line).Length > 42 || ((string)line).IndexOfAny(new[]{'<','>','\n','\r'}) >= 0) throw new FormatException("气泡台词");
                Lines[i]=(string)line;
            }
        }
        internal bool Within(string axis, double value)
        {
            var c = Conditions;
            return (!Has(c,"min"+axis) || value >= Number(c["min"+axis],-5,100)) &&
                   (!Has(c,"max"+axis) || value <= Number(c["max"+axis],-5,100));
        }

        internal static Rule[] Load(string folder)
        {
            var all = new Dictionary<string,Rule>(StringComparer.OrdinalIgnoreCase);
            var files = Directory.GetFiles(folder,"*.json").OrderBy(x=>x,StringComparer.Ordinal).ToArray();
            if (files.Length > 48) throw new FormatException("超过 48 个文件");
            foreach (string file in files)
            {
                try
                {
                    if (new FileInfo(file).Length > 131072) throw new FormatException("超过 128 KiB");
                    var doc = JsonMapper.ToObject(File.ReadAllText(file,Encoding.UTF8));
                    Check(doc,"schemaVersion events");
                    if (Int(doc,"schemaVersion",1,1) != 1 || !doc["events"].IsArray) throw new FormatException("schemaVersion/events");
                    foreach (JsonData data in doc["events"])
                    {
                        var rule = new Rule(data);
                        if (all.Count >= 256 || all.ContainsKey(rule.Id)) throw new FormatException("超量或重复 ID " + rule.Id);
                        all.Add(rule.Id,rule);
                    }
                }
                catch (Exception ex) { throw new FormatException(Path.GetFileName(file)+" · "+ex.Message); }
            }
            foreach (Rule r in all.Values)
                if (r.Unlock != "" && (!all.ContainsKey(r.Unlock) || all[r.Unlock].Id != r.Unlock || all[r.Unlock].Requires != r.Id) ||
                    r.Requires != "" && (!all.ContainsKey(r.Requires) || all[r.Requires].Unlock != r.Id || r.Id == r.Requires))
                    throw new FormatException("事件链引用不匹配 " + r.Id);
            foreach (Rule r in all.Values)
            {
                var visited = new HashSet<string>();
                for (var next=r; next.Requires!=""; next=all[next.Requires])
                    if (!visited.Add(next.Id)) throw new FormatException("事件链循环 " + next.Id);
            }
            return all.Values.OrderByDescending(r=>r.Priority).ThenBy(r=>r.Id,StringComparer.Ordinal).ToArray();
        }
    }

    // Documents have one entry, reachable acyclic steps, and at least one unconditional way out.
    internal sealed class Story
    {
        internal JsonData Document;
        internal string Id, Trigger, Title, Start;
        internal readonly Dictionary<string,JsonData> Steps=new Dictionary<string,JsonData>();
        internal static string S(JsonData d,string k){return Rule.Text(d,k,"");}
        internal static int I(JsonData d,string k){return Rule.Int(d,k,-2000000000,2000000000);}
        internal static string Key(JsonData d,string k)
        {
            var name=Rule.IdField(d,k);
            if(name=="")throw new FormatException(k);
            return name;
        }
        readonly HashSet<string> done=new HashSet<string>(), path=new HashSet<string>();
        void Visit(string id)
        {
            if(done.Contains(id))return;
            if(!Steps.ContainsKey(id)||!path.Add(id))throw new FormatException("循环或断链 "+id);
            var s=Steps[id];
            if(Rule.Has(s,"choices")) for(int i=0;i<s["choices"].Count;i++)Visit(Key(s["choices"][i],"nextStepId"));
            if(Rule.Has(s,"promise")){Visit(Key(s,"kept"));Visit(Key(s,"missed"));}
            path.Remove(id);done.Add(id);
        }
        internal Story(JsonData d,bool generated=false)
        {
            Rule.Check(d,"version id title trigger cast steps");
            if(I(d,"version")!=1)throw new FormatException("version");
            Document=d; Id=Key(d,"id"); Title=Rule.Text(d,"title"); Trigger=Rule.Text(d,"trigger");
            if(!(new[]{"daily","school","emergent"}).Contains(Trigger) || generated && Trigger!="emergent")throw new FormatException("trigger");
            var cast=d["cast"];var list=d["steps"];
            if(!cast.IsArray || cast.Count!=(Trigger=="school"?3:2) || (string)cast[0]!="initiator" ||
                (string)cast[1]!="partner" || cast.Count==3 && (string)cast[2]!="rival")throw new FormatException("cast");
            if(!list.IsArray || list.Count<2 || list.Count>(generated?3:16))throw new FormatException("steps");
            for(int i=0;i<list.Count;i++)
            {
                var step=list[i];
                var id=Key(step,"stepId");
                Steps.Add(id,step);
                if(i==0)Start=id;
                Rule.Text(step,"line");
                if(Rule.Has(step,"choices"))
                {
                    Rule.Check(step,"stepId line choices");
                    var choices=step["choices"];
                    if(!choices.IsArray || choices.Count<1 || choices.Count>3)throw new FormatException("choices");
                    bool free=false;
                    for(int j=0;j<choices.Count;j++)
                    {
                        var c=choices[j];
                        Rule.Check(c,"label nextStepId skill stars minFriendship minHeart minWarmth memory");
                        if(Rule.Text(c,"label").Length>8 || Rule.Has(c,"skill")!=Rule.Has(c,"stars"))throw new FormatException("选项");
                        S(c,"skill"); S(c,"memory"); Rule.Int(c,"stars",1,7); Rule.Int(c,"minHeart",0,100);
                        Rule.Int(c,"minFriendship",-5,5); Rule.Int(c,"minWarmth",-100,100);
                        if(c.Count==2)free=true;
                    }
                    if(!free)throw new FormatException("需要无条件选项");
                }
                else if(Rule.Has(step,"promise"))
                {
                    Rule.Check(step,"stepId line promise kept missed");
                    if(Trigger!="school" || S(step,"promise")!="gate")throw new FormatException("promise");
                }
                else
                {
                    Rule.Check(step,"stepId line result note mood friendship heart trust");
                    Key(step,"result");Rule.Text(step,"note");
                    Rule.Int(step,"mood",-15,15); Rule.Int(step,"friendship",-20,20); Rule.Int(step,"heart",-8,8); Rule.Int(step,"trust",-3,3);
                }
            }
            Visit(Start);
            if(done.Count!=Steps.Count || !Rule.Has(Steps[Start],"choices"))throw new FormatException("不可达节点或缺少首选项");
        }
    }

    internal sealed class EmergentChainGenerator
    {
        internal System.Threading.Tasks.Task<string> Request;
        internal Player Owner;
        internal Npc Actor;
        internal JsonData Book;
        internal GameScene Place;
        internal string Reason, Fallback;
        internal static Story Parse(string raw)
        {
            if(string.IsNullOrEmpty(raw)||raw.Length>12000)throw new FormatException("生成长度");
            return new Story(JsonMapper.ToObject(raw),true);
        }
        internal Story Resolve(out bool model)
        {
            model=false;
            if(Request!=null)
            {
                try { var proposal=Parse(Request.Result); model=true; return proposal; }
                catch(Exception) { /* invalid proposals cannot change the save or execute commands */ }
            }
            var story=Parse(Fallback);
            var start=story.Steps[story.Start];
            start["line"]=Reason=="missed"?"前几回我都没等到你。这回能听我说两句吗？":
                Reason=="talent"?"刚刚那一手真厉害，能讲讲怎么练的吗？":
                Reason=="hostile"?"咱俩最近总拌嘴。要不把话说开？":
                Reason=="triangle"?"有件事我谁也没告诉，你能替我保密吗？":(string)start["line"];
            return story;
        }
    }

    public sealed partial class Engine
    {
        Dictionary<string,Story> stories=new Dictionary<string,Story>();
        string chainFolder,emergentFolder;
        JsonData book,active;
        Story story;
        Npc lead,alternate;
        Player hero;
        string[] storyLabels;
        JsonData[] choices;
        float nextStory,offeredUntil,remindAt,nextCheck;
        int storyLease,sceneAtOffer;
        EmergentChainGenerator pending;
        static string S(JsonData d,string k){return Rule.Has(d,k)?(string)d[k]:"";}
        static int I(JsonData d,string k){return Rule.Has(d,k)?(int)d[k]:0;}
        static JsonData Obj(){var d=new JsonData();d.SetJsonType(JsonType.Object);return d;}
        void InitStories()
        {
            chainFolder=Path.Combine(folder,"chains");
            emergentFolder=Path.Combine(folder,"emergent");
            Directory.CreateDirectory(chainFolder);
            Directory.CreateDirectory(emergentFolder);
            foreach(string raw in new[]{SchoolStory,DailyStory})
            {
                var def=new Story(JsonMapper.ToObject(raw));
                string file=Path.Combine(chainFolder,def.Id+".json");
                if(!File.Exists(file))File.WriteAllText(file,raw,new UTF8Encoding(false));
            }
        }
        void LoadStories()
        {
            var staged=new Dictionary<string,Story>();
            foreach(var file in Directory.GetFiles(chainFolder,"*.json").OrderBy(x=>x,StringComparer.Ordinal))
            {
                if(staged.Count>=64 || new FileInfo(file).Length>32768)throw new FormatException("剧本过大");
                var d=new Story(JsonMapper.ToObject(File.ReadAllText(file)));
                staged.Add(d.Id,d);
            }
            stories=staged;
        }
        void Commit()
        {
            book["activeStory"]=active??Obj();
            call("dirty"); call("flush");
        }
        static Npc Find(int id)
        {
            return id==0?null:GameWorld.CharacterManager.npcList.FirstOrDefault(n=>n!=null && n.cId==id);
        }
        bool Sync(Player p)
        {
            var next=(JsonData)call("ledger");
            if(next==null)return false;
            if(hero==p && ReferenceEquals(book,next))return true;
            HideChoices(); book=next;hero=p;pending=null;
            active=null;story=null;lead=alternate=null;
            if(Rule.Has(book,"activeStory") && Rule.Has(book["activeStory"],"document"))
            {
                var d=book["activeStory"];
                if(I(d,"partner")!=p.cId) return false;
                story=new Story(d["document"]); active=d;
                lead=Find(I(d,"initiator"));alternate=Find(I(d,"rival"));
                Log("续接 "+story.Id+" "+S(active,"step")+" #"+I(active,"initiator"));
            }
            nextStory=Time.unscaledTime+18;
            return true;
        }
        void HideChoices()
        {
            if(storyLabels!=null)call("choices",null,null,null);
            storyLabels=null; choices=null;
            if(storyLease!=0)call("release",lead,null,storyLease);
            storyLease=0;
        }
        static GameScene Gate(Player p)
        {
            var campus=p.Info.School;
            if(campus==null || campus.sceneID<=1)return null;
            foreach(var item in GameWorld.SceneManager.sceneDict.Values)
            {
                if(item==null || !(item.sceneName??"").Contains("校门")) continue;
                var s=item;
                for(int i=0;i<6 && s!=null;i++,s=s.parentScene) if(s==campus)return item;
            }
            return campus;
        }
        bool Check(JsonData c)
        {
            if(Rule.Has(c,"minFriendship") && lead.Info.Interpersonal.getFavorValue(hero)<I(c,"minFriendship") ||
                Rule.Has(c,"minHeart") && (int)call("heart",lead,hero)<I(c,"minHeart") ||
                Rule.Has(c,"minWarmth") && (int)call("warmth",lead,hero)<I(c,"minWarmth") ||
                Rule.Has(c,"memory") && !(bool)call("known",hero,lead,S(c,"memory"))) return false;
            if(!Rule.Has(c,"skill"))return true;
            string name=S(c,"skill");
            foreach(var skill in hero.Info.skillDict.Values)
            {
                if(skill==null || skill.skillName==null || skill.skillName.text!=name && skill.skillName.key!=name)continue;
                int rank=0,level=0;
                global::Func.getEduRankAndLevel(skill.level,ref rank,ref level);
                return rank>=I(c,"stars");
            }
            return false;
        }
        string Begin(Story def,Player p,Npc n,Npc rival,bool test)
        {
            if(active!=null || running!=null || n==null)return "有未结束的故事或找不到同伴";
            if(def.Trigger=="school" && (rival==null || Gate(p)==null && !test))return "需要同校替补和校门";
            hero=p;lead=n;alternate=rival;story=def;
            active=Obj();active["document"]=def.Document;active["partner"]=p.cId;
            active["initiator"]=n.cId;active["rival"]=rival==null?0:rival.cId;
            active["scene"]=p.locatedScene.sceneID;
            active["gate"]=(Gate(p)??p.locatedScene).sceneID;
            active["step"]=story.Start;active["choice"]="";
            active["began"]=(int)call("now"); active["test"]=test?1:0;
            active["chain"]=story.Id+"."+n.cId+"."+I(active,"began");
            Commit();
            Log("开场 "+S(active,"chain")+" 替补 "+I(active,"rival"));
            return Play(true);
        }
        string Play(bool first=false)
        {
            var step=story.Steps[S(active,"step")];
            string line=S(step,"line");
            if(!Rule.Has(step,"choices") && !Rule.Has(step,"promise"))return Complete(step);
            if(Rule.Has(step,"promise"))
            {
                var gate=GameWorld.SceneManager.sceneDict.Values.FirstOrDefault(s=>s!=null && s.sceneID==I(active,"gate"));
                if(gate==null){ active=null;story=null;Commit();return "校门暂不可用，约定取消"; }
                active["scene"]=gate.sceneID;
                active["waiting"]=1;
                if(Present(lead,hero.locatedScene)) lead.say(line,7);
                string text=(string)call("create",hero,lead,new object[]{gate,S(active,"chain"),story.Title});
                Commit(); Log("立约 "+text);
                return text;
            }
            if(!Present(lead,hero.locatedScene) || hero.locatedScene.sceneID!=I(active,"scene"))return "等原班人马回到现场";
            if(storyLease==0 && (bool)call("idle",lead))storyLease=(int)call("storyClaim",lead);
            if(storyLease==0)return "等对方空闲后再聊";
            var list=step["choices"];var unlocked=new List<JsonData>();
            for(int j=0;j<list.Count;j++)if(Check(list[j]))unlocked.Add(list[j]);
            choices=unlocked.ToArray();storyLabels=choices.Select(c=>S(c,"label")).ToArray();
            sceneAtOffer=hero.locatedScene.sceneID;
            lead.say(line,7);
            offeredUntil=Time.unscaledTime+22;remindAt=Time.unscaledTime+6;
            call("choices",null,null,storyLabels);
            return (first?"已开始 · ":"")+line;
        }
        string SelectStory(Player p,string op)
        {
            if(p!=hero || !ReferenceEquals(book,call("ledger")) || sceneAtOffer!=p.locatedScene.sceneID ||
                !Present(lead,p.locatedScene) || (bool)call("busy") || !(bool)call("owns",lead,null,storyLease))
                { HideChoices();return "稍后再聊"; }
            int i=op.Length==7?op[6]-'0':-1;
            if(i<0 || i>=choices.Length || !Check(choices[i]))return "条件有变化";
            var option=choices[i];
            active["choice"]=S(active,"choice")+" "+S(option,"label");
            active["step"]=S(option,"nextStepId");
            HideChoices();
            return Play();
        }
        string Complete(JsonData step)
        {
            string result=S(step,"result"),reply=S(step,"line"),choice=S(active,"choice").Trim();
            bool missed=result=="missed" && alternate!=null && I(active,"resolved")==1;
            string note=S(step,"note").Replace("{player}",hero.Info.Name).Replace("{npc}",lead.Info.Name)
                .Replace("{rival}",alternate==null?"同学":alternate.Info.Name);
            int sceneId=I(active,"scene"),other=I(active,"rival"),mood=I(step,"mood");
            string tag=missed?"爽约内疚":result=="kept"?"并肩合作":mood<0?"有点失落":"心有余温";
            var id=S(active,"chain");
            call("remember",hero,lead,new object[]{result,note,I(step,"trust"),choice,id,sceneId,other,result!="declined"});
            foreach(Character a in new Character[]{hero,lead})
            {
                var b=a==hero?(Character)lead:hero;
                call("effect",a,b,new object[]{I(step,"friendship")*.01f,I(step,"heart"),-I(step,"trust"),"story:"+tag,note,mood,180});
            }
            if(missed)
            {
                string report=lead.Info.Name+"和"+alternate.Info.Name+"搭档画了黑板报，现在放学常一起走。";
                call("remember",lead,alternate,new object[]{"replacement",report,2,"替补合作",id,sceneId,hero.cId,true});
                Effect(lead,alternate,.18f,0,-6,id,report,8,240);
                Effect(alternate,lead,.18f,0,-6,id,report,8,240);
            }
            if(Present(lead,hero.locatedScene))lead.say(reply,7);
            else call("notify",lead,null,reply);
            if(story.Id=="gate" && I(active,"resolved")==1)
            {
                var follow=Obj();follow["npc"]=lead.cId;follow["rival"]=I(active,"rival");
                follow["day"]=(int)call("now")/1440+1;follow["result"]=result;
                follow["scene"]=sceneId;follow["chain"]=id;book["boardNews"]=follow;
            }
            if(story.Trigger!="emergent") book["done."+story.Id]=(int)call("now");
            book["lastStory"]=(int)call("now");
            active["result"]=result;
            book["lastCast"]=active;
            active=null;story=null;
            Commit();nextStory=Time.unscaledTime+45;
            Log("结算 "+id+" "+result+" "+choice);
            return reply;
        }

        string Poll(string cmd)
        {
            if(lead==null)lead=Find(I(active,"initiator"));
            if(alternate==null)alternate=Find(I(active,"rival"));
            if(lead==null || I(active,"rival")!=0 && alternate==null)return "等待当事人载入";
            string result=(string)call("poll",hero,lead,new[]{S(active,"chain"),cmd});
            if(result=="")return "已检查约定，详见手机待办";
            var step=story.Steps[S(active,"step")];
            active["step"]=S(step,result); active["waiting"]=0;active["resolved"]=1;
            Commit();
            return Play();
        }
        bool Peer(Player p,Npc n)
        {
            return n!=null && n.Info!=null && n.Info.Age<18 && Math.Abs(n.Info.Age-p.Info.Age)<=3 &&
                p.Info.SchoolID>1 && (n.Info.SchoolID==p.Info.SchoolID ||
                    ((string)call("relation",p,n)).Contains("同学"));
        }
        Npc Other(Player p,Npc n,bool debug)
        {
            var all=GameWorld.CharacterManager.npcList;
            return all.Where(x=>x!=n && Peer(p,x)).OrderByDescending(x=>x.Info.Interpersonal.getFavorValue(n)).FirstOrDefault()
                ?? (debug?all.FirstOrDefault(x=>x!=null && x!=n && x.Info.Age<18):null);
        }
        string StoryCommand(Player p,string cmd)
        {
            if(!Sync(p))return "人生尚未就绪";
            if(cmd=="miss" || cmd=="skip")
                return active!=null && I(active,"waiting")==1?Poll(cmd):"请先接受校门约定";
            if(active!=null || running!=null || pending!=null)return "已有事件，请先完成";
            var n=p.locatedScene.currentNpcSet.Where(x=>Present(x,p.locatedScene) && (bool)call("idle",x))
                .OrderByDescending(x=>Peer(p,x)).ThenBy(x=>x.Info.Age>=18).FirstOrDefault();
            if(n==null)return "需要同场景有空闲同伴";
            if(cmd=="generate")return Generate(p,n,"manual",true);
            if(!stories.ContainsKey("gate"))return "找不到 gate 链";
            if(n.Info.Age>=18)return "调试请到学校，选择有空闲同龄人的场景";
            return Begin(stories["gate"],p,n,Other(p,n,true),true);
        }
        string Generate(Player p,Npc n,string reason,bool model)
        {
            string prompt="按示例生成可玩微剧情，2–3个步骤，首步提供两个不同选择，末步必须有结果。只输出 JSON。"
                +"固定 cast 与 trigger，标识仅英文数字，选项不超过8字，台词不超过36字。用{player}表示玩家，{npc}表示同伴。"
                +"friendship 为整数百分之一 -20至20，heart 0至5，trust -3至3，mood -12至12。示例："+MicroStory
                +"\n诱因 "+reason+" 地点 "+p.locatedScene.sceneName+" 关系 "+call("relation",p,n)
                +"\n玩家 "+call("profile",p,n)+"\n同伴 "+call("profile",n,p);
            pending=new EmergentChainGenerator{Book=book,Owner=p,Actor=n,Place=p.locatedScene,Reason=reason,Fallback=MicroStory,
                Request=model?(System.Threading.Tasks.Task<string>)call("generate",null,null,prompt):null};
            return "已开始 · "+(pending.Request==null?"离线规则组合":"等待本地 Qwen 生成");
        }
        void InstallGenerated(Player p)
        {
            var g=pending; pending=null;
            if(!ReferenceEquals(g.Book,book) || g.Owner!=p || g.Place!=p.locatedScene || !Present(g.Actor,g.Place) || !(bool)call("idle",g.Actor))return;
            bool model;var def=g.Resolve(out model);
            // Only the save owns a cast. Files are audit copies, never replayed in another life.
            string name="story_"+Guid.NewGuid().ToString("N");
            def.Document["id"]=name;
            def=new Story(def.Document,true);
            var file=Path.Combine(emergentFolder,name+".json");
            File.WriteAllText(file+".tmp",def.Document.ToJson(),new UTF8Encoding(false));
            File.Move(file+".tmp",file);
            Log("涌现 "+(model?"Qwen":"离线")+" "+name);
            Begin(def,p,g.Actor,null,false);
        }
        bool StoryTick(float now)
        {
            var p=Current();
            if(p==null || p.locatedScene==null || GameWorld.CharacterManager==null)
            { HideChoices();return true; }
            if(!Sync(p))return true;
            if(Rule.Has(book,"boardNews") && !(bool)call("saving"))
            {
                var news=book["boardNews"];
                if(I(news,"day")>0 && (int)call("now")/1440>=I(news,"day"))
                {
                    Npc who=Find(I(news,"npc")),other=Find(I(news,"rival"));
                    if(who!=null && other!=null)
                    {
                        bool missed=S(news,"result")=="missed";
                        string message=missed?("昨天"+other.Info.Name+"帮我画完了，这次我们俩先搭档啦。"):
                            "老师把咱们的猫贴在门口了！下一期还一起画吗？";
                        call("notify",who,null,message);
                        if(!missed) Effect(who,p,.04f,0,-2,"boardNews","又想起一起画黑板报的事",5,90);
                        news["day"]=0;call("dirty");call("flush");
                    }
                }
            }
            if(active!=null && I(active,"waiting")==1)
            {
                if(now>=nextCheck && !(bool)call("saving"))
                {nextCheck=now+.6f; Poll("");}
                return active==null;
            }
            if((bool)call("busy")){HideChoices();return true;}
            if(pending!=null)
            {
                if(pending.Request==null || pending.Request.IsCompleted)InstallGenerated(p);
                return true;
            }
            if(active!=null)
            {
                if(lead==null)lead=Find(I(active,"initiator"));
                if(alternate==null && I(active,"rival")!=0)alternate=Find(I(active,"rival"));
                int elapsed=(int)call("now")-I(active,"began");
                if(elapsed>3*1440 && I(active,"resolved")==0)
                { HideChoices();active=null;story=null;Commit();return true; }
                if(!Present(lead,p.locatedScene) || p.locatedScene.sceneID!=I(active,"scene") || !Near(p,lead,7f) || !(bool)call("awake",p))
                {HideChoices();return false;}
                if(storyLabels!=null)
                {
                    if(!(bool)call("owns",lead,null,storyLease) || now>offeredUntil)
                    {
                        HideChoices();
                        if(now>offeredUntil && I(active,"resolved")==0)
                        {active=null;story=null;book["lastStory"]=(int)call("now"); Commit();}
                        nextCheck=now+5;
                    }
                    else if(now>remindAt){lead.say(S(story.Steps[S(active,"step")],"line"),7);remindAt=now+6;}
                }
                else if(now>=nextCheck && (bool)call("idle",lead))
                {nextCheck=now+3;Play();}
                return true;
            }
            if(now<nextStory)return false;
            nextStory=now+23;
            int minute=(int)call("now");
            if(Cooling(book,"lastStory",minute,180) || !(bool)call("awake",p))return false;
            string window=(string)call("window",p);
            if(new[]{"Class","Meal","Sleep","Work"}.Contains(window))return false;
            var pool=p.locatedScene.currentNpcSet.Where(x=>Present(x,p.locatedScene) && Near(x,p,5f) && (bool)call("idle",x)).Take(6).ToList();
            foreach(var n in pool)
            {
                string reason=(bool)call("repeatMiss",p,n)?"missed":(bool)call("rival",n)?"triangle":
                    (int)call("hostility",n,p)>=35?"hostile":(bool)call("mood",n,null,"Talent")?"talent":"";
                if(reason!="" && !Cooling(book,"tension",minute,1440))
                {
                    book["tension"]=minute;call("dirty");
                    Generate(p,n,reason,(bool)call("auto"));return true;
                }
                foreach(var def in stories.Values.OrderByDescending(x=>x.Trigger=="school"))
                {
                    if(def.Trigger=="emergent" || Rule.Has(book,"done."+def.Id))continue;
                    Npc rival=null;
                    if(def.Trigger=="school")
                    {
                        if(!Peer(p,n) || Gate(p)==null || (window!="Recess" && window!="AfterSchool") ||
                            !Regex.IsMatch(p.locatedScene.sceneName??"","校|教室|操场|课室|教学|学堂|小学|中学"))continue;
                        rival=Other(p,n,false);if(rival==null)continue;
                    }
                    else if(n.Info.Age>=18 || p.Info.Age<6 || window=="Recess")continue;
                    Begin(def,p,n,rival,false);return true;
                }
            }
            return false;
        }
    }


    public sealed partial class Engine : MonoBehaviour
    {
        delegate object Bridge(string op, Character a = null, Character b = null, object data = null);
        Bridge call;
        Rule[] rules = new Rule[0];
        string folder, signature;
        float scanAt, checkAt, nextBubble, expires, nextBind;
        int tokenA, tokenB, line, page;
        Npc first, second;
        Rule running;
        Player owner;
        GameScene scene;
        bool offered, simulation;
        JsonData ledger;
        int publicIndex, pairCursor;

        const string SchoolStory=@"{
  ""version"": 1,
  ""id"": ""gate"",
  ""title"": ""放学后，校门口等你"",
  ""trigger"": ""school"",
  ""cast"": [
    ""initiator"",
    ""partner"",
    ""rival""
  ],
  ""steps"": [
    {
      ""stepId"": ""start"",
      ""line"": ""黑板角那只猫要出报纸啦！下个上学日放学一起做吗？"",
      ""choices"": [
        {
          ""label"": ""我来画猫"",
          ""nextStepId"": ""plan"",
          ""skill"": ""绘画"",
          ""stars"": 2
        },
        {
          ""label"": ""我写故事"",
          ""nextStepId"": ""plan""
        },
        {
          ""label"": ""这回不行"",
          ""nextStepId"": ""decline""
        }
      ]
    },
    {
      ""stepId"": ""plan"",
      ""line"": ""那我带粉笔，你带点子。校门口见！"",
      ""promise"": ""gate"",
      ""kept"": ""together"",
      ""missed"": ""substitute""
    },
    {
      ""stepId"": ""together"",
      ""line"": ""这只猫居然会写作业！快把咱俩的名字签上。"",
      ""result"": ""kept"",
      ""note"": ""{player}和{npc}守约，一起做完了猫咪黑板报。"",
      ""mood"": 9,
      ""friendship"": 14,
      ""heart"": 3,
      ""trust"": 2
    },
    {
      ""stepId"": ""substitute"",
      ""line"": ""等到粉笔都攥热了……还好有人来帮忙。"",
      ""result"": ""missed"",
      ""note"": ""{npc}没等到{player}，后来和{rival}一起做完了黑板报。"",
      ""mood"": -7,
      ""friendship"": -9,
      ""heart"": 0,
      ""trust"": -2
    },
    {
      ""stepId"": ""decline"",
      ""line"": ""好，那下回再找你。"",
      ""result"": ""declined"",
      ""note"": ""{player}提前婉拒了{npc}的黑板报邀请。"",
      ""mood"": 0,
      ""friendship"": 0,
      ""heart"": 0,
      ""trust"": 0
    }
  ]
}";
        const string DailyStory=@"{
  ""version"": 1,
  ""id"": ""pencil"",
  ""title"": ""借我一截铅笔"",
  ""trigger"": ""daily"",
  ""cast"": [
    ""initiator"",
    ""partner""
  ],
  ""steps"": [
    {
      ""stepId"": ""ask"",
      ""line"": ""铅笔头又断了，你能陪我把这道题算完吗？"",
      ""choices"": [
        {
          ""label"": ""画图讲讲"",
          ""nextStepId"": ""work"",
          ""skill"": ""数学"",
          ""stars"": 2
        },
        {
          ""label"": ""一起想想"",
          ""nextStepId"": ""work""
        },
        {
          ""label"": ""我得走了"",
          ""nextStepId"": ""later""
        }
      ]
    },
    {
      ""stepId"": ""work"",
      ""line"": ""得数对啦！要不要试试最后一题？"",
      ""choices"": [
        {
          ""label"": ""再来一题"",
          ""nextStepId"": ""solved""
        },
        {
          ""label"": ""先歇会儿"",
          ""nextStepId"": ""pause""
        }
      ]
    },
    {
      ""stepId"": ""solved"",
      ""line"": ""下次轮到我帮你！"",
      ""result"": ""homework"",
      ""note"": ""{player}陪{npc}解决了一道作业难题。"",
      ""mood"": 6,
      ""friendship"": 8,
      ""heart"": 0,
      ""trust"": 1
    },
    {
      ""stepId"": ""pause"",
      ""line"": ""嗯，先把思路记下来。"",
      ""result"": ""pause"",
      ""note"": ""{player}和{npc}一起算了道题。"",
      ""mood"": 3,
      ""friendship"": 3,
      ""heart"": 0,
      ""trust"": 1
    },
    {
      ""stepId"": ""later"",
      ""line"": ""那我自己再试试。"",
      ""result"": ""declined"",
      ""note"": ""{player}没空陪{npc}做题。"",
      ""mood"": 0,
      ""friendship"": 0,
      ""heart"": 0,
      ""trust"": 0
    }
  ]
}";
        const string MicroStory=@"{
  ""version"": 1,
  ""id"": ""echo"",
  ""title"": ""课间的悄悄话"",
  ""trigger"": ""emergent"",
  ""cast"": [
    ""initiator"",
    ""partner""
  ],
  ""steps"": [
    {
      ""stepId"": ""start"",
      ""line"": ""大家都在议论刚才的事。能陪我走一段吗？"",
      ""choices"": [
        {
          ""label"": ""听你说"",
          ""nextStepId"": ""listen""
        },
        {
          ""label"": ""改天再聊"",
          ""nextStepId"": ""pass""
        }
      ]
    },
    {
      ""stepId"": ""listen"",
      ""line"": ""原来你也会这么想啊，谢谢你听我说。"",
      ""result"": ""listen"",
      ""note"": ""{player}听{npc}说起了最近的心事。"",
      ""mood"": 5,
      ""friendship"": 5,
      ""heart"": 0,
      ""trust"": 1
    },
    {
      ""stepId"": ""pass"",
      ""line"": ""好，下次吧。"",
      ""result"": ""declined"",
      ""note"": ""{npc}和{player}约好改天再聊。"",
      ""mood"": 0,
      ""friendship"": 0,
      ""heart"": 0,
      ""trust"": 0
    }
  ]
}";
        void Awake()
        {
            folder = Path.Combine(Application.persistentDataPath,"ModEvents");
            try
            {
                bool fresh = !Directory.Exists(folder);
                Directory.CreateDirectory(folder);
                if (fresh || Directory.GetFiles(folder,"*.json").Length == 0)
                    File.WriteAllText(Path.Combine(folder,"city.json"),Examples,new UTF8Encoding(false));
                InitStories();
                Reload();
                Bind();
            }
            catch(Exception e) { Log("初始化 " + e.Message); }
        }

        static void Log(string text) { Debug.Log("[ZSWE] " + text); }
        void Bind()
        {
            nextBind = Time.unscaledTime+10;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm.GetName().Name != "ZhongShengMod") continue;
                var type = asm.GetType("ZhongShengMod.WorldLink");
                var method = type == null ? null : type.GetMethod("Exchange",BindingFlags.Public|BindingFlags.Static);
                if (method == null) break;
                var bridge = (Bridge)Delegate.CreateDelegate(typeof(Bridge),method);
                bridge("bind",null,null,new Func<string,Npc,string>(Command));
                call = bridge;
                Log("桥接就绪");
                return;
            }
            Log("核心插件不可用，仅载入规则");
        }

        string Stamp()
        {
            return string.Join("|",Directory.GetFiles(folder,"*.json").Concat(Directory.GetFiles(chainFolder,"*.json")).OrderBy(x=>x,StringComparer.Ordinal)
                .Select(x=>{var f=new FileInfo(x);return f.Name+":"+f.Length+":"+f.LastWriteTimeUtc.Ticks;}).ToArray());
        }
        string Reload()
        {
            string report;
            try
            {
                signature = Stamp();
                LoadStories();
                var staged = Rule.Load(folder);
                rules = staged;
                page = 0;
                report = "已载入 "+rules.Length+" 条规则，"+stories.Count+" 条分支链";
            }
            catch(Exception ex) { report = "保留原有 "+rules.Length+" 条规则 · "+ex.Message; }
            Log(report);
            return report;
        }

        static Player Current()
        {
            return MainGame.instance != null && MainGame.instance.onGamePlayStage && GameWorldManager.instance != null ?
                GameWorld.Player : null;
        }
        static bool Near(Character a,Character b,float range)
        {
            var d = (Vector2)a.transform.position - a.posOffset - ((Vector2)b.transform.position - b.posOffset);
            return Mathf.Abs(d.y)<1.2f && Mathf.Abs(d.x)<=range;
        }
        static bool Present(Npc n,GameScene place)
        {
            return n != null && n.isActiveAndEnabled && n.locatedScene == place && place.currentNpcSet.Contains(n);
        }

        string Command(string op, Npc target)
        {
            if (op == "reload") return Reload();
            if (op == "list")
            {
                int pages = Math.Max(1,(rules.Length+5)/6);
                int i = page++ % pages;
                return "规则 "+(i+1)+"/"+pages+" · 再点翻页\n"+string.Join("\n",rules.Skip(6*i).Take(6)
                    .Select(r=>r.Id+"  "+r.Note+"  优先级 "+r.Priority+" / "+r.Cooldown+" 分").ToArray());
            }
            var player = Current();
            if (player == null || player.locatedScene == null) return "请先进入场景";
            if (op=="story" || op=="skip" || op=="miss" || op=="generate")
                return StoryCommand(player,op);
            if (storyLabels!=null && op.StartsWith("choose")) return SelectStory(player,op);
            if (op=="stage3" && storyLabels!=null) return "先完成当前选择";
            if (op == "stage3") return running != null ? "演出进行中" : StartPair(player,true);
            if (op == "stage2")
            {
                var active = player.locatedScene.currentNpcSet.Where(n=>Present(n,player.locatedScene) && (bool)call("awake",n)).ToList();
                op = new[]{"gift","confess","reject","hostile"}[publicIndex++%4];
                if (op=="confess" || op=="reject")
                {
                    target=active.FirstOrDefault(n=>(bool)call("eligible",n));
                    if (target==null) { op="hostile"; publicIndex=0; }
                }
                if (target==null) target=active.FirstOrDefault();
                return Witness(player,target,op,true);
            }
            if (op == "choose0" || op == "choose1" || op == "choose2")
            {
                if (!offered || !Valid(player) || !Reachable() || (bool)call("busy")) return "他们已经聊完了";
                return Finish(op[6]-'0');
            }
            return Witness(player,target,op,false);
        }

        void Effect(Character a,Character b,float friend,int heart,int hostility,string id,string note,int mood,int minutes)
        {
            call("effect",a,b,new object[]{friend,heart,hostility,"event:"+id,note,mood,minutes});
        }

        string Witness(Player p,Npc target,string op,bool debug)
        {
            GameScene place = p.locatedScene;
            if (!Present(target,place)) return "缺少当事人";
            if ((op=="confess" || op=="reject") && !(bool)call("eligible",target)) return "不符合告白条件";
            bool negative = op == "reject" || op == "hostile";
            string verb = op == "gift" ? "送礼给" : op == "hostile" ? "当众顶撞了" : "向";
            string fact = "亲眼看到"+p.Info.Name+verb+target.Info.Name+
                (op == "reject" ? "告白被婉拒" : op == "confess" ? "送出信物，告白成功" : "");
            var state = (JsonData)call("ledger");
            if (state == null) return "人生尚未就绪";
            int now = (int)call("now");
            string key = "public."+op+"."+target.cId;
            if (!debug && Cooling(state,key,now,15)) return "刚刚目击过";
            var seen = place.currentNpcSet.Where(n=>n!=target && Present(n,place) && (debug || Near(p,n,10)) &&
                (bool)call("awake",n) && !n.onChat && n.chatTarget==null)
                .Select(n=>new {Npc=n, Rival=(bool)call("rival",n), Friend=n.Info.Interpersonal.getFavorValue(p)>=2f})
                .OrderByDescending(x=>x.Rival).ThenByDescending(x=>x.Friend).ThenBy(x=>x.Npc.cId).Take(2);
            int count = 0;
            foreach (var who in seen.ToArray())
            {
                string line;
                if (op == "hostile") line = who.Rival ? "嘴上倒是从来不肯输。" : who.Friend ? "慢点说，别吵起来呀。" : "刚才还好好的呢。";
                else if (op == "reject") line = who.Rival ? "看来也没那么顺利嘛。" : who.Friend ? "走，咱们去透透气。" : "散了吧，别盯着人家看。";
                else if (op == "confess") line = who.Rival ? "还真挑了个热闹地方。" : who.Friend ? "终于说出口啦！" : "咦，收下了！";
                else line = who.Rival ? "倒是挺会挑时候送的。" : who.Friend ? "哎呀，藏了半天就是这个！" : "好奇，送的是什么呀？";
                bool shown = who.Npc.say(line,6);
                Effect(who.Npc,p,0f,0,0,op,fact+"。我当时想："+line,who.Rival ? -5 : negative ? -3 : 4,120);
                count++;
                Log("S2 "+op+" 目击="+who.Npc.cId+" 气泡="+shown);
            }
            if (count==0) return "没有清醒的旁观者";
            if (!debug) { state[key]=now; call("dirty"); }
            return "已开始 · "+fact+" · "+count+" 人目击";
        }
        static bool Cooling(JsonData book,string id,int now,int duration)
        {
            if (!Rule.Has(book,id) || !book[id].IsInt) return false;
            long elapsed = (long)now - (int)book[id];
            return elapsed>=0 && elapsed<duration;
        }

        bool Fits(Rule r,Npc a,Npc b,string area,GameScene place)
        {
            var c=r.Conditions;
            if (r.Area!="any" && r.Area!=area || r.Scenes!=null && !r.Scenes.Contains(place.sceneID) ||
                a.Info.Age<r.MinAge || b.Info.Age<r.MinAge || a.Info.Age>r.MaxAge || b.Info.Age>r.MaxAge) return false;
            if (r.Window!="" && ((string)call("window",a)!=r.Window || (string)call("window",b)!=r.Window)) return false;
            var ledgerForPair=r.Requires==""?null:(JsonData)call("ledger");
            if(r.Requires!="" && Rule.Has(ledgerForPair,"cast."+r.Requires))
            {
                var pin=ledgerForPair["cast."+r.Requires];
                if(I(pin,"a")!=a.cId || I(pin,"b")!=b.cId || I(pin,"place")!=place.sceneID || I(pin,"day")>=(int)call("now")/1440)return false;
            }
            if (Rule.Has(c,"rival") && (bool)c["rival"]!=(bool)call("rival",a) ||
                Rule.Has(c,"crush") && (bool)c["crush"]!=(bool)call("crush",a,b)) return false;
            if (r.Mood!="" && !(bool)call("mood",a,null,r.Mood)) return false;
            if (r.Skill!="")
            {
                Skill s = a.Info.skillDict.Values.FirstOrDefault(v=>v!=null && v.skillName!=null && (v.skillName.text==r.Skill || v.skillName.key==r.Skill));
                if (s==null) return false;
                int rank=0,level=0;
                global::Func.getEduRankAndLevel(s.level,ref rank,ref level);
                if (rank<r.Stars) return false;
            }
            if ((Rule.Has(c,"minFriendship") || Rule.Has(c,"maxFriendship")) &&
                !r.Within("Friendship",a.Info.Interpersonal.getFavorValue(b))) return false;
            if ((Rule.Has(c,"minHeart") || Rule.Has(c,"maxHeart")) &&
                !r.Within("Heart",(int)call("heart",a,b))) return false;
            return !(Rule.Has(c,"minHostility") || Rule.Has(c,"maxHostility")) ||
                r.Within("Hostility",(int)call("hostility",a,b));
        }

        string StartPair(Player p,bool debug)
        {
            var place = p.locatedScene;
            var state = (JsonData)call("ledger");
            if (state==null) return "尚未读档";
            int now=(int)call("now");
            string name=place.sceneName ?? "";
            string area=Regex.IsMatch(name,"校|教室|操场|课室|教学|学堂|小学|中学") ? "school" :
                place==p.Info.Family.home || Regex.IsMatch(name,"巷|小区|街|公寓|广场|小径|大厦|住宅|新村|公园|花园|社区") ? "neighborhood" : "other";
            var pool=place.currentNpcSet.Where(n=>Present(n,place) && (bool)call("idle",n))
                .OrderBy(n=>(n.transform.position-p.transform.position).sqrMagnitude).Take(12).ToArray();
            if (pool.Length<2) return "本场景需要两名无硬日程的空闲角色";
            // Bound the work even in a crowded school.
            var pairs=(from a in pool from b in pool where a!=b && Near(a,b,debug ? 8 : 4.5f)
                        select new {A=a,B=b}).ToArray();
            if (pairs.Length==0) return "同层没有靠近的角色";
            int start=debug ? 0 : pairCursor % pairs.Length;
            pairCursor=(start+6)%pairs.Length;
            var choices=debug ? rules.Where(r=>r.Id=="argument" || r.Id=="homework").ToArray() : rules;
            if (debug && choices.Length>0) choices=new[]{choices[debugIndex++%choices.Length]};
            foreach(var rule in choices)
            {
                if (!debug && (Cooling(state,"last."+rule.Id,now,rule.Cooldown) ||
                    rule.Requires!="" && !Rule.Has(state,"open."+rule.Id))) continue;
                for(int i=0;i<Math.Min(6,pairs.Length);i++)
                {
                    var pair=pairs[(i+start)%pairs.Length];
                    if (!debug && !Fits(rule,pair.A,pair.B,area,place)) continue;
                    int ta=(int)call("claim",pair.A);
                    if (ta==0) continue;
                    int tb=0;
                    try { tb=(int)call("claim",pair.B); }
                    finally { if (tb==0) call("release",pair.A,null,ta); }
                    if (tb==0) continue;
                    running=rule; owner=p; scene=place; ledger=state;
                    first=pair.A; second=pair.B; tokenA=ta; tokenB=tb;
                    line=0; nextBubble=Time.unscaledTime+.32f; expires=nextBubble+25;
                    simulation=debug;
                    Log("S3 开始 "+rule.Id+" "+first.cId+" / "+second.cId);
                    return "已开始 · "+rule.Note;
                }
            }
            return "没有匹配的规则或空闲角色";
        }
        int debugIndex;
        bool Valid(Player p)
        {
            return running!=null && p!=null && p==owner && scene!=null && p.locatedScene==scene &&
                Present(first,scene) && Present(second,scene) && Near(first,second,8f) &&
                (bool)call("owns",first,null,tokenA) && (bool)call("owns",second,null,tokenB) &&
                ReferenceEquals(ledger,call("ledger"));
        }
        bool Reachable()
        {
            return (Near(owner,first,6f) || Near(owner,second,6f)) && (bool)call("awake",owner)
                && !new[]{"Class","Sleep","Work","Meal"}.Contains((string)call("window",owner));
        }
        string Finish(int choice)
        {
            var r=running;
            try
            {
                string action=choice==0 ? "在一旁听完了" : choice==1 ? "过来帮忙解围" : "顺势加入了谈话";
                string fact=first.Info.Name+"和"+second.Info.Name+"："+r.Note;
                if (choice>=0) fact+="，"+owner.Info.Name+action;
                foreach(var actor in new[]{first,second})
                {
                    var other=actor==first ? second:first;
                    Effect(actor,other,r.Friendship,r.Heart,r.Hostility-(choice==1 ? 6:0),
                        r.Id,fact,r.Modifier+(choice==1 ? 6:0),r.Minutes);
                    if (choice>=0) Effect(actor,owner,choice==1 ? .065f : choice==2 ? .04f : .005f,0,
                        choice==1 ? -3 : 0,"interaction","",0,90);
                }
                if (choice>=0)
                {
                    Effect(owner,first,.02f,0,0,"interaction",fact,4,90);
                    Effect(owner,second,.02f,0,0,"interaction","",0,90);
                    first.say(choice==1 ? "谢谢，咱们慢慢说。" : choice==2 ? "你也来听听？" : "咦，你也听见了？",5);
                }
                if (!simulation)
                {
                    if (choice>=0)
                    {
                        string pick=choice==1?"上前解围":choice==0?"围观吃瓜":"顺势搭话";
                        foreach(var actor in new[]{first,second})
                            call("remember",owner,actor,new object[]{choice==1?"support":"observe",fact,
                                choice==1?1:0,pick,r.Id,scene.sceneID,0,choice==1});
                    }
                    ledger["last."+r.Id]=(int)call("now");
                    if (r.Unlock!="" && !Rule.Has(ledger,"cast."+r.Id))
                    {
                        ledger["open."+r.Unlock]=true;
                        var pin=Obj(); pin["a"]=first.cId;pin["b"]=second.cId;pin["place"]=scene.sceneID;
                        pin["day"]=(int)call("now")/1440;ledger["cast."+r.Id]=pin;
                    }
                    call("dirty");
                }
                Log("S3 结算 "+r.Id+" 介入="+choice);
                return fact;
            }
            finally { Stop(); }
        }

        void Stop()
        {
            if (running==null) return;
            running=null; offered=false;
            scanAt=Time.unscaledTime+45;
            try { call("offer",null,null,false); }
            finally
            {
                try { call("release",first,null,tokenA); }
                finally { call("release",second,null,tokenB); }
                first=second=null; scene=null; owner=null; ledger=null;
            }
        }
        void OnDisable() { Stop(); }
        void OnDestroy()
        {
            Stop();
            if (call!=null) { HideChoices(); call("bind",null,null,null); }
        }

        float nextTick;
        void Update()
        {
            float now=Time.unscaledTime;
            if (now<nextTick) return;
            nextTick=now+.22f;
            try
            {
                if (now>=checkAt)
                {
                    checkAt=now+5;
                    if (Directory.Exists(folder) && Stamp()!=signature) Reload();
                }
                if (call==null) { if(now>=nextBind) Bind(); return; }
                if (running!=null && active!=null && I(active,"waiting")==1 && now>=nextCheck && !(bool)call("saving") && Current()==hero)
                {
                    nextCheck=now+.6f;
                    if(ReferenceEquals(book,call("ledger"))) Poll("");
                }
                if (running==null)
                {
                    if (StoryTick(now)) return;
                    if(now<scanAt || rules.Length==0) return;
                    scanAt=now+12;
                    var p=Current();
                    if (p!=null && p.locatedScene!=null && !(bool)call("busy"))
                        StartPair(p,false);
                    return;
                }
                if (!Valid(Current()) || (bool)call("busy") || now>expires)
                {
                    Log("S3 中止 · 场景、交互或日程变化");
                    Stop(); return;
                }
                if (now >= nextBubble)
                {
                    if (line==running.Lines.Length) { Finish(-1); return; }
                    var speaker=(line%2==0 ? first:second);
                    if (!speaker.say(running.Lines[line],5)) { nextBubble=now+.8f; return; }
                    Log("S3 气泡 "+speaker.cId+" #"+(line+1));
                    line++;
                    nextBubble=now+(line==running.Lines.Length ? 7f:2.4f);
                }
                bool available=line>=2 && Reachable();
                if (offered!=available)
                {
                    call("offer",null,null,available);
                    offered=available;
                    Log("S3 介入云 "+available);
                }
            }
            catch(Exception ex)
            {
                Log("已暂停本轮 "+ex);
                nextTick=now+5;
                Stop();
            }
        }
        const string Examples = @"{
  ""schemaVersion"": 1,
  ""events"": [
    {
      ""id"": ""chalk"",
      ""priority"": 34,
      ""cooldown"": 100,
      ""conditions"": {
        ""area"": ""school"",
        ""window"": ""Recess""
      },
      ""outcomes"": {
        ""lines"": [
          ""别擦！我给黑板角上那只猫画条尾巴。"",
          ""你画的呀？昨天它还只有两只耳朵。""
        ],
        ""friendship"": 0.025,
        ""heart"": 0,
        ""hostility"": -1,
        ""moodlet"": ""课间的粉笔画"",
        ""mood"": 5,
        ""minutes"": 90,
        ""unlock"": ""chalk2""
      }
    },
    {
      ""id"": ""chalk2"",
      ""priority"": 35,
      ""cooldown"": 100,
      ""conditions"": {
        ""area"": ""school"",
        ""requires"": ""chalk""
      },
      ""outcomes"": {
        ""lines"": [
          ""看，今天猫爪边多了一条小鱼。"",
          ""嘘，明天咱们再给它画个鱼缸。""
        ],
        ""friendship"": 0.025,
        ""heart"": 0,
        ""hostility"": -1,
        ""moodlet"": ""黑板上的秘密"",
        ""mood"": 5,
        ""minutes"": 90
      }
    },
    {
      ""id"": ""homework"",
      ""priority"": 18,
      ""cooldown"": 100,
      ""conditions"": {
        ""area"": ""school"",
        ""maxAge"": 17
      },
      ""outcomes"": {
        ""lines"": [
          ""你看这儿，题目问的是还剩几个。"",
          ""怪不得！我把送出去的也算进去了。""
        ],
        ""friendship"": 0.025,
        ""heart"": 0,
        ""hostility"": -1,
        ""moodlet"": ""一起核对答案"",
        ""mood"": 5,
        ""minutes"": 90
      }
    },
    {
      ""id"": ""crush"",
      ""priority"": 42,
      ""cooldown"": 100,
      ""conditions"": {
        ""area"": ""school"",
        ""crush"": true,
        ""minAge"": 11,
        ""minHeart"": 8
      },
      ""outcomes"": {
        ""lines"": [
          ""靠窗那张桌子我擦过啦，你坐吗？"",
          ""好啊。你怎么知道我喜欢靠窗？""
        ],
        ""friendship"": 0.025,
        ""heart"": 3,
        ""hostility"": -1,
        ""moodlet"": ""偷偷留的位置"",
        ""mood"": 5,
        ""minutes"": 90
      }
    },
    {
      ""id"": ""race"",
      ""priority"": 39,
      ""cooldown"": 100,
      ""conditions"": {
        ""area"": ""school"",
        ""rival"": true
      },
      ""outcomes"": {
        ""lines"": [
          ""上次你比我快了半秒，今天还比不比？"",
          ""好啊，这回可别说鞋带松了。""
        ],
        ""friendship"": 0.025,
        ""heart"": 0,
        ""hostility"": 3,
        ""moodlet"": ""较劲的午后"",
        ""mood"": -3,
        ""minutes"": 90
      }
    },
    {
      ""id"": ""snack"",
      ""priority"": 16,
      ""cooldown"": 100,
      ""conditions"": {
        ""area"": ""neighborhood"",
        ""minFriendship"": 1
      },
      ""outcomes"": {
        ""lines"": [
          ""刚出炉的，趁热掰一半给你。"",
          ""哎，里面的糖还烫着呢！""
        ],
        ""friendship"": 0.025,
        ""heart"": 0,
        ""hostility"": -1,
        ""moodlet"": ""分了一半的点心"",
        ""mood"": 5,
        ""minutes"": 90
      }
    },
    {
      ""id"": ""neighbor"",
      ""priority"": 10,
      ""cooldown"": 100,
      ""conditions"": {
        ""area"": ""neighborhood""
      },
      ""outcomes"": {
        ""lines"": [
          ""帮我扶一下纸箱行吗？底下快开了。"",
          ""我托着，你慢点走。到了喊我。""
        ],
        ""friendship"": 0.025,
        ""heart"": 0,
        ""hostility"": -1,
        ""moodlet"": ""邻里搭把手"",
        ""mood"": 5,
        ""minutes"": 90
      }
    },
    {
      ""id"": ""rumor"",
      ""priority"": 12,
      ""cooldown"": 100,
      ""conditions"": {
        ""area"": ""any"",
        ""minFriendship"": 2
      },
      ""outcomes"": {
        ""lines"": [
          ""听说广场上有人教鸽子认路。"",
          ""那鸽子本来就住广场呀！""
        ],
        ""friendship"": 0.025,
        ""heart"": 0,
        ""hostility"": -1,
        ""moodlet"": ""悄悄话"",
        ""mood"": 5,
        ""minutes"": 90
      }
    },
    {
      ""id"": ""argument"",
      ""priority"": 37,
      ""cooldown"": 100,
      ""conditions"": {
        ""area"": ""any"",
        ""minHostility"": 12
      },
      ""outcomes"": {
        ""lines"": [
          ""上回说好轮流的，怎么又是你先？"",
          ""我刚到，怎么什么都算在我头上？""
        ],
        ""friendship"": -0.04,
        ""heart"": 0,
        ""hostility"": 4,
        ""moodlet"": ""拌了几句嘴"",
        ""mood"": -6,
        ""minutes"": 90
      }
    },
    {
      ""id"": ""music"",
      ""priority"": 29,
      ""cooldown"": 100,
      ""conditions"": {
        ""area"": ""any"",
        ""window"": ""AfterSchool"",
        ""skill"": ""音乐"",
        ""stars"": 3
      },
      ""outcomes"": {
        ""lines"": [
          ""刚才那段拍子，能再敲一遍吗？"",
          ""跟着我数，第三下先别拍。""
        ],
        ""friendship"": 0.025,
        ""heart"": 0,
        ""hostility"": -1,
        ""moodlet"": ""放学后的节拍"",
        ""mood"": 5,
        ""minutes"": 90
      }
    }
  ]
}";
    }
}
