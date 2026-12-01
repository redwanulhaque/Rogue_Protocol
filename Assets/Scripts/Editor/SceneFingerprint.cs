using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace RogueProtocol.EditorTools
{
    /// <summary>
    /// Lets "Generate Menu Scenes" rebuild only the scenes whose inputs changed. A scene's fingerprint covers:
    ///  - its code: its Build method in MenuSceneGenerator plus every generator method, field, table and nested class
    ///    it uses (followed through), and the editor scripts / SceneNames those mention (e.g. FighterTuning). Gameplay
    ///    scripts are not included: changing how a component behaves doesn't need the scene rebuilt (after adding or
    ///    renaming a component's saved field, use Regenerate Single Scene or Force Rebuild All);
    ///  - every asset the saved scene uses (AssetDatabase.GetDependencies: sprites, frames, sounds, fonts,
    ///    materials) with its .meta (import settings);
    ///  - the side inputs the generator read while building it (JSON layouts, optional files it looked for, the
    ///    frame folders it listed), recorded through <see cref="Read"/>, <see cref="Exists"/> and <see cref="Folder"/>.
    /// Fingerprints are kept in Assets/Scenes/.scene-fingerprints.json (a dot file: Unity ignores it, git keeps it,
    /// so teammates share it). Files are compared by content, so it works the same on every computer.
    /// </summary>
    public static class SceneFingerprint
    {
        private const string StorePath = "Assets/Scenes/.scene-fingerprints.json";
        private const string GeneratorPath = "Assets/Scripts/Editor/MenuSceneGenerator.cs";
        private const int Version = 1;                    // bump to make every scene rebuild once

        [System.Serializable]
        private class Entry
        {
            public string scene;
            public string hash;
            public List<string> inputs = new List<string>();
            // Details for explaining a rebuild (not part of the check itself): the code's hash and each input's stamp.
            public string codeHash;
            public List<string> stamps = new List<string>();
        }

        [System.Serializable]
        private class Store
        {
            public int version = Version;
            public List<Entry> scenes = new List<Entry>();
        }

        // ---------- side inputs recorded while a scene is built ----------

        private static HashSet<string> _recording;

        /// <summary>Start recording the side inputs of the scene about to be built.</summary>
        public static void BeginBuild() => _recording = new HashSet<string>();

        /// <summary>Reads a text input (e.g. a JSON layout), recording it.</summary>
        public static string Read(string path)
        {
            _recording?.Add("file:" + path);
            return File.ReadAllText(path);
        }

        /// <summary>Checks for an optional input, recording it (so it appearing later counts as a change).</summary>
        public static bool Exists(string path)
        {
            _recording?.Add("file:" + path);
            return File.Exists(path);
        }

        /// <summary>Records a folder whose file list the build depends on (e.g. a fighter's frames).</summary>
        public static void Folder(string folder) => _recording?.Add("folder:" + folder);

        /// <summary>Records another scene the build wrote (e.g. a fighter's training kit): its file and everything it
        /// uses count toward this scene's fingerprint, and it going missing makes this scene need a rebuild.</summary>
        public static void AlsoScene(string scenePath) => _recording?.Add("scene:" + scenePath);

        // ---------- checking and recording ----------

        /// <summary>True if the scene exists and nothing it was built from has changed since.</summary>
        public static bool IsUpToDate(string sceneName, string scenePath, string buildMethod)
        {
            if (!File.Exists(scenePath)) return false;
            var store = Load();
            if (store.version != Version) return false;
            var entry = store.scenes.FirstOrDefault(e => e.scene == sceneName);
            return entry != null && entry.hash == Compute(buildMethod, entry.inputs);
        }

        /// <summary>
        /// Why a scene needs rebuilding, in plain words (empty when it's up to date): not generated yet, its code
        /// changed, or which of its files changed / appeared / went missing.
        /// </summary>
        public static List<string> Explain(string sceneName, string scenePath, string buildMethod)
        {
            var reasons = new List<string>();
            if (!File.Exists(scenePath)) { reasons.Add("Not generated yet."); return reasons; }
            var store = Load();
            var entry = store.version == Version ? store.scenes.FirstOrDefault(e => e.scene == sceneName) : null;
            if (entry == null) { reasons.Add("No build record yet (it was made before change tracking): rebuild once."); return reasons; }
            if (entry.hash == Compute(buildMethod, entry.inputs)) return reasons;
            if (string.IsNullOrEmpty(entry.codeHash) || entry.stamps == null || entry.stamps.Count != entry.inputs.Count)
            {
                reasons.Add("Something it's built from changed (rebuild once to see details here next time).");
                return reasons;
            }
            if (Hash(Encoding.UTF8.GetBytes(CodeOf(buildMethod))) != entry.codeHash) reasons.Add("Its code in the scene generator changed.");
            for (int i = 0; i < entry.inputs.Count; i++)
            {
                string input = entry.inputs[i], now = Stamp(input);
                if (now == entry.stamps[i]) continue;
                bool folder = input.StartsWith("folder:");
                string path = folder ? input.Substring(7) : input.Substring(5);
                bool was = !entry.stamps[i].StartsWith("missing"), isNow = !now.StartsWith("missing");
                reasons.Add(folder ? $"Files added or removed in {path}"
                    : !was && isNow ? $"New: {path}"
                    : was && !isNow ? $"Missing: {path}"
                    : $"Changed: {path}");
            }
            if (reasons.Count == 0) reasons.Add("Something it's built from changed.");
            return reasons;
        }

        /// <summary>After building and saving a scene: records what it was built from.</summary>
        public static void Record(string sceneName, string scenePath, string buildMethod)
        {
            var recorded = _recording ?? new HashSet<string>();
            _recording = null;
            var inputs = new SortedSet<string>(recorded.Where(r => !r.StartsWith("scene:")));
            var scenes = new List<string> { scenePath };
            scenes.AddRange(recorded.Where(r => r.StartsWith("scene:")).Select(r => r.Substring(6)));
            foreach (var path in scenes)
            {
                if (path != scenePath) inputs.Add("file:" + path);
                foreach (var dep in AssetDatabase.GetDependencies(path, true))
                    if (dep != scenePath && !dep.StartsWith("Packages/") && !dep.EndsWith(".cs")) inputs.Add("file:" + dep);
            }
            var store = Load();
            if (store.version != Version) store = new Store();
            store.scenes.RemoveAll(e => e.scene == sceneName);
            var list = inputs.ToList();
            store.scenes.Add(new Entry
            {
                scene = sceneName, hash = Compute(buildMethod, list), inputs = list,
                codeHash = Hash(Encoding.UTF8.GetBytes(CodeOf(buildMethod))), stamps = list.Select(Stamp).ToList(),
            });
            store.scenes.Sort((a, b) => string.CompareOrdinal(a.scene, b.scene));
            File.WriteAllText(StorePath, JsonUtility.ToJson(store, true));
        }

        private static Store Load()
        {
            try
            {
                if (File.Exists(StorePath)) return JsonUtility.FromJson<Store>(File.ReadAllText(StorePath)) ?? new Store();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"Couldn't read {StorePath} ({e.Message}); every scene will be rebuilt.");
            }
            return new Store { version = -1 };
        }

        private static string Compute(string buildMethod, List<string> inputs)
        {
            var sb = new StringBuilder();
            sb.Append("v").Append(Version).Append('\n');
            sb.Append(CodeOf(buildMethod)).Append('\n');
            foreach (var input in inputs) sb.Append(input).Append('=').Append(Stamp(input)).Append('\n');
            return Hash(Encoding.UTF8.GetBytes(sb.ToString()));
        }

        // ---------- stamps (content based, so the same on every computer) ----------

        private static string Stamp(string input)
        {
            if (input.StartsWith("folder:"))
            {
                string folder = input.Substring(7);
                if (!Directory.Exists(folder)) return "missing";
                var names = Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                    .Where(p => !p.EndsWith(".meta")).Select(p => p.Replace('\\', '/')).OrderBy(p => p, System.StringComparer.Ordinal);
                return Hash(Encoding.UTF8.GetBytes(string.Join("\n", names)));
            }
            string path = input.StartsWith("file:") ? input.Substring(5) : input;
            return FileStamp(path) + "|" + FileStamp(path + ".meta");
        }

        /// <summary>Size plus a hash of the content (the first 64 KB for big files, which is plenty to tell a
        /// re-rendered or edited image apart, and keeps checking thousands of frames quick).</summary>
        private static string FileStamp(string path)
        {
            if (!File.Exists(path)) return "missing";
            using (var fs = File.OpenRead(path))
            {
                long size = fs.Length;
                var buffer = new byte[(int)System.Math.Min(size, 65536)];
                int read = 0;
                while (read < buffer.Length)
                {
                    int n = fs.Read(buffer, read, buffer.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
                return size + ":" + Hash(buffer);
            }
        }

        private static string Hash(byte[] data)
        {
            using (var sha = SHA1.Create())
                return System.BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
        }

        // ---------- the code a Build method uses ----------

        private static Dictionary<string, List<string>> _members;     // generator member name -> its source text(s)
        private static Dictionary<string, string> _otherScripts;      // class name -> source of its file
        private static string _membersStamp;

        /// <summary>The source of a Build method and everything in the generator it uses, followed through, plus
        /// the other scripts it mentions by name.</summary>
        private static string CodeOf(string buildMethod)
        {
            LoadCode();
            var seen = new HashSet<string>();
            var scripts = new SortedSet<string>(System.StringComparer.Ordinal);
            var queue = new Queue<string>();
            queue.Enqueue(buildMethod);
            var texts = new List<string>();
            while (queue.Count > 0)
            {
                string name = queue.Dequeue();
                if (!seen.Add(name) || !_members.TryGetValue(name, out var bodies)) continue;
                foreach (var body in bodies)
                {
                    texts.Add(body);
                    foreach (Match m in Regex.Matches(body, @"\b[A-Za-z_]\w*\b"))
                    {
                        if (_members.ContainsKey(m.Value)) queue.Enqueue(m.Value);
                        else if (_otherScripts.ContainsKey(m.Value)) scripts.Add(m.Value);
                    }
                }
            }
            texts.Sort(System.StringComparer.Ordinal);
            var sb = new StringBuilder(string.Join("\n", texts));
            foreach (var s in scripts) sb.Append('\n').Append(_otherScripts[s]);
            return sb.ToString();
        }

        private static void LoadCode()
        {
            // Re-read when any script changed (cheap check on file times; contents are what get hashed).
            var files = Directory.GetFiles("Assets/Scripts", "*.cs", SearchOption.AllDirectories);
            string stamp = string.Join("|", files.Select(f => f + File.GetLastWriteTimeUtc(f).Ticks));
            if (_members != null && stamp == _membersStamp) return;
            _membersStamp = stamp;
            _members = SplitMembers(File.ReadAllText(GeneratorPath));
            // Other code that shapes what gets built: the editor scripts (e.g. FighterTuning) and the scene names.
            // Gameplay scripts are left out: changing how a component behaves doesn't need its scene rebuilt.
            _otherScripts = new Dictionary<string, string>();
            foreach (var f in files)
            {
                string path = f.Replace('\\', '/'), name = Path.GetFileNameWithoutExtension(f);
                bool generatorSide = path.StartsWith("Assets/Scripts/Editor/") || path == "Assets/Scripts/Core/SceneNames.cs";
                if (!generatorSide || path == GeneratorPath || name == nameof(SceneFingerprint)) continue;
                _otherScripts[name] = File.ReadAllText(f);
            }
        }

        /// <summary>Splits the generator class into its members (methods, fields, constants, nested types), keyed
        /// by name. Skips strings, characters and comments while counting braces.</summary>
        private static Dictionary<string, List<string>> SplitMembers(string src)
        {
            var result = new Dictionary<string, List<string>>();
            int depth = 0, start = -1, i = 0, parens = 0;
            const int memberDepth = 2;                       // namespace { class { members } }
            while (i < src.Length)
            {
                char c = src[i];
                if (c == '/' && i + 1 < src.Length && src[i + 1] == '/') { i = SkipLine(src, i); continue; }
                if (c == '/' && i + 1 < src.Length && src[i + 1] == '*') { i = SkipBlockComment(src, i); continue; }
                if (c == '"' || c == '\'' || ((c == '$' || c == '@') && i + 1 < src.Length && (src[i + 1] == '"' || src[i + 1] == '$' || src[i + 1] == '@')))
                {
                    if (depth == memberDepth && start < 0) start = i;
                    i = SkipLiteral(src, i);
                    continue;
                }
                if (depth == memberDepth && start < 0 && !char.IsWhiteSpace(c)) start = i;
                if (c == '(') parens++;
                else if (c == ')') parens--;
                else if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == memberDepth && start >= 0)
                    {
                        // A method / nested type body closed, unless more follows (an initializer ends with ';').
                        int j = i + 1;
                        while (j < src.Length && char.IsWhiteSpace(src[j])) j++;
                        if (j >= src.Length || src[j] != ';' && src[j] != ',' && src[j] != ')')
                        {
                            AddMember(result, src.Substring(start, i + 1 - start));
                            start = -1;
                        }
                    }
                }
                else if (c == ';' && depth == memberDepth && parens == 0 && start >= 0)
                {
                    AddMember(result, src.Substring(start, i + 1 - start));
                    start = -1;
                }
                i++;
            }
            return result;
        }

        private static void AddMember(Dictionary<string, List<string>> result, string text)
        {
            string name = MemberName(text);
            if (name == null) return;
            if (!result.TryGetValue(name, out var list)) result[name] = list = new List<string>();
            list.Add(text);
        }

        /// <summary>The declared name of a member. Scanning its head at bracket depth 0: a '=' (not '=>') means a
        /// field / constant (name before it); otherwise the last '(' before the body is the parameter list of a
        /// method (name before it, past any generic &lt;T&gt;); a property or field without an initializer is named
        /// just before its '{' / '=>' / ';'. Nested types: the name after class / struct / enum.</summary>
        private static string MemberName(string text)
        {
            string head = Regex.Replace(text, @"^\s*(\[[^\]]*\]\s*)+", "");        // drop [Attributes]
            int depth = 0, lastParen = -1, stop = head.Length;
            bool field = false;
            for (int i = 0; i < head.Length; i++)
            {
                char c = head[i];
                if (c == '(' || c == '[' || c == '<') { if (depth == 0 && c == '(') lastParen = i; depth++; }
                else if (c == ')' || c == ']' || c == '>')
                {
                    if (c == '>' && i > 0 && head[i - 1] == '=') { stop = i - 1; break; }   // '=>' expression body
                    depth--;
                }
                else if (depth == 0 && (c == '{' || c == ';')) { stop = i; break; }
                else if (depth == 0 && c == '=' && (i + 1 >= head.Length || head[i + 1] != '>')) { stop = i; field = true; break; }
            }
            string before = head.Substring(0, stop);
            var type = Regex.Match(before, @"\b(class|struct|enum|interface)\s+(\w+)");
            if (type.Success) return type.Groups[2].Value;
            if (!field && lastParen >= 0 && lastParen < stop) before = head.Substring(0, lastParen);
            before = Regex.Replace(before, @"<[^<>]*>\s*$", "");               // Method<T>(
            var ids = Regex.Matches(before, @"[A-Za-z_]\w*");
            return ids.Count > 0 ? ids[ids.Count - 1].Value : null;
        }

        private static int SkipLine(string s, int i)
        {
            while (i < s.Length && s[i] != '\n') i++;
            return i;
        }

        private static int SkipBlockComment(string s, int i)
        {
            int end = s.IndexOf("*/", i + 2, System.StringComparison.Ordinal);
            return end < 0 ? s.Length : end + 2;
        }

        /// <summary>Skips a string or char literal starting at i (handles @"verbatim", $"interpolated {with
        /// "nested" strings}" and escapes); returns the index just after it.</summary>
        private static int SkipLiteral(string s, int i)
        {
            bool verbatim = false, interpolated = false;
            while (i < s.Length && (s[i] == '$' || s[i] == '@'))
            {
                if (s[i] == '@') verbatim = true; else interpolated = true;
                i++;
            }
            char quote = s[i];
            i++;
            while (i < s.Length)
            {
                char c = s[i];
                if (!verbatim && c == '\\') { i += 2; continue; }
                if (c == quote)
                {
                    if (verbatim && i + 1 < s.Length && s[i + 1] == quote) { i += 2; continue; }
                    return i + 1;
                }
                if (interpolated && c == '{')
                {
                    if (i + 1 < s.Length && s[i + 1] == '{') { i += 2; continue; }
                    // An expression hole: skip to its matching '}', stepping over nested literals.
                    int depth = 1;
                    i++;
                    while (i < s.Length && depth > 0)
                    {
                        char d = s[i];
                        if (d == '"' || d == '\'' || ((d == '$' || d == '@') && i + 1 < s.Length && (s[i + 1] == '"' || s[i + 1] == '$' || s[i + 1] == '@')))
                        {
                            i = SkipLiteral(s, i);
                            continue;
                        }
                        if (d == '{') depth++;
                        else if (d == '}') depth--;
                        i++;
                    }
                    continue;
                }
                i++;
            }
            return i;
        }
    }
}
