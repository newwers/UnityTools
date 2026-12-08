using UnityEditor;
using UnityEngine;

namespace PoolKit.EditorTools
{
    /// <summary>池诊断面板：看空闲/活跃/峰值，手动 Trim 或整体销毁。</summary>
    public sealed class PoolDiagnosticsWindow : EditorWindow
    {
        private Vector2 _scroll;
        private bool _autoRefresh = true;

        [MenuItem("Tools/PoolKit/池诊断面板")]
        private static void Open()
        {
            PoolDiagnosticsWindow window = GetWindow<PoolDiagnosticsWindow>("PoolKit 诊断");
            window.minSize = new Vector2(560f, 300f);
        }

        private void OnEnable()
        {
            EditorApplication.update += OnEditorUpdate;
        }

        private void OnDisable()
        {
            EditorApplication.update -= OnEditorUpdate;
        }

        private void OnEditorUpdate()
        {
            if (_autoRefresh && Application.isPlaying) Repaint();
        }

        private void OnGUI()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            _autoRefresh = GUILayout.Toggle(_autoRefresh, "自动刷新", EditorStyles.toolbarButton, GUILayout.Width(70f));
            GUILayout.FlexibleSpace();

            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                if (GUILayout.Button("Trim 到软上限", EditorStyles.toolbarButton, GUILayout.Width(105f)))
                    Pool.TrimAll(-1);

                if (GUILayout.Button("清空空闲", EditorStyles.toolbarButton, GUILayout.Width(70f)))
                    Pool.TrimAll(0);

                if (GUILayout.Button("全部销毁", EditorStyles.toolbarButton, GUILayout.Width(70f)))
                    Pool.DisposeAll();
            }

            EditorGUILayout.EndHorizontal();

            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("进入运行状态后才会显示池数据。", MessageType.Info);
                return;
            }

            DrawHeader();

            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            int count = 0;
            foreach (IPoolBase pool in PoolRegistry.Pools)
            {
                DrawRow(pool.GetStats());
                count++;
            }

            if (count == 0) EditorGUILayout.LabelField("当前没有任何已注册的池。");

            EditorGUILayout.EndScrollView();

            EditorGUILayout.LabelField("已注册池数量：" + PoolRegistry.PoolCount, EditorStyles.miniLabel);
        }

        private static void DrawHeader()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            GUILayout.Label("Key", EditorStyles.boldLabel, GUILayout.Width(200f));
            GUILayout.Label("空闲", EditorStyles.boldLabel, GUILayout.Width(44f));
            GUILayout.Label("活跃", EditorStyles.boldLabel, GUILayout.Width(44f));
            GUILayout.Label("总数", EditorStyles.boldLabel, GUILayout.Width(44f));
            GUILayout.Label("上限", EditorStyles.boldLabel, GUILayout.Width(44f));
            GUILayout.Label("峰值", EditorStyles.boldLabel, GUILayout.Width(44f));
            GUILayout.Label("已销毁", EditorStyles.boldLabel, GUILayout.Width(56f));
            GUILayout.Label("累计取用", EditorStyles.boldLabel, GUILayout.Width(70f));
            EditorGUILayout.EndHorizontal();
        }

        private static void DrawRow(PoolStats stats)
        {
            EditorGUILayout.BeginHorizontal();

            GUILayout.Label(stats.key.ToString(), GUILayout.Width(200f));
            GUILayout.Label(stats.idle.ToString(), GUILayout.Width(44f));
            GUILayout.Label(stats.active.ToString(), GUILayout.Width(44f));
            GUILayout.Label(stats.Total.ToString(), GUILayout.Width(44f));
            GUILayout.Label(stats.maxSize.ToString(), GUILayout.Width(44f));
            GUILayout.Label(stats.peakActive.ToString(), GUILayout.Width(44f));
            GUILayout.Label(stats.destroyed.ToString(), GUILayout.Width(56f));
            GUILayout.Label(stats.totalGet.ToString(), GUILayout.Width(70f));

            EditorGUILayout.EndHorizontal();
        }
    }
}
