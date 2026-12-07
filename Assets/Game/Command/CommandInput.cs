using UnityEngine;
using UnityEngine.InputSystem;

namespace Mothership.Game.Command
{
    /// <summary>Reads the mouse and keyboard in command mode and calls <see cref="FleetCommands"/>: a press and
    /// release within <see cref="ClickPixels"/> is a click, a longer left drag a box, a longer right drag a camera
    /// orbit (left to the camera). Draws the box and the patrol hint. Switching to build mode drops patrol input.</summary>
    [RequireComponent(typeof(FleetCommands))]
    public sealed class CommandInput : MonoBehaviour
    {
        /// <summary>A press and release closer than this, in pixels, is a click; further is a box or an orbit.</summary>
        public const float ClickPixels = 6f;

        private static readonly Key[] DigitKeys =
        {
            Key.Digit0, Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9,
        };

        private FleetCommands _commands;
        private Vector2? _leftDown;
        private Vector2? _rightDown;
        private Vector2 _mouse;
        private bool _wasActive;

        private void Awake()
        {
            _commands = GetComponent<FleetCommands>();
        }

        private void Update()
        {
            var active = _commands.Active;
            if (!active)
            {
                _leftDown = _rightDown = null;
                _commands.Hovered = -1;
                if (_wasActive)
                {
                    _commands.CancelPatrol(); // switching to build mode drops patrol input; the selection stays
                }
            }

            _wasActive = active;
            if (!active)
            {
                return;
            }

            HandleKeys();
            HandleMouse();
        }

        private void HandleKeys()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.pKey.wasPressedThisFrame)
            {
                _commands.TogglePatrol();
            }

            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
            {
                _commands.CommitPatrol();
            }

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                if (_commands.Enemies != null && _commands.Enemies.Placing)
                {
                    _commands.Enemies.Placing = false;
                }
                else if (_commands.PatrolInput)
                {
                    _commands.CancelPatrol();
                }
                else
                {
                    _commands.Selection.Clear();
                }
            }

            if (keyboard.fKey.wasPressedThisFrame)
            {
                _commands.CycleFormation();
            }

            if (keyboard.vKey.wasPressedThisFrame)
            {
                _commands.CycleStance();
            }

            if (keyboard.lKey.wasPressedThisFrame)
            {
                _commands.LaunchSelected();
            }

            if (keyboard.gKey.wasPressedThisFrame)
            {
                _commands.ParadeSelected();
            }

            if (keyboard.homeKey.wasPressedThisFrame)
            {
                _commands.FocusMothership();
            }

            var ctrl = keyboard.ctrlKey.isPressed;
            for (var digit = 0; digit < DigitKeys.Length; digit++)
            {
                if (keyboard[DigitKeys[digit]].wasPressedThisFrame)
                {
                    if (ctrl)
                    {
                        _commands.SaveGroup(digit);
                    }
                    else
                    {
                        _commands.RecallGroup(digit, Time.unscaledTime);
                    }
                }
            }
        }

        private void HandleMouse()
        {
            var mouse = Mouse.current;
            if (mouse == null)
            {
                return;
            }

            _mouse = mouse.position.ReadValue();
            _commands.Hovered = _commands.ShipAt(_mouse);
            var shift = Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
            if (mouse.leftButton.wasPressedThisFrame && !OverPanel(_mouse))
            {
                _leftDown = _mouse;
            }

            if (mouse.leftButton.wasReleasedThisFrame && _leftDown.HasValue)
            {
                var down = _leftDown.Value;
                _leftDown = null;
                if (IsClick(down, _mouse))
                {
                    if (Keyboard.current != null && Keyboard.current.altKey.isPressed)
                    {
                        _commands.FollowAt(_mouse); // Alt+click: the camera follows the ship; the selection stays
                    }
                    else
                    {
                        _commands.LeftClick(_mouse, shift);
                    }
                }
                else
                {
                    _commands.BoxSelect(ScreenRect(down, _mouse), shift);
                }
            }

            if (mouse.rightButton.wasPressedThisFrame && !OverPanel(_mouse))
            {
                _rightDown = _mouse;
            }

            if (mouse.rightButton.wasReleasedThisFrame && _rightDown.HasValue)
            {
                var down = _rightDown.Value;
                _rightDown = null;
                if (IsClick(down, _mouse))
                {
                    _commands.RightClick(_mouse, shift); // a longer drag was a camera orbit
                }
            }
        }

        /// <summary>A press and release this close together is a click, not a box or an orbit.</summary>
        public static bool IsClick(Vector2 down, Vector2 up) => (up - down).magnitude < ClickPixels;

        private bool OverPanel(Vector2 screen) => _commands.Builder.IsBlocked(new Vector2(screen.x, Screen.height - screen.y));

        private static readonly Color BoxFill = new Color(0.5f, 1f, 0.6f, 0.12f);
        private static readonly Color BoxEdge = new Color(0.5f, 1f, 0.6f, 0.9f);

        /// <summary>A light, translucent box with a bright 1 px edge, visible on dark space and on the hull.</summary>
        private static void DrawBox(Rect r)
        {
            Fill(r, BoxFill);
            Fill(new Rect(r.xMin, r.yMin, r.width, 1f), BoxEdge);
            Fill(new Rect(r.xMin, r.yMax - 1f, r.width, 1f), BoxEdge);
            Fill(new Rect(r.xMin, r.yMin, 1f, r.height), BoxEdge);
            Fill(new Rect(r.xMax - 1f, r.yMin, 1f, r.height), BoxEdge);
            GUI.color = Color.white;
        }

        private static void Fill(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
        }

        private static Rect ScreenRect(Vector2 a, Vector2 b) => Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));

        private void OnGUI()
        {
            if (!_commands.Active)
            {
                return;
            }

            if (_leftDown.HasValue && !IsClick(_leftDown.Value, _mouse))
            {
                var r = ScreenRect(_leftDown.Value, _mouse);
                DrawBox(new Rect(r.xMin, Screen.height - r.yMax, r.width, r.height));
            }

            if (_commands.PatrolInput)
            {
                GUI.Label(new Rect(10, Screen.height - 50, 900, 40),
                    $"Patrol: right-click waypoints ({_commands.PatrolPoints.Count} so far), Enter or P to start, Esc to cancel.");
            }
        }
    }
}
