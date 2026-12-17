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

        static void Check(JsonData d, string keys)
        {
            if (d == null || !d.IsObject) throw new FormatException("需要 JSON 对象");
            foreach (string k in d.Keys)
                if (!keys.Split(' ').Contains(k) || d[k] == null) throw new FormatException("未知字段或空值 " + k);
        }
        internal static bool Has(JsonData d, string k) { return d.Keys.Contains(k); }
        static string Text(JsonData d, string key, string fallback = null)
        {
            if (!Has(d,key) && fallback != null) return fallback;
            if (!Has(d,key) || !d[key].IsString) throw new FormatException(key);
            string v = ((string)d[key]).Trim();
            if (v.Length < 1 || v.Length > 48 || v.IndexOfAny(new[]{'<','>','\n','\r'}) >= 0) throw new FormatException(key);
            return v;
        }
        static int Int(JsonData d, string k, int min, int max, int fallback = 0)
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
        static string IdField(JsonData d, string key)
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

    public sealed class Engine : MonoBehaviour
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

        void Awake()
        {
            folder = Path.Combine(Application.persistentDataPath,"ModEvents");
            try
            {
                bool fresh = !Directory.Exists(folder);
                Directory.CreateDirectory(folder);
                if (fresh || Directory.GetFiles(folder,"*.json").Length == 0)
                    File.WriteAllText(Path.Combine(folder,"city.json"),Examples,new UTF8Encoding(false));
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
            return string.Join("|",Directory.GetFiles(folder,"*.json").OrderBy(x=>x,StringComparer.Ordinal)
                .Select(x=>{var f=new FileInfo(x);return f.Name+":"+f.Length+":"+f.LastWriteTimeUtc.Ticks;}).ToArray());
        }
        string Reload()
        {
            string report;
            try
            {
                signature = Stamp();
                var staged = Rule.Load(folder);
                rules = staged;
                page = 0;
                report = "已载入 "+rules.Length+" 条规则";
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
                    ledger["last."+r.Id]=(int)call("now");
                    if (r.Unlock!="") ledger["open."+r.Unlock]=true;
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
            if (call!=null) call("bind",null,null,null);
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
                if (running==null)
                {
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
