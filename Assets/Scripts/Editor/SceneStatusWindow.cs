using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RogueProtocol.EditorTools
{
    /// <summary>
    /// Rogue Protocol > Scene Status: a panel (docks beside the Inspector) listing the generated scenes and whether
    /// each is up to date, needs rebuilding (with what changed) or hasn't been generated, with a Rebuild button per
    /// scene and one for every changed scene. It re-checks by itself when files in the project change.
    /// </summary>
    public class SceneStatusWindow : EditorWindow
    {
        private class Row
        {
            public string scene, method;
            public List<string> reasons = new List<string>();
            public bool expanded;
            public bool UpToDate => reasons.Count == 0;
            public bool Missing => reasons.Count == 1 && reasons[0] == "Not generated yet.";
        }

        private const int ShownReasons = 8;
        private List<Row> _rows = new List<Row>();
        private bool _dirty = true;
        private double _checkAt;
        private Vector2 _scroll;
        private GUIContent _ok, _warn, _missing;

        [MenuItem("Rogue Protocol/Scene Status", priority = 20)]
        public static void Open()
        {
            var inspector = System.Type.GetType("UnityEditor.InspectorWindow,UnityEditor");
            var window = inspector != null ? GetWindow<SceneStatusWindow>("Scene Status", true, inspector)
                                           : GetWindow<SceneStatusWindow>("Scene Status");
            window.Show();
        }

        private void OnEnable()
        {
            titleContent = new GUIContent("Scene Status", EditorGUIUtility.IconContent("SceneAsset Icon").image);
            _ok = EditorGUIUtility.IconContent("TestPassed");
            _warn = EditorGUIUtility.IconContent("console.warnicon.sml");
            _missing = EditorGUIUtility.IconContent("console.erroricon.sml");
            EditorApplication.projectChanged += MarkDirty;
            MarkDirty();
        }

        private void OnDisable() => EditorApplication.projectChanged -= MarkDirty;
        private void OnFocus() => MarkDirty();

        /// <summary>Re-check soon (after imports settle), not on every repaint: checking reads the scenes' files.</summary>
        private void MarkDirty()
        {
            _dirty = true;
            _checkAt = EditorApplication.timeSinceStartup + 0.75;
        }

        private void Update()
        {
            if (!_dirty || EditorApplication.timeSinceStartup < _checkAt) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            Check();
            Repaint();
        }

        private void Check()
        {
            _dirty = false;
            var expanded = new HashSet<string>(_rows.Where(r => r.expanded).Select(r => r.scene));
            _rows = MenuSceneGenerator.GeneratedScenes.Select(s => new Row
            {
                scene = s.scene,
                method = s.method,
                reasons = SceneFingerprint.Explain(s.scene, MenuSceneGenerator.ScenePath(s.scene), s.method),
                expanded = expanded.Contains(s.scene),
            }).ToList();
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Generated scenes", EditorStyles.boldLabel);
            bool playing = EditorApplication.isPlayingOrWillChangePlaymode;
            if (playing) EditorGUILayout.HelpBox("Stop Play mode to rebuild scenes.", MessageType.Info);
            if (_rows.Count == 0)
            {
                EditorGUILayout.HelpBox("Checking...", MessageType.None);
                return;
            }
            int changed = _rows.Count(r => !r.UpToDate);
            EditorGUILayout.HelpBox(changed == 0 ? "Every scene is up to date."
                : changed == 1 ? "1 scene needs rebuilding." : $"{changed} scenes need rebuilding.",
                changed == 0 ? MessageType.Info : MessageType.Warning);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var row in _rows) DrawRow(row);
            EditorGUILayout.EndScrollView();

            EditorGUILayout.Space(6);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(changed == 0 || playing))
                {
                    if (GUILayout.Button(changed == 0 ? "Rebuild changed" : $"Rebuild changed ({changed})", GUILayout.Height(26)))
                    {
                        EditorApplication.delayCall += () => { MenuSceneGenerator.Generate(); MarkDirty(); };
                    }
                }
                if (GUILayout.Button("Refresh", GUILayout.Width(70), GUILayout.Height(26))) { Check(); }
            }
            EditorGUILayout.Space(4);
        }

        private void DrawRow(Row row)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var icon = row.UpToDate ? _ok : row.Missing ? _missing : _warn;
                    GUILayout.Label(icon, GUILayout.Width(20), GUILayout.Height(18));
                    var label = new GUIContent(row.scene);
                    if (row.UpToDate) GUILayout.Label(label, GUILayout.MinWidth(60));
                    else row.expanded = EditorGUILayout.Foldout(row.expanded, label, true);
                    GUILayout.FlexibleSpace();
                    var status = new GUIStyle(EditorStyles.miniLabel)
                    {
                        normal = { textColor = row.UpToDate ? new Color(0.45f, 0.8f, 0.45f) : row.Missing ? new Color(1f, 0.45f, 0.4f) : new Color(1f, 0.75f, 0.3f) },
                    };
                    GUILayout.Label(row.UpToDate ? "Up to date" : row.Missing ? "Not generated" : "Needs rebuild", status);
                    bool rebuild;
                    using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                        rebuild = GUILayout.Button("Rebuild", EditorStyles.miniButton, GUILayout.Width(58));
                    if (rebuild)
                    {
                        string scene = row.scene;
                        EditorApplication.delayCall += () => { MenuSceneGenerator.RebuildScene(scene); MarkDirty(); };
                    }
                }
                if (!row.UpToDate && row.expanded)
                {
                    foreach (var reason in row.reasons.Take(ShownReasons))
                        EditorGUILayout.LabelField("• " + reason, EditorStyles.wordWrappedMiniLabel);
                    if (row.reasons.Count > ShownReasons)
                        EditorGUILayout.LabelField($"…and {row.reasons.Count - ShownReasons} more", EditorStyles.miniLabel);
                }
            }
        }
    }
}
