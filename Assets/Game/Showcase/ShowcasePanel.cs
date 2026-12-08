using Mothership.Game.Sandbox;
using UnityEngine;

namespace Mothership.Game.Showcase
{
    /// <summary>
    /// Placeholder IMGUI picker for the Showcase scene: a button per scenario (it restarts the scene with that
    /// scenario), a Restart button and the scenario's time. Sits on the right under the Enemies panel (under the top
    /// bar when that panel is hidden) and tells the sandbox panels its area, so clicks on it are not world clicks.
    /// </summary>
    [RequireComponent(typeof(ScenarioRunner))]
    public sealed class ShowcasePanel : MonoBehaviour
    {
        private const float Width = 260f;
        private const float RowHeight = 26f;
        private const float Top = 122f;

        private ScenarioRunner _runner;
        private SandboxGame _game;

        /// <summary>The panel's area this frame (GUI coordinates).</summary>
        public Rect Area { get; private set; }

        private void Awake()
        {
            _runner = GetComponent<ScenarioRunner>();
        }

        private void Update()
        {
            _game = _game != null ? _game : FindAnyObjectByType<SandboxGame>();
            var panels = _game != null ? _game.Panels : null;
            var enemies = panels != null ? panels.EnemiesArea : Rect.zero;
            var top = enemies.height > 0f ? enemies.yMax + 10f : Top; // below the Enemies panel when it shows
            Area = new Rect(Screen.width - Width - 10f, top, Width, 58f + RowHeight * (_runner.Scenarios.Count + 1));
            if (panels != null)
            {
                panels.ExtraPanel = Area;
            }
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(Area, GUI.skin.box);
            GUILayout.Label("Showcase");
            for (var i = 0; i < _runner.Scenarios.Count; i++)
            {
                var label = (i == _runner.scenario ? "> " : "") + _runner.Scenarios[i].displayName;
                if (GUILayout.Button(label))
                {
                    _runner.Play(i);
                }
            }

            if (GUILayout.Button("Restart"))
            {
                _runner.Play(_runner.scenario);
            }

            var status = _runner.Current == null ? "starting"
                : _runner.Finished ? $"done at {_runner.Elapsed:0.0} s (Space resumes)"
                : $"{_runner.Elapsed:0.0} / {_runner.Current.Duration:0.0} s";
            GUILayout.Label(status);
            GUILayout.EndArea();
        }
    }
}
