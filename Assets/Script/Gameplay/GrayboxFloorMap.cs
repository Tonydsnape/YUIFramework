using System;
using System.Collections.Generic;
using UnityEngine;

namespace MathRun.Gameplay
{
    public enum GrayboxDeathCause
    {
        Cliff,
        River,
        EnemyContact
    }

    public sealed class GrayboxFloorMap : MonoBehaviour
    {
        [Serializable]
        private sealed class Hazard
        {
            public Collider2D area;
            public GrayboxDeathCause cause;
        }

        [Serializable]
        private sealed class Floor
        {
            public int id;
            public Collider2D[] obstacles;
            public Renderer[] visuals;
            public Hazard[] hazards;
        }

        [Serializable]
        private sealed class Connection
        {
            public Collider2D area;
            public int fromFloor;
            public int toFloor;
        }

        [SerializeField] private PlayerInput2D player;
        [SerializeField] private Collider2D playerCollider;
        [SerializeField] private int startingFloor;
        [SerializeField] private Floor[] floors;
        [SerializeField] private Connection[] connections;
        private readonly Dictionary<int, Floor> _floorsById = new Dictionary<int, Floor>();
        private readonly RaycastHit2D[] _obstacleHits = new RaycastHit2D[256];
        private PlayerMotor2D _motor;
        private bool _initialized;
        private bool _insideRamp;

        public int CurrentFloor { get; private set; }
        public bool IsDead { get; private set; }
        public Collider2D PlayerCollider => playerCollider;
        public event Action<int> FloorChanged;
        public event Action<GrayboxDeathCause> PlayerDied;

        private void Awake()
        {
            if (!player || !playerCollider || !playerCollider.enabled ||
                floors == null || floors.Length == 0 || connections == null)
                throw new InvalidOperationException("Graybox floor map requires a player, collider, floors and connections.");
            _motor = player.GetComponent<PlayerMotor2D>();
            if (!_motor || playerCollider.attachedRigidbody != player.GetComponent<Rigidbody2D>())
                throw new InvalidOperationException("The player collider and motor must share a rigidbody.");
            var obstacles = new HashSet<Collider2D>();
            var visuals = new HashSet<Renderer>();
            var areas = new HashSet<Collider2D>();
            foreach (var floor in floors)
            {
                if (floor == null || floor.obstacles == null || floor.visuals == null || floor.hazards == null)
                    throw new InvalidOperationException("Graybox floor is not configured.");
                if (_floorsById.ContainsKey(floor.id))
                    throw new InvalidOperationException("Duplicate floor ID: " + floor.id);
                _floorsById.Add(floor.id, floor);
                foreach (var obstacle in floor.obstacles)
                    if (!obstacle || !obstacle.enabled || obstacle.isTrigger ||
                        obstacle == playerCollider || !obstacles.Add(obstacle))
                        throw new InvalidOperationException("Floor obstacles must be unique enabled solid colliders.");
                foreach (var visual in floor.visuals)
                    if (!visual || !visuals.Add(visual))
                        throw new InvalidOperationException("Floor visuals must be present and unique.");
                foreach (var hazard in floor.hazards)
                    if (hazard == null || !ValidArea(hazard.area) || !areas.Add(hazard.area) ||
                        (hazard.cause != GrayboxDeathCause.Cliff && hazard.cause != GrayboxDeathCause.River))
                        throw new InvalidOperationException("Floor hazard is not configured.");
            }
            if (!_floorsById.ContainsKey(startingFloor))
                throw new InvalidOperationException("Starting floor is not configured.");
            foreach (var connection in connections)
                if (connection == null || !ValidArea(connection.area) || !areas.Add(connection.area) ||
                    connection.fromFloor == connection.toFloor || !_floorsById.ContainsKey(connection.fromFloor) ||
                    !_floorsById.ContainsKey(connection.toFloor))
                    throw new InvalidOperationException("Ramp connection is not configured.");
            CurrentFloor = startingFloor;
            _initialized = true;
            ApplyFloor();
        }

        private static bool ValidArea(Collider2D area) => area && area.enabled && area.isTrigger;

        private void OnEnable()
        {
            if (_initialized) ApplyFloor();
        }

        private void OnDisable()
        {
            if (!_initialized || !playerCollider) return;
            foreach (var floor in floors)
                foreach (var obstacle in floor.obstacles)
                    if (obstacle) Physics2D.IgnoreCollision(playerCollider, obstacle, false);
        }

        private void FixedUpdate()
        {
            if (!_initialized || IsDead) return;
            if (CheckHazards()) return;

            Connection selected = null;
            var anyRamp = false;
            foreach (var connection in connections)
            {
                if (!Overlaps(connection.area)) continue;
                anyRamp = true;
                if (selected == null && connection.fromFloor == CurrentFloor) selected = connection;
            }
            if (!anyRamp)
            {
                _insideRamp = false;
                return;
            }
            if (_insideRamp) return;
            if (selected == null) return;
            _insideRamp = true;
            var target = _floorsById[selected.toFloor];
            foreach (var obstacle in target.obstacles)
                if (Overlaps(obstacle)) return;
            CurrentFloor = selected.toFloor;
            ApplyFloor();
            FloorChanged?.Invoke(CurrentFloor);
            CheckHazards();
        }

        private bool CheckHazards()
        {
            foreach (var hazard in _floorsById[CurrentFloor].hazards)
            {
                if (!Overlaps(hazard.area)) continue;
                KillPlayer(hazard.cause);
                return true;
            }
            return false;
        }

        private bool Overlaps(Collider2D other)
        {
            var distance = playerCollider.Distance(other);
            if (!distance.isValid)
                throw new InvalidOperationException("Cannot check a floor collider.");
            return distance.isOverlapped;
        }

        public bool HasFloor(int floorId) => _floorsById.ContainsKey(floorId);

        public void KillPlayer(GrayboxDeathCause cause)
        {
            if (IsDead) return;
            if (!Enum.IsDefined(typeof(GrayboxDeathCause), cause))
                throw new ArgumentOutOfRangeException(nameof(cause));
            IsDead = true;
            player.enabled = false;
            _motor.enabled = false;
            var sprite = player.GetComponent<SpriteRenderer>();
            if (sprite) sprite.color = Color.red;
            PlayerDied?.Invoke(cause);
            Debug.Log("[MathRun] Graybox player died: " + cause);
        }

        public bool IsNavigationPositionClear(int floorId, Vector2 position, float radius)
        {
            if (!_floorsById.TryGetValue(floorId, out var floor))
                throw new ArgumentOutOfRangeException(nameof(floorId));
            foreach (var obstacle in floor.obstacles)
                if ((obstacle.ClosestPoint(position) - position).sqrMagnitude <= radius * radius) return false;
            foreach (var hazard in floor.hazards)
                if ((hazard.area.ClosestPoint(position) - position).sqrMagnitude <= radius * radius) return false;
            return true;
        }

        public bool IsNavigationPathClear(int floorId, Vector2 origin, Vector2 target, float radius)
        {
            if (!_floorsById.TryGetValue(floorId, out var floor))
                throw new ArgumentOutOfRangeException(nameof(floorId));
            var delta = target - origin;
            var distance = delta.magnitude;
            if (distance <= 0.00001f) return IsNavigationPositionClear(floorId, origin, radius);
            var filter = new ContactFilter2D { useTriggers = true };
            var count = Physics2D.CircleCast(origin, radius, delta / distance, filter, _obstacleHits, distance);
            if (count == _obstacleHits.Length)
                throw new InvalidOperationException("Graybox navigation query capacity exceeded.");
            for (var i = 0; i < count; i++)
            {
                foreach (var obstacle in floor.obstacles)
                    if (_obstacleHits[i].collider == obstacle) return false;
                foreach (var hazard in floor.hazards)
                    if (_obstacleHits[i].collider == hazard.area) return false;
            }
            return true;
        }

        public float ObstacleDistance(int floorId, Vector2 origin, float radius, Vector2 direction, float distance)
        {
            if (!_floorsById.TryGetValue(floorId, out var floor))
                throw new ArgumentOutOfRangeException(nameof(floorId));
            if (distance <= 0f) return 0f;
            var filter = new ContactFilter2D { useTriggers = false };
            var count = Physics2D.CircleCast(origin, radius, direction, filter, _obstacleHits, distance);
            if (count == _obstacleHits.Length)
                throw new InvalidOperationException("Graybox obstacle query capacity exceeded.");
            var nearest = distance;
            for (var i = 0; i < count; i++)
                foreach (var obstacle in floor.obstacles)
                    if (_obstacleHits[i].collider == obstacle)
                        nearest = Mathf.Min(nearest, _obstacleHits[i].distance);
            return nearest;
        }

        private void ApplyFloor()
        {
            foreach (var floor in floors)
            {
                foreach (var obstacle in floor.obstacles)
                    Physics2D.IgnoreCollision(playerCollider, obstacle, floor.id != CurrentFloor);
                foreach (var visual in floor.visuals)
                    visual.enabled = floor.id == CurrentFloor;
            }
        }
    }
}
