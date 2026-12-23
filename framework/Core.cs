using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace MedalPatcher
{
    // ---------------- minimal JSON (ordered) ----------------
    abstract class JVal { }
    class JObj : JVal { public List<KeyValuePair<string, JVal>> Items = new List<KeyValuePair<string, JVal>>(); }
    class JArr : JVal { public List<JVal> Items = new List<JVal>(); }
    class JStr : JVal { public string V; public JStr(string v) { V = v; } }
    class JNum : JVal { public long V; public JNum(long v) { V = v; } }
    class JBool : JVal { public bool V; public JBool(bool v) { V = v; } }
    class JNull : JVal { }

    static class MiniJson
    {
        public static JVal Parse(string s) { int i = 0; return ParseVal(s, ref i); }
        static void Ws(string s, ref int i) { while (i < s.Length && (s[i] == ' ' || s[i] == '\n' || s[i] == '\r' || s[i] == '\t')) i++; }
        static JVal ParseVal(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length) throw new Exception("EOF in JSON");
            char c = s[i];
            if (c == '{')
            {
                i++; JObj o = new JObj(); Ws(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return o; }
                while (true)
                {
                    Ws(s, ref i);
                    string k = ParseStr(s, ref i);
                    Ws(s, ref i);
                    if (s[i] != ':') throw new Exception("expected ':' in JSON");
                    i++;
                    o.Items.Add(new KeyValuePair<string, JVal>(k, ParseVal(s, ref i)));
                    Ws(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; break; }
                    throw new Exception("expected ',' or '}' in JSON");
                }
                return o;
            }
            if (c == '[')
            {
                i++; JArr a = new JArr(); Ws(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return a; }
                while (true)
                {
                    a.Items.Add(ParseVal(s, ref i));
                    Ws(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; break; }
                    throw new Exception("expected ',' or ']' in JSON");
                }
                return a;
            }
            if (c == '"') return new JStr(ParseStr(s, ref i));
            if (c == 't') { i += 4; return new JBool(true); }
            if (c == 'f') { i += 5; return new JBool(false); }
            if (c == 'n') { i += 4; return new JNull(); }
            int start = i;
            while (i < s.Length && "-+0123456789.eE".IndexOf(s[i]) >= 0) i++;
            return new JNum(long.Parse(s.Substring(start, i - start)));
        }
        static string ParseStr(string s, ref int i)
        {
            if (s[i] != '"') throw new Exception("expected string in JSON");
            i++;
            StringBuilder sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c == '\\')
                {
                    char e = s[i++];
                    if (e == 'n') sb.Append('\n');
                    else if (e == 't') sb.Append('\t');
                    else if (e == 'r') sb.Append('\r');
                    else if (e == 'b') sb.Append('\b');
                    else if (e == 'f') sb.Append('\f');
                    else if (e == 'u') { sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; }
                    else sb.Append(e);
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }
        public static string Write(JVal v) { StringBuilder sb = new StringBuilder(); WriteTo(v, sb); return sb.ToString(); }
        static void WriteTo(JVal v, StringBuilder sb)
        {
            if (v is JObj)
            {
                sb.Append('{'); bool first = true;
                foreach (KeyValuePair<string, JVal> kv in ((JObj)v).Items)
                {
                    if (!first) sb.Append(','); first = false;
                    WriteStr(kv.Key, sb); sb.Append(':'); WriteTo(kv.Value, sb);
                }
                sb.Append('}');
            }
            else if (v is JArr)
            {
                sb.Append('['); bool first = true;
                foreach (JVal it in ((JArr)v).Items) { if (!first) sb.Append(','); first = false; WriteTo(it, sb); }
                sb.Append(']');
            }
            else if (v is JStr) WriteStr(((JStr)v).V, sb);
            else if (v is JNum) sb.Append(((JNum)v).V.ToString());
            else if (v is JBool) sb.Append(((JBool)v).V ? "true" : "false");
            else sb.Append("null");
        }
        static void WriteStr(string s, StringBuilder sb)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            sb.Append('"');
        }
    }

    static class JX
    {
        public static JVal Get(JObj o, string k)
        {
            foreach (KeyValuePair<string, JVal> kv in o.Items) if (kv.Key == k) return kv.Value;
            return null;
        }
        public static void Set(JObj o, string k, JVal v)
        {
            for (int i = 0; i < o.Items.Count; i++) if (o.Items[i].Key == k) { o.Items[i] = new KeyValuePair<string, JVal>(k, v); return; }
            o.Items.Add(new KeyValuePair<string, JVal>(k, v));
        }
    }

    // ---------------- ASAR ----------------
    class AsarFile { public string Path; public JObj Node; }
    class AsarArchive
    {
        public byte[] Raw;
        public JObj Header;
        public int DataStart;
        public List<AsarFile> Files = new List<AsarFile>();

        public static AsarArchive Load(string path)
        {
            byte[] raw = File.ReadAllBytes(path);
            if (raw.Length < 16) throw new Exception("file too small to be an ASAR archive");
            uint b = BitConverter.ToUInt32(raw, 8);
            uint jsonLen = BitConverter.ToUInt32(raw, 12);
            string json = Encoding.UTF8.GetString(raw, 16, (int)jsonLen);
            AsarArchive a = new AsarArchive();
            a.Raw = raw;
            a.Header = (JObj)MiniJson.Parse(json);
            a.DataStart = 12 + (int)b;
            a.Collect(a.Header, "");
            return a;
        }
        void Collect(JObj dir, string prefix)
        {
            JVal filesVal = JX.Get(dir, "files");
            if (!(filesVal is JObj)) return;
            foreach (KeyValuePair<string, JVal> kv in ((JObj)filesVal).Items)
            {
                string p = prefix.Length == 0 ? kv.Key : prefix + "/" + kv.Key;
                JObj node = kv.Value as JObj;
                if (node == null) continue;
                if (JX.Get(node, "files") is JObj) Collect(node, p);
                else Files.Add(new AsarFile { Path = p, Node = node });
            }
        }
        public byte[] GetContent(AsarFile f)
        {
            JVal sizeV = JX.Get(f.Node, "size");
            JVal offV = JX.Get(f.Node, "offset");
            if (sizeV == null || offV == null) return null;
            long size = ((JNum)sizeV).V;
            long off = long.Parse(((JStr)offV).V);
            byte[] buf = new byte[size];
            Array.Copy(Raw, DataStart + off, buf, 0, size);
            return buf;
        }
        public static string HexSha256(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(data);
                StringBuilder sb = new StringBuilder();
                foreach (byte x in h) sb.Append(x.ToString("x2"));
                return sb.ToString();
            }
        }
        public static JObj MakeIntegrity(byte[] data)
        {
            JObj integ = new JObj();
            JX.Set(integ, "algorithm", new JStr("SHA256"));
            JX.Set(integ, "hash", new JStr(HexSha256(data)));
            JX.Set(integ, "blockSize", new JNum(4194304));
            JArr blocks = new JArr();
            using (SHA256 sha = SHA256.Create())
            {
                if (data.Length == 0)
                {
                    byte[] h = sha.ComputeHash(new byte[0]);
                    StringBuilder sb = new StringBuilder();
                    foreach (byte x in h) sb.Append(x.ToString("x2"));
                    blocks.Items.Add(new JStr(sb.ToString()));
                }
                for (int i = 0; i < data.Length; i += 4194304)
                {
                    int len = Math.Min(4194304, data.Length - i);
                    byte[] chunk = new byte[len];
                    Array.Copy(data, i, chunk, 0, len);
                    byte[] h = sha.ComputeHash(chunk);
                    StringBuilder sb = new StringBuilder();
                    foreach (byte x in h) sb.Append(x.ToString("x2"));
                    blocks.Items.Add(new JStr(sb.ToString()));
                }
            }
            JX.Set(integ, "blocks", blocks);
            return integ;
        }
        public byte[] Rebuild(Dictionary<string, byte[]> patchedContents, out int fileCount)
        {
            JObj header = (JObj)MiniJson.Parse(MiniJson.Write(Header));
            Dictionary<string, JObj> nodeByPath = new Dictionary<string, JObj>();
            List<AsarFile> order = new List<AsarFile>();
            CollectInto(header, "", nodeByPath);
            CollectList(header, "", order);
            MemoryStream data = new MemoryStream();
            foreach (AsarFile f in order)
            {
                JObj node = nodeByPath[f.Path];
                bool unpacked = JX.Get(node, "unpacked") is JBool && ((JBool)JX.Get(node, "unpacked")).V;
                bool isLink = JX.Get(node, "link") is JStr;
                if (unpacked || isLink) continue;
                byte[] content;
                if (patchedContents != null && patchedContents.ContainsKey(f.Path)) content = patchedContents[f.Path];
                else content = GetContent(f);
                long off = data.Position;
                data.Write(content, 0, content.Length);
                JX.Set(node, "size", new JNum(content.Length));
                JX.Set(node, "offset", new JStr(off.ToString()));
                JX.Set(node, "integrity", MakeIntegrity(content));
            }
            fileCount = order.Count;
            string json = MiniJson.Write(header);
            byte[] jsonBytes = Encoding.UTF8.GetBytes(json);
            int pad = (4 - ((4 + jsonBytes.Length) % 4)) % 4;
            int B = 4 + jsonBytes.Length + pad;
            MemoryStream outMs = new MemoryStream();
            Action<uint> w32 = delegate (uint v) { byte[] bb = BitConverter.GetBytes(v); outMs.Write(bb, 0, 4); };
            w32(4); w32((uint)(B + 4)); w32((uint)B); w32((uint)jsonBytes.Length);
            outMs.Write(jsonBytes, 0, jsonBytes.Length);
            for (int i = 0; i < pad; i++) outMs.WriteByte(0);
            data.Position = 0;
            data.CopyTo(outMs);
            return outMs.ToArray();
        }
        void CollectInto(JObj dir, string prefix, Dictionary<string, JObj> map)
        {
            JVal filesVal = JX.Get(dir, "files");
            if (!(filesVal is JObj)) return;
            foreach (KeyValuePair<string, JVal> kv in ((JObj)filesVal).Items)
            {
                string p = prefix.Length == 0 ? kv.Key : prefix + "/" + kv.Key;
                JObj node = kv.Value as JObj;
                if (node == null) continue;
                if (JX.Get(node, "files") is JObj) CollectInto(node, p, map);
                else map[p] = node;
            }
        }
        void CollectList(JObj dir, string prefix, List<AsarFile> list)
        {
            JVal filesVal = JX.Get(dir, "files");
            if (!(filesVal is JObj)) return;
            foreach (KeyValuePair<string, JVal> kv in ((JObj)filesVal).Items)
            {
                string p = prefix.Length == 0 ? kv.Key : prefix + "/" + kv.Key;
                JObj node = kv.Value as JObj;
                if (node == null) continue;
                if (JX.Get(node, "files") is JObj) CollectList(node, p, list);
                else list.Add(new AsarFile { Path = p, Node = node });
            }
        }
    }

    // ---------------- patches ----------------
    class PatchDef
    {
        public string Id, Name, Desc, File, Old, New;
        public bool DefaultOn, Risky;
        public PatchDef(string id, string name, string desc, string file, string oldStr, string newStr, bool defaultOn = true, bool risky = false)
        { Id = id; Name = name; Desc = desc; File = file; Old = oldStr; New = newStr; DefaultOn = defaultOn; Risky = risky; }
    }
    static class Patches
    {
        public static readonly string PremiumIcon = "https://cdn.medal.tv/assets/img/premium/badges/premium_1color_16x16.svg";
        public static readonly string PremiumBig = "https://cdn.medal.tv/assets/img/premium/badges/premium_badges_new.png";
        public static readonly string SynthRole =
            "{id:\"DqWWsLN9b\",name:\"Premium Subscriber\",icon:\"" + PremiumIcon + "\",hoverIcon:\"" + PremiumBig + "\",badgeLevelName:\"Premium\"}";
        public static readonly string SynthRoleChat =
            "{id:\"DqWWsLN9b\",name:\"Premium Subscriber\",icon:\"" + PremiumIcon + "\",hoverIcon:\"" + PremiumBig + "\"}";
        public static List<PatchDef> All = new List<PatchDef>
        {
            new PatchDef("premiumui","Premium UI Unlock","userHasPremium() always true — unlocks premium-gated UI everywhere",
                "chunks/renderer-subscription.js",
                "I=e=>e?.premiumType===n.PREMIUM_TIER_1", "I=e=>!0"),
            new PatchDef("caps","Capabilities Injection","All 13 server capabilities set true — quality caps, ad skip, watermark flags",
                "chunks/renderer-useUserCapabilities.js",
                "return{capabilities:i??n,isLoading:s||d,isError:t}", "return{capabilities:{...(i??n),downloadWithoutWatermark:!0,viewContentViewers:!0,screenRecording:!0,uploadScreenRecordings:!0,animatedUserThumbnail:!0,watermarkDisableable:!0,priorityChatSupport:!0,autoUploads:!0,uploadedContentMaxDurationSeconds:86400,uploadedContentMaxResolution:7680,uploadedContentMaxFrameRate:240,skipAds:!0,uploadImportedClips:!0},isLoading:s||d,isError:t}"),
            new PatchDef("cleandl","Clean Downloads","Download modal offers the unwatermarked original",
                "chunks/renderer-PremiumModalProvider.js",
                "r=O()?.[U.DOWNLOAD_WITHOUT_WATERMARK]", "r=!0"),
            new PatchDef("screenrec","Screen Recording Upload","Removes the local block that keeps screen recordings on your PC",
                "main.min.js",
                "a=A&&!!(await ir(\"userCapabilities\"))?.[sE.UPLOAD_SCREEN_RECORDINGS]", "a=!!A"),
            new PatchDef("backgrounds","Profile Backgrounds","Every background shown unlocked in the picker",
                "chunks/renderer-dist.js",
                "getUserBackgrounds:t.query({query:e=>`users/${e}/backgrounds`,transformResponse:e=>e.items??[]})", "getUserBackgrounds:t.query({query:e=>`users/${e}/backgrounds`,transformResponse:e=>(e.items??[]).map(r=>({...r,unlocked:!0}))})"),
            new PatchDef("billing","Billing Page Shows Premium","Subscription billing displays an active Medal Premium plan",
                "chunks/renderer-dist.js",
                "getPremiumSubscription:t.query({query:()=>\"premium/subscription\",providesTags:[\"PremiumSubscription\"]})", "getPremiumSubscription:t.query({query:()=>\"premium/subscription\",transformResponse:e=>({...e,premiumType:\"PREMIUM_TIER_1\",active:!0,endsAt:null,pastDue:!1,trialActive:!1,billingCycle:\"YEARLY\",paymentProcessor:\"PADDLE_BILLING\"}),providesTags:[\"PremiumSubscription\"]})"),
            new PatchDef("badgeprofile","Premium Badge — Your Profile","Crown flair on your own profile header (local view only)",
                "chunks/renderer-ProfileBackground.js",
                "(0,e.jsx)($o,{roles:s,size:18})", "(0,e.jsx)($o,{roles:i?[...s," + SynthRole + "]:s,size:18})"),
            new PatchDef("badgechat","Premium Badge — Chat","Premium flair next to your name on your own chat messages",
                "chunks/renderer-MedalChat.js",
                "Rs(x?.get(y?.userId)??[])", "Rs([...(x?.get(y?.userId)??[]),...y?.userId===o?.userId?[" + SynthRoleChat + "]:[]])"),
            new PatchDef("badgechat2","Premium Badge — Chat Preview","Premium flair on the pending-message preview",
                "chunks/renderer-MedalChat.js",
                "authorBadge:Rs(rt.get(l?.userId)??[])", "authorBadge:Rs([...(rt.get(l?.userId)??[])," + SynthRoleChat + "])"),
            new PatchDef("badgehub","Premium Badge — Hub Header","Big badge artwork on the Premium hub header",
                "chunks/renderer-Premium.js",
                "M=s?.roles?s.roles.find(k=>k.id===\"DqWWsLN9b\"):null", "M=s?.roles?s.roles.find(k=>k.id===\"DqWWsLN9b\")??{id:\"DqWWsLN9b\",name:\"Premium Subscriber\",icon:\"" + PremiumIcon + "\",hoverIcon:\"" + PremiumBig + "\",badgeLevelName:\"Premium\",badgeRunStartedAt:1700000000000}:null"),
            new PatchDef("no605","Private Uploads","Uploads that ask for library/cloud privacy are saved as Private (2) — avoids the 403 Premium error",
                "main.min.js",
                "n.privacy=LM(n.privacy);const i=LM(On.EPHEMERAL)", "n.privacy=(p=>p===3||p===4?2:p)(LM(n.privacy));const i=LM(On.EPHEMERAL)", false, true),
            new PatchDef("cloudbutton","Cloud Button → Private","The per-clip Sync to Cloud button uploads as a Private (2) clip instead of the refused cloud-backup tier",
                "renderer.min.js",
                "onClick:()=>T({privacy:ht.CLOUD_BACKUP}),disabled:a||!b||W", "onClick:()=>T({privacy:ht.PRIVATE}),disabled:a||!b||W", false, true),
            new PatchDef("cloudsync","Cloud Sync Uploads as Private","The Library Cloud Sync engine uploads clips as Private (2) instead of the refused cloud-backup tier",
                "main.min.js",
                "fg(n,{privacy:On.CLOUD_BACKUP})", "fg(n,{privacy:On.PRIVATE})", false, true),
            new PatchDef("cloudsyncquery","Cloud Sync Eligibility Query","Eligibility query counts already-private clips as synced so they are not uploaded again",
                "main.min.js",
                "NOT IN ${`(${On.PUBLIC}, ${On.UNLISTED}, ${On.CLOUD_BACKUP})`}", "NOT IN ${`(${On.PUBLIC}, ${On.UNLISTED}, ${On.PRIVATE})`}", false, true),
            new PatchDef("uploadedgroup","Uploaded Library Group","Adds an Uploaded section in the library sidebar listing clips uploaded to your account",
                "chunks/renderer-LibraryLayout.js",
                "{kind:\"route\",path:\"/library/favorites\",icon:\"star-filled\",label:(0,e.jsx)(l,{id:\"favorites\",defaultMessage:[{type:0,value:\"Favorites\"}]}),isAccountRequired:!0},", "{kind:\"route\",path:\"/library/favorites\",icon:\"star-filled\",label:(0,e.jsx)(l,{id:\"favorites\",defaultMessage:[{type:0,value:\"Favorites\"}]}),isAccountRequired:!0},{kind:\"route\",path:\"/library/uploaded\",icon:\"cloud-filled\",label:(0,e.jsx)(l,{id:\"uploaded\",defaultMessage:[{type:0,value:\"Uploaded\"}]}),isAccountRequired:!0},"),
            new PatchDef("uploadedroute","Uploaded Library Route","Routes the Uploaded section to the shared library list filtered to uploads held on Medal (private + shared link states)",
                "renderer.min.js",
                "{path:\"/library/favorites\",lazy:b1(S1,{baseGetContentsOptions:{matchMetadata:{isFavorited:1}},EmptyState:qee},\"/library/favorites\")},", "{path:\"/library/favorites\",lazy:b1(S1,{baseGetContentsOptions:{matchMetadata:{isFavorited:1}},EmptyState:qee},\"/library/favorites\")},{path:\"/library/uploaded\",lazy:b1(S1,{baseGetContentsOptions:{matchMetadata:{remoteContent:{privacy:[1,2,5]}}},EmptyState:qee},\"/library/uploaded\")},"),
            new PatchDef("capsdata","Capabilities At Data Layer","Library ad code sees premium capabilities (skipAds) too, not only the settings hook",
                "chunks/renderer-dist.js",
                "getCapabilities:t.query({query:()=>\"capabilities\",providesTags:[\"Capabilities\"]})", "getCapabilities:t.query({query:()=>\"capabilities\",transformResponse:e=>({...e,downloadWithoutWatermark:!0,viewContentViewers:!0,screenRecording:!0,uploadScreenRecordings:!0,animatedUserThumbnail:!0,watermarkDisableable:!0,priorityChatSupport:!0,autoUploads:!0,uploadedContentMaxDurationSeconds:86400,uploadedContentMaxResolution:7680,uploadedContentMaxFrameRate:240,skipAds:!0,uploadImportedClips:!0}),providesTags:[\"Capabilities\"]})"),
            new PatchDef("audienceselect","Audience Select Always Visible","The Post audience selector renders for every clip, not only projects",
                "chunks/renderer-video-preview-hover.js",
                "return Hi(t,n)?(0,e.jsxs)(Gn,{", "return!0?(0,e.jsxs)(Gn,{"),
            new PatchDef("clipprivate","Clip Page Private Audience","Adds a Private option to the clip page audience selector",
                "chunks/renderer-TheaterRightRailLayout.js",
                "{value:String(ye.UNLISTED),label:(0,e.jsxs)(\"span\",{className:\"flex items-center gap-2\",children:[(0,e.jsx)(T,{shape:\"link\",size:16}),(0,e.jsx)(N,{id:\"clip-audience-link-only\",defaultMessage:[{type:0,value:\"Link Only\"}]})]})}", "{value:String(ye.UNLISTED),label:(0,e.jsxs)(\"span\",{className:\"flex items-center gap-2\",children:[(0,e.jsx)(T,{shape:\"link\",size:16}),(0,e.jsx)(N,{id:\"clip-audience-link-only\",defaultMessage:[{type:0,value:\"Link Only\"}]})]})},{value:String(ye.PRIVATE),label:(0,e.jsxs)(\"span\",{className:\"flex items-center gap-2\",children:[(0,e.jsx)(T,{shape:\"lock\",size:16}),(0,e.jsx)(N,{id:\"private\",defaultMessage:[{type:0,value:\"Private\"}]})]})}"),
            new PatchDef("permalinks","Copy Link Uses Permanent Links","Copy Link mints Unlisted links (no expiration) instead of Ephemeral ones",
                "chunks/renderer-intl.js",
                "function At(e){return m.getLdFlag(\"first-use-and-sharing-overhaul\",!1)===!0&&!St(e)?_.UNLISTED:_.EPHEMERAL}", "function At(e){return St(e)?_.EPHEMERAL:_.UNLISTED}"),
            new PatchDef("permalinks2","Copy Link Upload Privacy","The Copy Link re-upload requests the permanent link privacy",
                "chunks/renderer-intl.js",
                "await g.enqueueUpload(r,{privacy:_.EPHEMERAL,priority:!0})", "await g.enqueueUpload(r,{privacy:At(e),priority:!0})"),
            new PatchDef("permalinks3","Preview Modal Copy Link Privacy","The preview modal Copy Link button uploads with the permanent link privacy",
                "chunks/renderer-intl.js",
                "await g.enqueueUpload(o,{priority:!0}),await Ut(pn(n??\"\",t))", "await g.enqueueUpload(o,{privacy:At(e),priority:!0}),await Ut(pn(n??\"\",t))"),
            new PatchDef("hidecardsync","Hide Sync Icon Once Uploaded","The library card cloud-sync icon only shows for clips that are not uploaded yet",
                "chunks/renderer-video-preview-hover.js",
                "uploadProgress:u}):C&&!S?(0,e.jsxs)(_e,{open:X,onOpenChange:ce,", "uploadProgress:u}):C&&!S&&!_?(0,e.jsxs)(_e,{open:X,onOpenChange:ce,"),
            new PatchDef("hidecardsync2","Hide Sync Menu Row","The classic card context menu hides Sync to Cloud after upload",
                "chunks/renderer-video-preview-hover.js",
                "ce=Mn(t),de=Ss(t)", "ce=Mn(t)&&!U,de=Ss(t)"),
            new PatchDef("hidecardsync3","Hide Sync Menu Row (new sharing)","The sharing card context menu hides Sync to Cloud after upload",
                "chunks/renderer-video-preview-hover.js",
                "q=g?a.current.length>0:Mn(t)", "q=g?a.current.length>0:Mn(t)&&!L"),
            new PatchDef("hidebackupnow","Hide Back Up Now","The sidebar backup row is only drawn while a backup runs or just finished",
                "chunks/renderer-LibraryLayout.js",
                "(g||S||u)&&(0,e.jsxs)(Ge,{", "(S||u)&&(0,e.jsxs)(Ge,{"),
            new PatchDef("upgradelink","Copy Link Upgrades Expiring Link","Copying an Ephemeral link turns it into a permanent Unlisted one instead of re-copying the expiring URL",
                "chunks/renderer-intl.js",
                "}else{if(!l&&s&&xe(e)){", "}else{if(s&&(xe(e)||i?.privacy===_.EPHEMERAL)){"),
        };
        public static int CountOccurrences(string hay, string needle)
        {
            int count = 0, idx = 0;
            while ((idx = hay.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0) { count++; idx += Math.Max(1, needle.Length); }
            return count;
        }
        public static Dictionary<string, byte[]> BuildPatchedContents(AsarArchive arc, List<PatchDef> selected, Action<string, string> log)
        {
            Dictionary<string, byte[]> cache = new Dictionary<string, byte[]>();
            Dictionary<string, string> textCache = new Dictionary<string, string>();
            foreach (PatchDef p in selected)
            {
                AsarFile f = null;
                foreach (AsarFile cand in arc.Files) if (cand.Path == p.File) { f = cand; break; }
                if (f == null) throw new Exception("target file not in ASAR: " + p.File + " (wrong Medal version?)");
                string text;
                if (!textCache.TryGetValue(p.File, out text))
                {
                    byte[] bytes = cache.ContainsKey(p.File) ? cache[p.File] : arc.GetContent(f);
                    text = Encoding.UTF8.GetString(bytes);
                }
                int cnt = CountOccurrences(text, p.Old);
                if (cnt != 1) throw new Exception("pattern for '" + p.Name + "' found " + cnt + "x in " + p.File + " (expected 1) — Medal version mismatch, aborting");
                text = text.Replace(p.Old, p.New);
                textCache[p.File] = text;
                cache[p.File] = Encoding.UTF8.GetBytes(text);
                if (log != null) log("Success", p.Name + " applied.");
            }
            return cache;
        }
    }

    // ---------------- engine ----------------
    static class Engine
    {
        public static string ResDir, AsarPath, BackupPath, ExePath, Version, InstallRoot;

        public static bool Detect(string chosen)
        {
            List<string> candidates = new List<string>();
            if (!string.IsNullOrEmpty(chosen)) candidates.Add(chosen);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            candidates.Add(Path.Combine(local, "Medal", "current", "resources", "app.asar"));
            foreach (string c in candidates)
            {
                string resolved = ResolveAsar(c);
                if (resolved != null && File.Exists(resolved)) { SetPaths(resolved); return true; }
            }
            string root = Path.Combine(local, "Medal");
            if (Directory.Exists(root))
            {
                foreach (string d in Directory.GetDirectories(root, "app-*"))
                {
                    string c = Path.Combine(d, "resources", "app.asar");
                    if (File.Exists(c)) { SetPaths(c); return true; }
                }
            }
            return false;
        }
        static string ResolveAsar(string p)
        {
            if (File.Exists(p) && p.EndsWith("app.asar")) return p;
            string[] tries = new string[]
            {
                Path.Combine(p, "resources", "app.asar"),
                Path.Combine(p, "current", "resources", "app.asar"),
            };
            foreach (string t in tries) if (File.Exists(t)) return t;
            return null;
        }
        static void SetPaths(string asar)
        {
            AsarPath = asar;
            ResDir = Path.GetDirectoryName(asar);
            BackupPath = asar + ".pre-patch-backup";
            InstallRoot = Path.GetDirectoryName(ResDir);
            ExePath = Path.Combine(InstallRoot, "Medal.exe");
            try { Version = File.Exists(ExePath) ? FileVersionInfo.GetVersionInfo(ExePath).ProductVersion : "?"; }
            catch { Version = "?"; }
        }
        public static bool IsRunning()
        {
            return Process.GetProcessesByName("Medal").Length > 0 || Process.GetProcessesByName("MedalEncoder").Length > 0;
        }
        public static bool CloseMedal(Action<string, string> log)
        {
            Process[] ps = Process.GetProcessesByName("Medal");
            Process[] es = Process.GetProcessesByName("MedalEncoder");
            if (ps.Length == 0 && es.Length == 0) return true;
            log("Warn", "Closing Medal (" + ps.Length + " processes)...");
            foreach (Process p in ps) try { p.Kill(); } catch { }
            foreach (Process p in es) try { p.Kill(); } catch { }
            Thread.Sleep(2500);
            return Process.GetProcessesByName("Medal").Length == 0 && Process.GetProcessesByName("MedalEncoder").Length == 0;
        }
        static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
        }
        public static string Patch(List<PatchDef> selected, Action<string, string> log, bool autoClose, string sourceAsar = null)
        {
            if (AsarPath == null) throw new Exception("Medal install not found.");
            if (IsRunning())
            {
                if (!autoClose) throw new Exception("Medal is running — close it first.");
                if (!CloseMedal(log)) throw new Exception("could not close Medal.");
            }
            log("Info", "Reading ASAR (" + selected.Count + " patches)...");
            AsarArchive arc = AsarArchive.Load(sourceAsar ?? AsarPath);
            Dictionary<string, byte[]> patched = Patches.BuildPatchedContents(arc, selected, log);
            int count;
            byte[] rebuilt = arc.Rebuild(patched, out count);
            string tmp = AsarPath + ".patched-tmp";
            string hash;
            try
            {
                File.WriteAllBytes(tmp, rebuilt);
                AsarArchive verify = AsarArchive.Load(tmp);
                if (verify.Files.Count != arc.Files.Count) throw new Exception("verify failed: entry count changed");
                foreach (KeyValuePair<string, byte[]> kv in patched)
                {
                    AsarFile f = null;
                    foreach (AsarFile cand in verify.Files) if (cand.Path == kv.Key) { f = cand; break; }
                    byte[] back = verify.GetContent(f);
                    if (back.Length != kv.Value.Length) throw new Exception("verify failed: size mismatch for " + kv.Key);
                }
                log("Info", "Rebuilt archive verified (" + count + " entries). Installing...");
                if (!File.Exists(BackupPath))
                {
                    File.Copy(AsarPath, BackupPath, false);
                    string unpackedSrc = Path.Combine(ResDir, "app.asar.unpacked");
                    string unpackedDst = unpackedSrc + ".pre-patch-backup";
                    if (Directory.Exists(unpackedSrc) && !Directory.Exists(unpackedDst)) CopyDir(unpackedSrc, unpackedDst);
                    log("Info", "Backup written: app.asar.pre-patch-backup");
                }
                File.Copy(tmp, AsarPath, true);
                hash = AsarArchive.HexSha256(File.ReadAllBytes(AsarPath));
                log("Success", "Patched ASAR installed. sha256=" + hash);
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
            return hash;
        }
        public static string Restore(Action<string, string> log, bool autoClose)
        {
            if (!File.Exists(BackupPath)) throw new Exception("no backup found.");
            if (IsRunning())
            {
                if (!autoClose) throw new Exception("Medal is running — close it first.");
                if (!CloseMedal(log)) throw new Exception("could not close Medal.");
            }
            File.Copy(BackupPath, AsarPath, true);
            string unpackedDst = Path.Combine(ResDir, "app.asar.unpacked.pre-patch-backup");
            string unpackedSrc = Path.Combine(ResDir, "app.asar.unpacked");
            if (Directory.Exists(unpackedDst))
            {
                if (Directory.Exists(unpackedSrc)) Directory.Delete(unpackedSrc, true);
                CopyDir(unpackedDst, unpackedSrc);
            }
            string hash = AsarArchive.HexSha256(File.ReadAllBytes(AsarPath));
            log("Success", "Original ASAR restored. sha256=" + hash);
            return hash;
        }
        // ---- clip folder routing (settings write, not an ASAR patch) ----
        public static string GetClipFolderSetting()
        {
            try
            {
                Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Medal\ClipFolders");
                if (k != null)
                {
                    foreach (string name in k.GetValueNames())
                    {
                        string v = k.GetValue(name) as string;
                        if (!string.IsNullOrEmpty(v)) { k.Close(); return v; }
                    }
                    k.Close();
                }
            }
            catch { }
            return "";
        }
        // Medal's KV store encodes strings as msgpack ext: [0xC7|0xC8][len][escaped utf8].
        // 0xC8 when backslashes are escaped (doubled), 0xC7 when the value is plain.
        static byte[] EncodeKvString(string value)
        {
            string esc = value.IndexOf('\\') >= 0 ? value.Replace("\\", "\\\\") : value;
            byte[] utf = Encoding.UTF8.GetBytes(esc);
            if (utf.Length > 255) throw new Exception("clip folder path too long for the settings encoding (>255 bytes)");
            byte[] outb = new byte[2 + utf.Length];
            outb[0] = (byte)(value.IndexOf('\\') >= 0 ? 0xC8 : 0xC7);
            outb[1] = (byte)utf.Length;
            Array.Copy(utf, 0, outb, 2, utf.Length);
            return outb;
        }
        static string SqliteExe()
        {
            string p = Path.Combine(ResDir ?? "", "app.asar.unpacked", "lib", "sqlite3.exe");
            if (File.Exists(p)) return p;
            throw new Exception("sqlite3.exe not found next to the install: " + p);
        }
        static string RunSqlite(string db, string sql)
        {
            ProcessStartInfo psi = new ProcessStartInfo(SqliteExe(), "\"" + db + "\" \"" + sql.Replace("\"", "\"\"") + "\"");
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.CreateNoWindow = true;
            Process pr = Process.Start(psi);
            string o = pr.StandardOutput.ReadToEnd();
            string er = pr.StandardError.ReadToEnd();
            pr.WaitForExit(20000);
            if (pr.ExitCode != 0) throw new Exception("sqlite3 failed: " + er.Trim());
            return o.Trim();
        }
        public static void SetClipFolder(string folder, Action<string, string> log, bool autoClose)
        {
            if (AsarPath == null) throw new Exception("Medal install not found.");
            if (IsRunning())
            {
                if (!autoClose) throw new Exception("Medal is running — close it first.");
                if (!CloseMedal(log)) throw new Exception("could not close Medal.");
            }
            Directory.CreateDirectory(folder);
            byte[] enc = EncodeKvString(folder);
            StringBuilder hex = new StringBuilder();
            foreach (byte b in enc) hex.Append(b.ToString("X2"));
            string oldFolder = GetClipFolderSetting();
            string dbDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Medal");
            string[] dbs = Directory.GetFiles(dbDir, "medal-*.db");
            int touched = 0;
            foreach (string db in dbs)
            {
                if (db.IndexOf("guest", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                string has = RunSqlite(db, "SELECT count(*) FROM key_values WHERE key='ClipFolder';");
                if (has.Trim() != "1") continue;
                string bak = db + ".pre-clipfolder-backup";
                if (!File.Exists(bak)) File.Copy(db, bak, false);
                RunSqlite(db, "INSERT OR REPLACE INTO key_values(key,value) VALUES('ClipFolder',X'" + hex + "'); DELETE FROM key_values WHERE key='ClipFolderVolumeId';");
                string back = RunSqlite(db, "SELECT hex(value) FROM key_values WHERE key='ClipFolder';").Trim().ToUpperInvariant();
                if (back != hex.ToString().ToUpperInvariant()) throw new Exception("verify failed: ClipFolder did not persist in " + Path.GetFileName(db));
                touched++;
                log("Success", "Clips folder set in " + Path.GetFileName(db) + " (backup: .pre-clipfolder-backup)");
            }
            if (touched == 0) throw new Exception("ClipFolder setting not found in any Medal database.");
            try
            {
                Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Medal\ClipFolders", true);
                if (k != null)
                {
                    foreach (string name in k.GetValueNames()) k.SetValue(name, folder, Microsoft.Win32.RegistryValueKind.String);
                    k.Close();
                    log("Success", "Clips folder set in registry.");
                }
            }
            catch (Exception ex) { log("Warn", "registry update skipped: " + ex.Message); }
            try
            {
                string oldDb = Path.Combine(oldFolder ?? "", "Databases");
                string newDb = Path.Combine(folder, "Databases");
                if (!string.IsNullOrEmpty(oldFolder) && Directory.Exists(oldDb) && !Directory.Exists(newDb))
                {
                    CopyDir(oldDb, newDb);
                    log("Info", "Library database copied to the new clips folder.");
                }
            }
            catch (Exception ex) { log("Warn", "database copy skipped: " + ex.Message); }
            log("Warn", "If the folder is cloud-synced (OneDrive/Google Drive), pause sync while Medal runs: it writes SQLite databases there.");
        }

        public static int SelfTest()
        {
            string exeDir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
            string logPath = Path.Combine(exeDir, "selftest.log");
            List<string> lines = new List<string>();
            Action<string, string> log = delegate (string t, string m) { lines.Add("[" + t.ToUpperInvariant() + "] " + m); };
            int code = 0;
            try
            {
                if (!Detect(null)) throw new Exception("install not found");
                string src = File.Exists(BackupPath) ? BackupPath : AsarPath;
                log("Info", "selftest source: " + src);
                AsarArchive arc = AsarArchive.Load(src);
                log("Info", "entries: " + arc.Files.Count);
                Dictionary<string, byte[]> patched = Patches.BuildPatchedContents(arc, Patches.All, log);
                int count;
                byte[] rebuilt = arc.Rebuild(patched, out count);
                string tmp = Path.Combine(Path.GetTempPath(), "medal-patcher-selftest.asar");
                try
                {
                    File.WriteAllBytes(tmp, rebuilt);
                    AsarArchive verify = AsarArchive.Load(tmp);
                    log("Info", "rebuilt entries: " + verify.Files.Count + " bytes: " + rebuilt.Length);
                    if (verify.Files.Count != arc.Files.Count) throw new Exception("entry count mismatch");
                    foreach (KeyValuePair<string, byte[]> kv in patched)
                    {
                        AsarFile f = null;
                        foreach (AsarFile cand in verify.Files) if (cand.Path == kv.Key) { f = cand; break; }
                        if (f == null) throw new Exception("missing in rebuilt: " + kv.Key);
                        byte[] back = verify.GetContent(f);
                        if (back.Length != kv.Value.Length) throw new Exception("size mismatch: " + kv.Key);
                        log("Success", "verified: " + kv.Key + " (" + back.Length + " bytes)");
                    }
                    log("Success", "SELFTEST PASS");
                }
                finally
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                }
            }
            catch (Exception ex)
            {
                log("Error", "SELFTEST FAIL: " + ex.Message);
                code = 1;
            }
            File.WriteAllLines(logPath, lines.ToArray());
            return code;
        }
    }
}
