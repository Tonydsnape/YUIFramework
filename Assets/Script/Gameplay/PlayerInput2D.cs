using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MathRun.Gameplay
{
    [RequireComponent(typeof(PlayerMotor2D))]
    public sealed class PlayerInput2D : MonoBehaviour
    {
        [SerializeField] private Camera gameplayCamera;
        [SerializeField, Range(0f, 0.9f)] private float aimDeadZone = 0.2f;

        private PlayerMotor2D _motor;
        private InputAction _move;
        private InputAction _gamepadAim;
        private InputAction _mouseDelta;
        private InputAction _attack;
        private InputAction _skill;
        private InputAction _dodge;
        private InputAction _interact;
        private bool _mouseAim = true;

        public Vector2 AimDirection { get; private set; } = Vector2.right;
        public bool IsAttacking => _attack != null && _attack.IsPressed();
        public event Action SkillPressed;
        public event Action DodgePressed;
        public event Action InteractPressed;

        private void Awake()
        {
            _motor = GetComponent<PlayerMotor2D>();
            if (!gameplayCamera)
                throw new InvalidOperationException("PlayerInput2D requires a gameplay camera.");

            _move = new InputAction("Move", InputActionType.Value);
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            _move.AddBinding("<Gamepad>/leftStick");
            _gamepadAim = new InputAction("Aim", InputActionType.Value, "<Gamepad>/rightStick");
            _mouseDelta = new InputAction("MouseMovement", InputActionType.PassThrough, "<Mouse>/delta");
            _attack = Button("Attack", "<Mouse>/leftButton", "<Gamepad>/rightTrigger");
            _skill = Button("Skill", "<Keyboard>/e", "<Gamepad>/buttonNorth");
            _dodge = Button("Dodge", "<Keyboard>/space", "<Gamepad>/buttonSouth");
            _interact = Button("Interact", "<Keyboard>/f", "<Gamepad>/buttonWest");
            _skill.performed += OnSkill;
            _dodge.performed += OnDodge;
            _interact.performed += OnInteract;
            GameSettings.Changed += ApplyBindings;
            ApplyBindings();
        }

        private static InputAction Button(string name, string keyboardOrMouse, string gamepad)
        {
            var action = new InputAction(name, InputActionType.Button, keyboardOrMouse);
            action.AddBinding(gamepad);
            return action;
        }

        private void OnEnable() => SetActionsEnabled(true);

        private void Update()
        {
            _motor.SetMoveInput(_move.ReadValue<Vector2>());
            var stick = _gamepadAim.ReadValue<Vector2>();
            if (_gamepadAim.WasPerformedThisFrame() && stick.sqrMagnitude > aimDeadZone * aimDeadZone)
                _mouseAim = false;
            if (!_mouseAim && stick.sqrMagnitude > aimDeadZone * aimDeadZone)
            {
                AimDirection = stick.normalized;
            }
            if (_mouseDelta.WasPerformedThisFrame() && Mouse.current != null)
                _mouseAim = true;
            if (_mouseAim && Mouse.current != null)
            {
                var screen = Mouse.current.position.ReadValue();
                var world = gameplayCamera.ScreenToWorldPoint(new Vector3(
                    screen.x, screen.y, transform.position.z - gameplayCamera.transform.position.z));
                var direction = (Vector2)(world - transform.position);
                if (direction.sqrMagnitude > 0.0001f) AimDirection = direction.normalized;
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (enabled) SetActionsEnabled(focused);
        }

        private void OnDisable()
        {
            SetActionsEnabled(false);
        }

        private void OnDestroy()
        {
            if (_move == null) return;
            GameSettings.Changed -= ApplyBindings;
            _skill.performed -= OnSkill;
            _dodge.performed -= OnDodge;
            _interact.performed -= OnInteract;
            _move.Dispose();
            _gamepadAim.Dispose();
            _mouseDelta.Dispose();
            _attack.Dispose();
            _skill.Dispose();
            _dodge.Dispose();
            _interact.Dispose();
        }

        private void ApplyBindings()
        {
            for (var i = 0; i < 4; i++)
                _move.ApplyBindingOverride(i + 1, "<Keyboard>/" + GameSettings.Binding(i));
            _skill.ApplyBindingOverride(0, "<Keyboard>/" + GameSettings.Binding(4));
            _dodge.ApplyBindingOverride(0, "<Keyboard>/" + GameSettings.Binding(5));
            _interact.ApplyBindingOverride(0, "<Keyboard>/" + GameSettings.Binding(6));
        }

        private void SetActionsEnabled(bool value)
        {
            if (_move == null) return;
            var actions = new[] { _move, _gamepadAim, _mouseDelta, _attack, _skill, _dodge, _interact };
            foreach (var action in actions)
            {
                if (value) action.Enable();
                else action.Disable();
            }
            if (!value) _motor.SetMoveInput(Vector2.zero);
        }

        private void OnSkill(InputAction.CallbackContext context) => SkillPressed?.Invoke();
        private void OnDodge(InputAction.CallbackContext context) => DodgePressed?.Invoke();
        private void OnInteract(InputAction.CallbackContext context) => InteractPressed?.Invoke();
    }
}
