using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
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

    // ---------------- structural JS cursor (Wand-Enhancer style) ----------------
    class JsEdit
    {
        public int Start, Length;
        public string Replacement;
        public JsEdit(int start, int length, string replacement)
        { Start = start; Length = length; Replacement = replacement; }
        public string ApplyTo(string s)
        { return s.Substring(0, Start) + Replacement + s.Substring(Start + Length); }
    }

    class JsCursor
    {
        const string RegexPrecedingChars = "(,=:[!&|?{};+-*%~^<>";
        static readonly HashSet<string> RegexPrecedingKeywords = new HashSet<string>(StringComparer.Ordinal)
        { "return","typeof","instanceof","in","of","new","delete","void","throw","case","do","else","yield","await" };

        public readonly string Text;
        public JsCursor(string text) { Text = text; }

        public int IndexOf(string value, int from)
        { return from >= Text.Length ? -1 : Text.IndexOf(value, from, StringComparison.Ordinal); }

        public int LastIndexOf(string value, int from)
        { return from < 0 ? -1 : Text.LastIndexOf(value, Math.Min(from, Text.Length - 1), StringComparison.Ordinal); }

        public string Slice(int start, int end)
        {
            if (start < 0) start = 0;
            if (end > Text.Length) end = Text.Length;
            if (end <= start) return "";
            return Text.Substring(start, end - start);
        }

        public Match FindInWindow(string pattern, int center, int before, int after)
        {
            int start = Math.Max(0, center - before);
            int end = Math.Min(Text.Length, center + after);
            Match m = Regex.Match(Text.Substring(start, end - start), pattern);
            return m.Success ? m : null;
        }

        public JsEdit ReplaceInWindow(string pattern, int center, int before, int after, Func<Match, string> build)
        {
            int start = Math.Max(0, center - before);
            int end = Math.Min(Text.Length, center + after);
            string win = Text.Substring(start, end - start);
            MatchCollection ms = Regex.Matches(win, pattern);
            if (ms.Count != 1)
                throw new Exception("expected 1 structural match near anchor, found " + ms.Count);
            Match m = ms[0];
            return new JsEdit(start + m.Index, m.Length, build(m));
        }

        public int MatchClose(int openIndex)
        {
            char open = Text[openIndex];
            char close = open == '{' ? '}' : (open == '(' ? ')' : ']');
            int depth = 0;
            for (int i = openIndex; i < Text.Length;)
            {
                char c = Text[i];
                if (c == open) { depth++; i++; }
                else if (c == close) { if (--depth == 0) return i; i++; }
                else i = SkipToken(i);
            }
            return -1;
        }

        int SkipToken(int i)
        {
            char c = Text[i];
            if (c == '"' || c == '\'' || c == '`') return SkipString(i, c);
            if (c != '/' || i + 1 >= Text.Length) return i + 1;
            char n = Text[i + 1];
            if (n == '/') { int e = Text.IndexOf('\n', i); return e < 0 ? Text.Length : e + 1; }
            if (n == '*') { int e = Text.IndexOf("*/", i + 2, StringComparison.Ordinal); return e < 0 ? Text.Length : e + 2; }
            return StartsRegexLiteral(i) ? SkipRegexLiteral(i) : i + 1;
        }

        int SkipString(int i, char quote)
        {
            for (int k = i + 1; k < Text.Length; k++)
            {
                char c = Text[k];
                if (c == '\\') k++;
                else if (c == quote) return k + 1;
                else if (quote == '`' && c == '$' && k + 1 < Text.Length && Text[k + 1] == '{')
                { int end = MatchClose(k + 1); k = end < 0 ? Text.Length : end; }
            }
            return Text.Length;
        }

        int SkipRegexLiteral(int i)
        {
            bool inClass = false;
            for (int k = i + 1; k < Text.Length; k++)
            {
                char c = Text[k];
                if (c == '\\') k++;
                else if (c == '[') inClass = true;
                else if (c == ']') inClass = false;
                else if (c == '\n') return i + 1;
                else if (c == '/' && !inClass) return k + 1;
            }
            return Text.Length;
        }

        bool StartsRegexLiteral(int i)
        {
            int prev = i - 1;
            while (prev >= 0 && char.IsWhiteSpace(Text[prev])) prev--;
            if (prev < 0 || RegexPrecedingChars.IndexOf(Text[prev]) >= 0) return true;
            if (!IsIdent(Text[prev])) return false;
            int s = prev;
            while (s >= 0 && IsIdent(Text[s])) s--;
            if (s >= 0 && Text[s] == '.') return false;
            return RegexPrecedingKeywords.Contains(Text.Substring(s + 1, prev - s));
        }

        static bool IsIdent(char c) { return char.IsLetterOrDigit(c) || c == '_' || c == '$'; }
    }

    // ---------------- patches ----------------
    class PatchDef
    {
        public string Id, Name, Desc;
        public string[] FileHints, SearchHints;
        public Func<JsCursor, JsEdit[]> Locate;
        public bool DefaultOn, Risky;
        public PatchDef(string id, string name, string desc, string[] fileHints, string[] searchHints, Func<JsCursor, JsEdit[]> locate, bool defaultOn = true, bool risky = false)
        {
            Id = id; Name = name; Desc = desc;
            FileHints = fileHints; SearchHints = searchHints; Locate = locate;
            DefaultOn = defaultOn; Risky = risky;
        }
    }

    static class Patches
    {
        public static readonly string PremiumIcon = "https://cdn.medal.tv/assets/img/premium/badges/premium_1color_16x16.svg";
        public static readonly string PremiumBig = "https://cdn.medal.tv/assets/img/premium/badges/premium_badges_new.png";
        public static readonly string SynthRole =
            "{id:\"DqWWsLN9b\",name:\"Premium Subscriber\",icon:\"" + PremiumIcon + "\",hoverIcon:\"" + PremiumBig + "\",badgeLevelName:\"Premium\"}";
        public static readonly string SynthRoleChat =
            "{id:\"DqWWsLN9b\",name:\"Premium Subscriber\",icon:\"" + PremiumIcon + "\",hoverIcon:\"" + PremiumBig + "\"}";
        const string AllCaps = "downloadWithoutWatermark:!0,viewContentViewers:!0,screenRecording:!0,uploadScreenRecordings:!0,animatedUserThumbnail:!0,watermarkDisableable:!0,priorityChatSupport:!0,autoUploads:!0,uploadedContentMaxDurationSeconds:86400,uploadedContentMaxResolution:7680,uploadedContentMaxFrameRate:240,skipAds:!0,uploadImportedClips:!0";
        const string Ident = @"[A-Za-z_$][\w$]*";

        static readonly Regex LocaleChunkRe = new Regex(@"^chunks/(renderer|overlay)-(ach_UG|ar_SA|bg_BG|da_DK|de_DE|el_GR|en|es_ES|fi_FI|fr_FR|hi_IN|id_ID|it_IT|ja_JP|ko_KR|lt_LT|nl_NL|pl_PL|pt_BR|ro_RO|ru_RU|sv_SE|tr_TR|uk_UA|vi_VN|zh_CN|zh_TW)(\.\d+)?\.js$", RegexOptions.Compiled);

        static string _lastLinkPrivacyFn;
        static string _lastPrivacyEnum;

        static string FindLinkPrivacyFn(JsCursor c)
        {
            if (!string.IsNullOrEmpty(_lastLinkPrivacyFn)) return _lastLinkPrivacyFn;
            int idx = c.IndexOf("first-use-and-sharing-overhaul", 0);
            while (idx >= 0)
            {
                Match m = c.FindInWindow(@"function (" + Ident + @")\(([A-Za-z_$][\w$]*)\)\{return " + Ident + @"\.getLdFlag\(""first-use-and-sharing-overhaul"",!1\)===!0&&!" + Ident + @"\(\2\)\?" + Ident + @"\.UNLISTED:" + Ident + @"\.EPHEMERAL\}", idx, 120, 120);
                if (m != null) return m.Groups[1].Value;
                idx = c.IndexOf("first-use-and-sharing-overhaul", idx + 1);
            }
            int pcIdx = c.IndexOf("\"privacy change\"", 0);
            if (pcIdx >= 0)
            {
                Match m2 = c.FindInWindow(@",(" + Ident + @")\(" + Ident + @"\)," + Ident + @"\),", pcIdx, 60, 0);
                if (m2 != null) return m2.Groups[1].Value;
            }
            return null;
        }

        public static List<PatchDef> All = new List<PatchDef>
        {
            new PatchDef("premiumui","Act as premium","Makes the client treat your account as having Medal Premium. Upgrade prompts are hidden and the premium tabs, dialogs and controls open in your local copy of Medal. Your account on Medal's servers is not changed.",
                null, new string[] { ".PREMIUM_TIER_1" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("premiumType===", 0);
                    while (idx >= 0) {
                        Match m = c.FindInWindow(@"(" + Ident + @")=(" + Ident + @")=>\2\?\.premiumType===" + Ident + @"\.PREMIUM_TIER_1", idx, 30, 60);
                        if (m != null) return new JsEdit[] { c.ReplaceInWindow(@"(" + Ident + @")=(" + Ident + @")=>\2\?\.premiumType===" + Ident + @"\.PREMIUM_TIER_1", idx, 30, 60,
                            delegate(Match x) { return x.Groups[1].Value + "=" + x.Groups[2].Value + "=>!0"; }) };
                        idx = c.IndexOf("premiumType===", idx + 1);
                    }
                    return null;
                }),

            new PatchDef("caps","Lift client upload limits","Injects the full set of 13 premium capability flags into the capabilities hook. This removes the client side limits on upload length, resolution and frame rate, enables clean downloads and ad skipping, and unlocks watermark controls. The flags are merged with the server response so other capabilities are kept.",
                null, new string[] { "return{capabilities:" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("return{capabilities:", 0);
                    if (idx < 0) return null;
                    return new JsEdit[] { c.ReplaceInWindow(@"return\{capabilities:(" + Ident + @"\?\?" + Ident + @"),isLoading:([^,]+),isError:([^}]+)\}", idx, 4, 120,
                        delegate(Match m) { return "return{capabilities:{...(" + m.Groups[1].Value + ")," + AllCaps + "},isLoading:" + m.Groups[2].Value + ",isError:" + m.Groups[3].Value + "}"; }) };
                }),

            new PatchDef("cleandl","Download without watermark","Forces the clean download option in the download dialog. Medal offers the unwatermarked original file instead of gating it behind a premium check.",
                null, new string[] { ".DOWNLOAD_WITHOUT_WATERMARK]" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf(".DOWNLOAD_WITHOUT_WATERMARK]", 0);
                    if (idx < 0) return null;
                    return new JsEdit[] { c.ReplaceInWindow(@"(" + Ident + @")=" + Ident + @"\(\)\?\.\[" + Ident + @"\.DOWNLOAD_WITHOUT_WATERMARK\]", idx, 40, 40,
                        delegate(Match m) { return m.Groups[1].Value + "=!0"; }) };
                }),

            new PatchDef("screenrec","Upload screen recordings","Removes the local check that blocks uploading screen recordings. Recordings made with the screen capture mode can be uploaded like normal clips instead of staying only on your PC.",
                new string[] { "main.min.js" }, new string[] { "userCapabilities", "UPLOAD_SCREEN_RECORDINGS" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("ir(\"userCapabilities\")", 0);
                    if (idx < 0) idx = c.IndexOf("(\"userCapabilities\")", 0);
                    if (idx < 0) return null;
                    return new JsEdit[] { c.ReplaceInWindow(@"(" + Ident + @")=(" + Ident + @")&&!!\(await " + Ident + @"\(""userCapabilities""\)\)\?\.\[" + Ident + @"\.UPLOAD_SCREEN_RECORDINGS\]", idx, 40, 90,
                        delegate(Match m) { return m.Groups[1].Value + "=!!" + m.Groups[2].Value; }) };
                }),

            new PatchDef("backgrounds","Unlock profile backgrounds","Marks every profile background as unlocked in the picker. You can select and save any background without a premium entitlement check in the client.",
                null, new string[] { "getUserBackgrounds:" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("getUserBackgrounds:", 0);
                    if (idx < 0) return null;
                    return new JsEdit[] { c.ReplaceInWindow(@"getUserBackgrounds:(" + Ident + @")\.query\(\{query:(" + Ident + @")=>`users/\$\{\2\}/backgrounds`,transformResponse:\2=>\2\.items\?\?\[\]\}\)", idx, 0, 140,
                        delegate(Match m) { return "getUserBackgrounds:" + m.Groups[1].Value + ".query({query:" + m.Groups[2].Value + "=>`users/${" + m.Groups[2].Value + "}/backgrounds`,transformResponse:" + m.Groups[2].Value + "=>(" + m.Groups[2].Value + ".items??[]).map(r=>({...r,unlocked:!0}))})"; }) };
                }),

            new PatchDef("billing","Show premium on billing page","Injects an active Medal Premium plan into the subscription response used by the billing page. Instead of an upgrade offer, the billing screen displays an active yearly plan.",
                null, new string[] { "getPremiumSubscription:" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("getPremiumSubscription:", 0);
                    if (idx < 0) return null;
                    return new JsEdit[] { c.ReplaceInWindow(@"getPremiumSubscription:(" + Ident + @")\.query\(\{query:\(\)=>""premium/subscription"",providesTags:\[""PremiumSubscription""\]\}\)", idx, 0, 130,
                        delegate(Match m) { return "getPremiumSubscription:" + m.Groups[1].Value + ".query({query:()=>\"premium/subscription\",transformResponse:e=>({...e,premiumType:\"PREMIUM_TIER_1\",active:!0,endsAt:null,pastDue:!1,trialActive:!1,billingCycle:\"YEARLY\",paymentProcessor:\"PADDLE_BILLING\"}),providesTags:[\"PremiumSubscription\"]})"; }) };
                }),

            new PatchDef("badgeprofile","Premium badge on your profile","Adds a synthetic premium badge to your own profile header. The badge is visible only in your client and is not sent to Medal or shown to other people.",
                null, new string[] { "enter-username", "isUsersProfile:", "size:18" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("id:\"enter-username\"", 0);
                    if (idx < 0) return null;
                    int ownIdx = c.LastIndexOf("isUsersProfile:", idx);
                    if (ownIdx < 0) throw new Exception("could not find isUsersProfile before enter-username");
                    Match pm = c.FindInWindow(@"isUsersProfile:(" + Ident + @")", ownIdx, 0, 40);
                    if (pm == null) throw new Exception("could not read isUsersProfile variable");
                    string ownVar = pm.Groups[1].Value;
                    return new JsEdit[] { c.ReplaceInWindow(@"\(0,(" + Ident + @")\.jsx\)\((" + Ident + @"),\{roles:(" + Ident + @"),size:18\}\)", idx, 0, 260,
                        delegate(Match m) { return "(0," + m.Groups[1].Value + ".jsx)(" + m.Groups[2].Value + ",{roles:" + ownVar + "?[..." + m.Groups[3].Value + "," + SynthRole + "]:" + m.Groups[3].Value + ",size:18})"; }) };
                }),

            new PatchDef("badgechat","Premium badge in chat","Adds a premium badge next to your own name in chat messages. It is matched by your user id so only your messages get the flair, and only in your local client.",
                null, new string[] { "authorBadge:", "?.userId)??[])" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("?.get(", 0);
                    while (idx >= 0) {
                        Match m = c.FindInWindow(@"(" + Ident + @")\((" + Ident + @")\?\.get\((" + Ident + @")\?\.userId\)\?\?\[\]\)", idx, 20, 60);
                        if (m != null) {
                            // Prefer the exact call using o?.userId (self-check)
                            string yVar = m.Groups[3].Value;
                            return new JsEdit[] { c.ReplaceInWindow(@"(" + Ident + @")\((" + Ident + @")\?\.get\((" + Ident + @")\?\.userId\)\?\?\[\]\)", idx, 20, 60,
                                delegate(Match x) { return x.Groups[1].Value + "([...(" + x.Groups[2].Value + "?.get(" + yVar + "?.userId)??[]),..." + yVar + "?.userId===o?.userId?[" + SynthRoleChat + "]:[]])"; }) };
                        }
                        idx = c.IndexOf("?.get(", idx + 1);
                    }
                    return null;
                }),

            new PatchDef("badgechat2","Premium badge in chat preview","Adds the same premium badge to the pending message preview before you send a chat message. This keeps the flair consistent in the chat composer.",
                null, new string[] { "authorBadge:" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("authorBadge:", 0);
                    while (idx >= 0) {
                        Match m = c.FindInWindow(@"authorBadge:(" + Ident + @")\((" + Ident + @")\.get\((" + Ident + @")\?\.userId\)\?\?\[\]\)", idx, 0, 80);
                        if (m != null) return new JsEdit[] { c.ReplaceInWindow(@"authorBadge:(" + Ident + @")\((" + Ident + @")\.get\((" + Ident + @")\?\.userId\)\?\?\[\]\)", idx, 0, 80,
                            delegate(Match x) { return "authorBadge:" + x.Groups[1].Value + "([...(" + x.Groups[2].Value + ".get(" + x.Groups[3].Value + "?.userId)??[])," + SynthRoleChat + "])"; }) };
                        idx = c.IndexOf("authorBadge:", idx + 1);
                    }
                    return null;
                }),

            new PatchDef("badgehub","Premium badge on premium hub","Adds premium badge artwork to the header of the Premium hub. Without this the hub header looks empty if your account has no premium role.",
                new string[] { "chunks/renderer-Premium.js" }, new string[] { "DqWWsLN9b" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("DqWWsLN9b", 0);
                    if (idx < 0) return null;
                    return new JsEdit[] { c.ReplaceInWindow(@"(" + Ident + @")=(" + Ident + @")\?\.roles\?\2\.roles\.find\((" + Ident + @")=>\3\.id===""DqWWsLN9b""\):null", idx, 60, 40,
                        delegate(Match m) { return m.Groups[1].Value + "=" + m.Groups[2].Value + "?.roles?" + m.Groups[2].Value + ".roles.find(" + m.Groups[3].Value + "=>" + m.Groups[3].Value + ".id===\"DqWWsLN9b\")??{id:\"DqWWsLN9b\",name:\"Premium Subscriber\",icon:\"" + PremiumIcon + "\",hoverIcon:\"" + PremiumBig + "\",badgeLevelName:\"Premium\",badgeRunStartedAt:1700000000000}:null"; }) };
                }),

            new PatchDef("no605","Upload as private instead of cloud","Rewrites upload privacy requests that ask for cloud or library storage (3 or 4) to Private (2). Medal's server refuses the old cloud backup tier for free accounts with error 605, while it accepts Private. This keeps auto uploads and cloud sync from failing.",
                new string[] { "main.min.js" }, new string[] { ".EPHEMERAL" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf(".privacy=", 0);
                    while (idx >= 0) {
                        Match m = c.FindInWindow(@"(" + Ident + @")\.privacy=(" + Ident + @")\(\1\.privacy\);const (" + Ident + @")=\2\((" + Ident + @")\.EPHEMERAL\)", idx, 10, 90);
                        if (m != null) return new JsEdit[] { c.ReplaceInWindow(@"(" + Ident + @")\.privacy=(" + Ident + @")\(\1\.privacy\);const (" + Ident + @")=\2\((" + Ident + @")\.EPHEMERAL\)", idx, 10, 90,
                            delegate(Match x) { return x.Groups[1].Value + ".privacy=(p=>p===3||p===4?2:p)(" + x.Groups[2].Value + "(" + x.Groups[1].Value + ".privacy));const " + x.Groups[3].Value + "=" + x.Groups[2].Value + "(" + x.Groups[4].Value + ".EPHEMERAL)"; }) };
                        idx = c.IndexOf(".privacy=", idx + 1);
                    }
                    return null;
                }, false, true),

            new PatchDef("cloudbutton","Sync button uploads private","Changes the per clip Sync to Cloud button to upload as Private (2) instead of Cloud Backup (4). The button still works without hitting the refused premium tier, and the clip lands in your Uploaded library.",
                null, new string[] { "uploaded new content for cloud sync" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("uploaded new content for cloud sync", 0);
                    if (idx < 0) return null;
                    return new JsEdit[] { c.ReplaceInWindow(@"!([A-Za-z_$][\w$]*)&&([A-Za-z_$][\w$]*)\?\(await MedalIPC\.enqueueUpload\(([A-Za-z_$][\w$]*),\{privacy:([A-Za-z_$][\w$]*)\.CLOUD_BACKUP,priority:!0\}\),await ([A-Za-z_$][\w$]*)\(\[\3\],1,\{\},([A-Za-z_$][\w$]*)\),console\.log\(""uploaded new content for cloud sync""\)\):\(await ([A-Za-z_$][\w$]*)\(\4\.CLOUD_BACKUP\),console\.log\(""set existing content for cloud sync""\)\)", idx, 220, 120,
                        delegate(Match m) {
                            string en = m.Groups[4].Value;
                            return m.Value.Replace(en + ".CLOUD_BACKUP", en + ".PRIVATE");
                        }) };
                }, false, true),

            new PatchDef("cloudsync","Cloud sync uploads private","Changes the Library Cloud Sync engine to enqueue uploads with Private (2) privacy. This is the background batch uploader, so it needs the same privacy change as the single clip button.",
                new string[] { "main.min.js" }, new string[] { ".CLOUD_BACKUP})" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf(".CLOUD_BACKUP})", 0);
                    while (idx >= 0) {
                        Match m = c.FindInWindow(@"(" + Ident + @")\(([A-Za-z_$][\w$]*),\{privacy:(" + Ident + @")\.CLOUD_BACKUP\}\)", idx, 50, 20);
                        if (m != null) return new JsEdit[] { c.ReplaceInWindow(@"(" + Ident + @")\(([A-Za-z_$][\w$]*),\{privacy:(" + Ident + @")\.CLOUD_BACKUP\}\)", idx, 50, 20,
                            delegate(Match x) { return x.Groups[1].Value + "(" + x.Groups[2].Value + ",{privacy:" + x.Groups[3].Value + ".PRIVATE})"; }) };
                        idx = c.IndexOf(".CLOUD_BACKUP})", idx + 1);
                    }
                    return null;
                }, false, true),

            new PatchDef("cloudsyncquery","Skip already private clips in cloud sync","Updates the eligibility query used by Library Cloud Sync to treat already Private clips as synced. Without this, every sync pass would pick the same private clips again and re-upload them.",
                new string[] { "main.min.js" }, new string[] { "NOT IN ${" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("NOT IN ${", 0);
                    if (idx < 0) return null;
                    Match varM = c.FindInWindow(@"NOT IN \$\{(" + Ident + @")\}", idx, 0, 30);
                    if (varM == null) throw new Exception("could not find NOT IN variable");
                    string v = varM.Groups[1].Value;
                    int defIdx = c.LastIndexOf(v + "=`(${", idx);
                    if (defIdx < 0) throw new Exception("could not find definition of " + v);
                    return new JsEdit[] { c.ReplaceInWindow(Regex.Escape(v) + @"=`\(\$\{(" + Ident + @")\.PUBLIC\}, \$\{\1\.UNLISTED\}, \$\{\1\.CLOUD_BACKUP\}\)`", defIdx, 0, 80,
                        delegate(Match m) { string e = m.Groups[1].Value; return v + "=`(${" + e + ".PUBLIC}, ${" + e + ".UNLISTED}, ${" + e + ".PRIVATE})`"; }) };
                }, false, true),

            new PatchDef("freeupspace","Free up space after private upload","Makes the Free-up Space trigger run after a Private (2) upload as well as a Cloud Backup (4) upload. After the upload succeeds, Medal runs its local file retention pass on the clip.",
                new string[] { "main.min.js" }, new string[] { "FreeUpSpace)&&" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("FreeUpSpace)&&", 0);
                    if (idx < 0) return null;
                    return new JsEdit[] { c.ReplaceInWindow(@"(" + Ident + @")===(" + Ident + @")\.CLOUD_BACKUP(&&!\(" + Ident + @"\.recorder\?\.clipType===""session"")", idx, 40, 160,
                        delegate(Match m) { string e = m.Groups[2].Value; return m.Groups[1].Value + "===(" + e + ".CLOUD_BACKUP||" + e + ".PRIVATE)" + m.Groups[3].Value; }) };
                }, false, true),

            new PatchDef("freeupspaceretention","Count private uploads for cleanup","Extends the Free-up Space retention query to include Private (2) uploads. The retention pass can then count those clips against the 5 GB local budget and remove the oldest local video files once you go over it.",
                new string[] { "main.min.js" }, new string[] { "remoteContent.privacy') = ${" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("remoteContent.privacy') = ${", 0);
                    while (idx >= 0) {
                        Match hit = c.FindInWindow(@"json_extract\(metadata, '\$\.remoteContent\.privacy'\) = \$\{(" + Ident + @")\.CLOUD_BACKUP\}", idx, 120, 60);
                        if (hit != null) return new JsEdit[] { c.ReplaceInWindow(@"json_extract\(metadata, '\$\.remoteContent\.privacy'\) = \$\{(" + Ident + @")\.CLOUD_BACKUP\}", idx, 120, 60,
                            delegate(Match m) { string e = m.Groups[1].Value; return "json_extract(metadata, '$.remoteContent.privacy') IN (${" + e + ".CLOUD_BACKUP}, ${" + e + ".PRIVATE})"; }) };
                        idx = c.IndexOf("remoteContent.privacy') = ${", idx + 1);
                    }
                    return null;
                }, false, true),

            new PatchDef("freeupspaceunlock","Allow free up space setting","Allows the Free-up Space setting to be switched on without a server side Premium check in the main process. Combined with the two retention patches, the setting works on Private uploads.",
                new string[] { "main.min.js" }, new string[] { "PREMIUM_TIER_1}" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("async function ", 0);
                    while (idx >= 0) {
                        Match m = c.FindInWindow(@"async function (" + Ident + @")\(\)\{return\(await (" + Ident + @")\(""User"",null\)\)\?\." + Ident + @"===(" + Ident + @")\.PREMIUM_TIER_1\}", idx, 0, 160);
                        if (m != null) {
                            string fn = m.Groups[1].Value;
                            return new JsEdit[] { c.ReplaceInWindow(@"async function " + fn + @"\(\)\{return\(await " + Ident + @"\(""User"",null\)\)\?\." + Ident + @"===" + Ident + @"\.PREMIUM_TIER_1\}", idx, 0, 160,
                                delegate(Match x) { return "async function " + fn + "(){return!0}"; }) };
                        }
                        idx = c.IndexOf("async function ", idx + 1);
                    }
                    return null;
                }, false, true),

            new PatchDef("uploadedgroup","Add Uploaded to sidebar","Adds an Uploaded entry to the library sidebar under Collections. It gives you a dedicated place to find clips that are stored on your Medal account.",
                null, new string[] { "\"/library/favorites\"", "\"star-filled\"" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("path:\"/library/favorites\",icon:\"star-filled\"", 0);
                    if (idx < 0) return null;
                    return new JsEdit[] { c.ReplaceInWindow(@"\{kind:""route"",path:""/library/favorites"",icon:""star-filled"",label:\(0,(" + Ident + @")\.jsx\)\((" + Ident + @"),\{id:""favorites"",defaultMessage:\[\{type:0,value:""Favorites""\}\]\}\),isAccountRequired:!0\},", idx, 30, 220,
                        delegate(Match m) {
                            string e = m.Groups[1].Value, l = m.Groups[2].Value;
                            return m.Value + "{kind:\"route\",path:\"/library/uploaded\",icon:\"cloud-filled\",label:(0," + e + ".jsx)(" + l + ",{id:\"uploaded\",defaultMessage:[{type:0,value:\"Uploaded\"}]}),isAccountRequired:!0},";
                        }) };
                }),

            new PatchDef("uploadedroute","Show uploaded clips in Uploaded","Wires the Uploaded sidebar entry to the shared library list and filters it to clips held on Medal. The filter includes Private uploads and the unlisted or ephemeral states that Copy Link produces, so sharing a clip does not make it vanish.",
                null, new string[] { "matchMetadata:{isFavorited:1}" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("matchMetadata:{isFavorited:1}", 0);
                    if (idx < 0) return null;
                    return new JsEdit[] { c.ReplaceInWindow(@"\{path:""/library/favorites"",lazy:(" + Ident + @")\(([A-Za-z_$][\w$]*),\{baseGetContentsOptions:\{matchMetadata:\{isFavorited:1\}\},EmptyState:(" + Ident + @")\},""/library/favorites""\)\},", idx, 80, 90,
                        delegate(Match m) {
                            return m.Value + "{path:\"/library/uploaded\",lazy:" + m.Groups[1].Value + "(" + m.Groups[2].Value + ",{baseGetContentsOptions:{matchMetadata:{remoteContent:{privacy:[1,2,5]}}},EmptyState:" + m.Groups[3].Value + "},\"/library/uploaded\")},";
                        }) };
                }),

            new PatchDef("capsdata","Fix capabilities in cached data","Applies the same capability flags to the raw RTK Query data cache. Some parts of the library such as ad placement read the cached server response directly instead of calling the capabilities hook, so this keeps both in sync.",
                null, new string[] { "getCapabilities:" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("getCapabilities:", 0);
                    while (idx >= 0) {
                        Match m = c.FindInWindow(@"getCapabilities:(" + Ident + @")\.query\(\{query:\(\)=>""capabilities"",providesTags:\[""Capabilities""\]\}\)", idx, 0, 120);
                        if (m != null) return new JsEdit[] { c.ReplaceInWindow(@"getCapabilities:(" + Ident + @")\.query\(\{query:\(\)=>""capabilities"",providesTags:\[""Capabilities""\]\}\)", idx, 0, 120,
                            delegate(Match x) { return "getCapabilities:" + x.Groups[1].Value + ".query({query:()=>\"capabilities\",transformResponse:e=>({...e," + AllCaps + "}),providesTags:[\"Capabilities\"]})"; }) };
                        idx = c.IndexOf("getCapabilities:", idx + 1);
                    }
                    return null;
                }),

            new PatchDef("audienceselect","Audience picker on every post","Always renders the audience selector in the post dialog. Normally it only appears for project clips, so this lets you choose the audience for any clip.",
                null, new string[] { "clip-audience-link-only", "onValueChange:" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("clip-audience-link-only", 0);
                    while (idx >= 0) {
                        Match m = c.FindInWindow(@"return " + Ident + @"\(" + Ident + @"," + Ident + @"\)\?\(0,(" + Ident + @")\.jsxs\)\((" + Ident + @"),\{", idx, 0, 500);
                        if (m != null) return new JsEdit[] { c.ReplaceInWindow(@"return " + Ident + @"\(" + Ident + @"," + Ident + @"\)\?\(0,(" + Ident + @")\.jsxs\)\((" + Ident + @"),\{", idx, 0, 500,
                            delegate(Match x) { return "return!0?(0," + x.Groups[1].Value + ".jsxs)(" + x.Groups[2].Value + ",{"; }) };
                        idx = c.IndexOf("clip-audience-link-only", idx + 1);
                    }
                    return null;
                }),

            new PatchDef("clipprivate","Private option on clip page","Adds a Private option to the audience picker on the clip page. You can set an existing clip's audience to Private from that picker.",
                null, new string[] { "clip-audience-link-only", "size:16" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("id:\"clip-audience-link-only\"", 0);
                    while (idx >= 0) {
                        Match m = c.FindInWindow(@"\{value:String\((" + Ident + @")\.UNLISTED\),label:\(0,(" + Ident + @")\.jsxs\)\(""span"",\{className:""flex items-center gap-2"",children:\[\(0,\2\.jsx\)\((" + Ident + @"),\{shape:""link"",size:16\}\),\(0,\2\.jsx\)\((" + Ident + @"),\{id:""clip-audience-link-only"",defaultMessage:\[\{type:0,value:""Link Only""\}\]\}\)\]\}\)\}", idx, 180, 120);
                        if (m != null) return new JsEdit[] { c.ReplaceInWindow(@"\{value:String\((" + Ident + @")\.UNLISTED\),label:\(0,(" + Ident + @")\.jsxs\)\(""span"",\{className:""flex items-center gap-2"",children:\[\(0,\2\.jsx\)\((" + Ident + @"),\{shape:""link"",size:16\}\),\(0,\2\.jsx\)\((" + Ident + @"),\{id:""clip-audience-link-only"",defaultMessage:\[\{type:0,value:""Link Only""\}\]\}\)\]\}\)\}", idx, 180, 120,
                            delegate(Match x) {
                                string en = x.Groups[1].Value, e = x.Groups[2].Value, icon = x.Groups[3].Value, msg = x.Groups[4].Value;
                                return x.Value + ",{value:String(" + en + ".PRIVATE),label:(0," + e + ".jsxs)(\"span\",{className:\"flex items-center gap-2\",children:[(0," + e + ".jsx)(" + icon + ",{shape:\"lock\",size:16}),(0," + e + ".jsx)(" + msg + ",{id:\"private\",defaultMessage:[{type:0,value:\"Private\"}]})]})}";
                            }) };
                        idx = c.IndexOf("id:\"clip-audience-link-only\"", idx + 1);
                    }
                    return null;
                }),

            new PatchDef("permalinks","Permanent links on Copy Link","Changes the privacy chosen when Copy Link creates a new link from Ephemeral to Unlisted. Ephemeral links carry an archivedAt expiry, while Unlisted links stay live until you delete the clip or change its audience.",
                null, new string[] { "first-use-and-sharing-overhaul", ".UNLISTED:" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("first-use-and-sharing-overhaul", 0);
                    while (idx >= 0) {
                        Match m = c.FindInWindow(@"function (" + Ident + @")\(([A-Za-z_$][\w$]*)\)\{return " + Ident + @"\.getLdFlag\(""first-use-and-sharing-overhaul"",!1\)===!0&&!(" + Ident + @")\(\2\)\?(" + Ident + @")\.UNLISTED:\4\.EPHEMERAL\}", idx, 120, 120);
                        if (m != null) return new JsEdit[] { c.ReplaceInWindow(@"function (" + Ident + @")\(([A-Za-z_$][\w$]*)\)\{return " + Ident + @"\.getLdFlag\(""first-use-and-sharing-overhaul"",!1\)===!0&&!(" + Ident + @")\(\2\)\?(" + Ident + @")\.UNLISTED:\4\.EPHEMERAL\}", idx, 120, 120,
                            delegate(Match x) { _lastLinkPrivacyFn = x.Groups[1].Value; _lastPrivacyEnum = x.Groups[4].Value; return "function " + x.Groups[1].Value + "(" + x.Groups[2].Value + "){return " + x.Groups[3].Value + "(" + x.Groups[2].Value + ")?" + x.Groups[4].Value + ".EPHEMERAL:" + x.Groups[4].Value + ".UNLISTED}"; }) };
                        idx = c.IndexOf("first-use-and-sharing-overhaul", idx + 1);
                    }
                    return null;
                }),

            new PatchDef("permalinks2","Permanent links from card menu","Makes the library card Copy Link re-upload request the permanent link privacy instead of hardcoded Ephemeral. This covers clips that need a fresh upload before a share URL exists.",
                null, new string[] { "contentShareUrl", ".enqueueUpload(" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("contentShareUrl", 0);
                    while (idx >= 0) {
                        Match m = c.FindInWindow(@"await " + Ident + @"\.enqueueUpload\(" + Ident + @",\{privacy:" + Ident + @"\.EPHEMERAL,priority:!0\}\)", idx, 180, 20);
                        if (m != null) {
                            string fn = FindLinkPrivacyFn(c);
                            if (fn == null) throw new Exception("could not find link privacy helper function");
                            return new JsEdit[] { c.ReplaceInWindow(@"await (" + Ident + @")\.enqueueUpload\((" + Ident + @"),\{privacy:" + Ident + @"\.EPHEMERAL,priority:!0\}\)", idx, 180, 20,
                                delegate(Match x) { return "await " + x.Groups[1].Value + ".enqueueUpload(" + x.Groups[2].Value + ",{privacy:" + fn + "(e),priority:!0})"; }) };
                        }
                        idx = c.IndexOf("contentShareUrl", idx + 1);
                    }
                    return null;
                }),

            new PatchDef("permalinks3","Permanent links from preview","Applies the same permanent link privacy to the Copy Link button inside the preview modal. Both entry points now create the same kind of link.",
                null, new string[] { "destination:\"copy-link\"", ".enqueueUpload(" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("destination:\"copy-link\"", 0);
                    while (idx >= 0) {
                        Match m = c.FindInWindow(@"await (" + Ident + @")\.enqueueUpload\((" + Ident + @"),\{priority:!0\}\),await (" + Ident + @")\(([A-Za-z_$][\w$]*)\((" + Ident + @")\?\?"""",(" + Ident + @")\)\)", idx, 160, 20);
                        if (m != null) {
                            string fn = FindLinkPrivacyFn(c);
                            if (fn == null) throw new Exception("could not find link privacy helper function");
                            return new JsEdit[] { c.ReplaceInWindow(@"await (" + Ident + @")\.enqueueUpload\((" + Ident + @"),\{priority:!0\}\),await (" + Ident + @")\(([A-Za-z_$][\w$]*)\((" + Ident + @")\?\?"""",(" + Ident + @")\)\)", idx, 160, 20,
                                delegate(Match x) { return "await " + x.Groups[1].Value + ".enqueueUpload(" + x.Groups[2].Value + ",{privacy:" + fn + "(e),priority:!0}),await " + x.Groups[3].Value + "(" + x.Groups[4].Value + "(" + x.Groups[5].Value + "??\"\"," + x.Groups[6].Value + "))"; }) };
                        }
                        idx = c.IndexOf("destination:\"copy-link\"", idx + 1);
                    }
                    return null;
                }),

            new PatchDef("hidecardsync","Hide sync icon after upload","Hides the cloud sync icon on a library card once that clip has a remote upload. The icon is only useful for local clips that have not been uploaded yet.",
                null, new string[] { "library-card-button-sync", "uploadProgress:" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("library-card-button-sync", 0);
                    if (idx < 0) return null;
                    Match up = c.FindInWindow(@"(" + Ident + @")\(" + Ident + @"\)\|\|" + Ident + @"\?", idx, 800, 0);
                    string uploadedExpr = null;
                    if (up != null) {
                        int mIdx = c.LastIndexOf("children:", idx);
                        Match up2 = c.FindInWindow(@"(" + Ident + @"\(" + Ident + @"\))\|\|", mIdx, 30, 40);
                        if (up2 != null) uploadedExpr = up2.Groups[1].Value;
                    }
                    if (uploadedExpr == null) {
                        int copyIdx = c.LastIndexOf("link-copied", idx);
                        if (copyIdx >= 0) {
                            Match up3 = c.FindInWindow(@"(" + Ident + @"\(" + Ident + @"\))\|\|", copyIdx, 320, 0);
                            if (up3 != null) uploadedExpr = up3.Groups[1].Value;
                        }
                    }
                    if (uploadedExpr == null) throw new Exception("could not find uploaded check expression");
                    return new JsEdit[] { c.ReplaceInWindow(@"(uploadProgress:" + Ident + @"\}\):)(" + Ident + @"&&!" + Ident + @")(\?\(0," + Ident + @"\.jsxs\)\(" + Ident + @",\{open:" + Ident + @",onOpenChange:" + Ident + @",)", idx, 160, 0,
                        delegate(Match m) { return m.Groups[1].Value + m.Groups[2].Value + "&&!" + uploadedExpr + m.Groups[3].Value; }) };
                }),

            new PatchDef("hidecardsync2","Hide sync row in card menu","Hides the Sync to Cloud row in the classic card context menu after the clip is uploaded. The check is added to the menu condition so the menu never references an uninitialized variable.",
                null, new string[] { "sync-to-cloud", "clipType===\"session\"" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("id:\"sync-to-cloud\"", 0);
                    if (idx < 0) return null;
                    int fnStart = c.LastIndexOf("clipType===\"session\"", idx);
                    if (fnStart < 0 || idx - fnStart > 5000) return null;
                    Match seM = c.FindInWindow(@"(" + Ident + @")=(" + Ident + @"\(" + Ident + @"\))," + Ident + @"=" + Ident + @"\.remoteContent\?\.privacy===", fnStart, 0, 240);
                    if (seM == null) return null;
                    string check = seM.Groups[2].Value;
                    Match cond = c.FindInWindow(@"\(" + Ident + @"\.size>0\?" + Ident + @"\.length:(" + Ident + @")\)\?", idx, 2500, 10);
                    if (cond == null) return null;
                    return new JsEdit[] { c.ReplaceInWindow(@"\(" + Ident + @"\.size>0\?" + Ident + @"\.length:(" + Ident + @")\)\?", idx, 2500, 10,
                        delegate(Match m) { return m.Value.Substring(0, m.Value.Length - 2) + "&&!" + check + ")?"; }) };
                }),

            new PatchDef("hidecardsync3","Hide sync row in share menu","Hides the Sync to Cloud row in the newer sharing card context menu after the clip is uploaded. Both context menu variants behave the same way.",
                null, new string[] { ".current.length>0:" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf(".current.length>0:", 0);
                    while (idx >= 0) {
                        Match m = c.FindInWindow(@"(" + Ident + @")=(" + Ident + @"\?" + Ident + @"\.current\.length>0:)(" + Ident + @"\(" + Ident + @"\))", idx, 25, 30);
                        if (m != null) {
                            Match upM = c.FindInWindow(@"(" + Ident + @")=" + Ident + @"\(" + Ident + @"\)," + Ident + @"=" + Ident + @"\(" + Ident + @"\)&&!", idx, 420, 0);
                            if (upM == null) throw new Exception("could not find uploaded variable");
                            string upVar = upM.Groups[1].Value;
                            return new JsEdit[] { c.ReplaceInWindow(@"(" + Ident + @")=(" + Ident + @"\?" + Ident + @"\.current\.length>0:)(" + Ident + @"\(" + Ident + @"\))", idx, 25, 30,
                                delegate(Match x) { return x.Groups[1].Value + "=" + x.Groups[2].Value + x.Groups[3].Value + "&&!" + upVar; }) };
                        }
                        idx = c.IndexOf(".current.length>0:", idx + 1);
                    }
                    return null;
                }),

            new PatchDef("hidebackupnow","Hide idle Back up now","Removes the idle Back up now button from the library sidebar. The backup progress row still appears while a backup is running or after it finishes.",
                null, new string[] { "library-backup-running", "library-backup-now" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("library-backup-running", 0);
                    if (idx < 0) return null;
                    return new JsEdit[] { c.ReplaceInWindow(@"\(" + Ident + @"\|\|(" + Ident + @"\|\|" + Ident + @")\)&&\(0,(" + Ident + @")\.jsxs\)\((" + Ident + @"),\{", idx, 0, 1500,
                        delegate(Match m) { return "(" + m.Groups[1].Value + ")&&(0," + m.Groups[2].Value + ".jsxs)(" + m.Groups[3].Value + ",{"; }) };
                }),

            new PatchDef("upgradelink","Upgrade old links when copied","Upgrades a clip's existing expiring link to a permanent Unlisted one when you click Copy Link again. The countdown disappears and the same share URL keeps working.",
                null, new string[] { "\"privacy change\"" },
                delegate(JsCursor c) {
                    int idx = c.IndexOf("\"privacy change\"", 0);
                    while (idx >= 0) {
                        Match brM = c.FindInWindow(@"\}else\{if\(!(" + Ident + @")&&(" + Ident + @")&&(" + Ident + @")\(([A-Za-z_$][\w$]*)\)\)\{", idx, 140, 0);
                        if (brM != null) {
                            string en = _lastPrivacyEnum;
                            if (string.IsNullOrEmpty(en)) {
                                Match enumM = c.FindInWindow(@"(" + Ident + @")\.EPHEMERAL", idx, 600, 120);
                                if (enumM != null) en = enumM.Groups[1].Value;
                            }
                            if (string.IsNullOrEmpty(en)) throw new Exception("could not find privacy enum");
                            return new JsEdit[] { c.ReplaceInWindow(@"\}else\{if\(!(" + Ident + @")&&(" + Ident + @")&&(" + Ident + @")\(([A-Za-z_$][\w$]*)\)\)\{", idx, 140, 0,
                                delegate(Match m) { return "}else{if(" + m.Groups[2].Value + "&&(" + m.Groups[3].Value + "(" + m.Groups[4].Value + ")||" + m.Groups[4].Value + ".metadata?.remoteContent?.privacy===" + en + ".EPHEMERAL)){"; }) };
                        }
                        idx = c.IndexOf("\"privacy change\"", idx + 1);
                    }
                    return null;
                }),
        };

        static bool IsSearchableJs(string path)
        {
            if (!path.EndsWith(".js", StringComparison.OrdinalIgnoreCase)) return false;
            if (path.StartsWith("node_modules/", StringComparison.OrdinalIgnoreCase)) return false;
            if (LocaleChunkRe.IsMatch(path)) return false;
            return path == "main.min.js" || path == "renderer.min.js" || path.StartsWith("chunks/renderer-", StringComparison.OrdinalIgnoreCase);
        }

        static bool ContainsAll(string text, string[] hints)
        {
            if (hints == null) return true;
            foreach (string h in hints) if (text.IndexOf(h, StringComparison.Ordinal) < 0) return false;
            return true;
        }

        public static Dictionary<string, byte[]> BuildPatchedContents(AsarArchive arc, List<PatchDef> selected, Action<string, string> log)
        {
            _lastLinkPrivacyFn = null;
            _lastPrivacyEnum = null;
            Dictionary<string, byte[]> cache = new Dictionary<string, byte[]>();
            Dictionary<string, string> textCache = new Dictionary<string, string>();
            Dictionary<string, AsarFile> byPath = new Dictionary<string, AsarFile>(StringComparer.Ordinal);
            List<string> allJsPaths = new List<string>();
            foreach (AsarFile f in arc.Files)
            {
                byPath[f.Path] = f;
                if (IsSearchableJs(f.Path)) allJsPaths.Add(f.Path);
            }

            foreach (PatchDef p in selected)
            {
                // Search hinted files first, then fall back to scanning all renderer/main JS bundles
                List<string> order = new List<string>();
                if (p.FileHints != null)
                {
                    foreach (string h in p.FileHints)
                        if (byPath.ContainsKey(h)) order.Add(h);
                }
                foreach (string path in allJsPaths)
                    if (!order.Contains(path)) order.Add(path);

                string matchedPath = null;
                JsEdit[] matchedEdits = null;
                foreach (string path in order)
                {
                    string text;
                    if (!textCache.TryGetValue(path, out text))
                    {
                        byte[] raw = arc.GetContent(byPath[path]);
                        if (raw == null) continue;
                        text = Encoding.UTF8.GetString(raw);
                        textCache[path] = text;
                    }
                    if (!ContainsAll(text, p.SearchHints)) continue;
                    JsEdit[] edits;
                    try { edits = p.Locate(new JsCursor(text)); }
                    catch (Exception ex) { throw new Exception("[" + p.Name + "] in " + path + ": " + ex.Message); }
                    if (edits != null && edits.Length > 0)
                    {
                        matchedPath = path;
                        matchedEdits = edits;
                        break;
                    }
                }

                if (matchedPath == null || matchedEdits == null)
                    throw new Exception("pattern for '" + p.Name + "' not found in any JS bundle — Medal version mismatch, aborting");

                // Apply edits highest offset first so earlier offsets stay valid
                Array.Sort(matchedEdits, delegate(JsEdit a, JsEdit b) { return b.Start.CompareTo(a.Start); });
                string updated = textCache[matchedPath];
                foreach (JsEdit ed in matchedEdits) updated = ed.ApplyTo(updated);
                textCache[matchedPath] = updated;
                cache[matchedPath] = Encoding.UTF8.GetBytes(updated);
                if (log != null) log("Success", p.Name + " applied (" + matchedPath + ").");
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
