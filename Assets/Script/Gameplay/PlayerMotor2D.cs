using System;
using UnityEngine;

namespace MathRun.Gameplay
{
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class PlayerMotor2D : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float speed = 5f;

        private Rigidbody2D _body;
        private Vector2 _move;

        public Vector2 MoveInput => _move;

        private void Awake()
        {
            _body = GetComponent<Rigidbody2D>();
        }

        public void SetMoveInput(Vector2 input)
        {
            if (float.IsNaN(input.x) || float.IsNaN(input.y) ||
                float.IsInfinity(input.x) || float.IsInfinity(input.y))
                throw new ArgumentOutOfRangeException(nameof(input));

            _move = Vector2.ClampMagnitude(input, 1f);
        }

        private void FixedUpdate()
        {
            _body.velocity = _move * speed;
        }

        private void OnDisable()
        {
            _move = Vector2.zero;
            if (_body) _body.velocity = Vector2.zero;
        }
    }
}
