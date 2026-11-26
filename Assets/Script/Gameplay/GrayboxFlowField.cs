using System;
using UnityEngine;

namespace MathRun.Gameplay
{
    internal sealed class GrayboxFlowField
    {
        private readonly GrayboxFloorMap _map;
        private readonly Vector2 _origin;
        private readonly float _cellSize;
        private readonly int _width;
        private readonly int _height;
        private readonly int[] _distance;
        private readonly int[] _queue;
        private readonly sbyte[] _walkable;
        private static readonly int[] Dx = { 1, -1, 0, 0 };
        private static readonly int[] Dy = { 0, 0, 1, -1 };

        private int Capacity => _width * _height;

        public GrayboxFlowField(GrayboxFloorMap map, Vector2 origin, Vector2 size, float cellSize)
        {
            if (!map || !Finite(origin.x) || !Finite(origin.y) || !Finite(size.x) ||
                !Finite(size.y) || !Finite(cellSize) || size.x <= 0 || size.y <= 0 || cellSize <= 0)
                throw new ArgumentException("Invalid navigation grid configuration.");
            var width = Math.Ceiling(size.x / cellSize);
            var height = Math.Ceiling(size.y / cellSize);
            if (width > 2048 || height > 2048 || width * height > 2048)
                throw new ArgumentException("Navigation grid exceeds 2048 cells.");
            _map = map;
            _origin = origin;
            _cellSize = cellSize;
            _width = (int)width;
            _height = (int)height;
            _distance = new int[Capacity];
            _queue = new int[Capacity];
            _walkable = new sbyte[Capacity];
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public void Rebuild(int floor, Vector2 goal, float radius)
        {
            Array.Clear(_walkable, 0, _walkable.Length);
            for (var i = 0; i < Capacity; i++) _distance[i] = -1;
            var goalNode = ClosestConnectedNode(floor, goal, radius);
            if (goalNode < 0) return;
            var head = 0;
            var tail = 0;
            _queue[tail++] = goalNode;
            _distance[goalNode] = 0;
            while (head < tail)
            {
                var current = _queue[head++];
                var x = current % _width;
                var y = current / _width;
                for (var direction = 0; direction < 4; direction++)
                {
                    var nx = x + Dx[direction];
                    var ny = y + Dy[direction];
                    if (nx < 0 || ny < 0 || nx >= _width || ny >= _height) continue;
                    var next = ny * _width + nx;
                    if (_distance[next] >= 0 || !Walkable(floor, next, radius) ||
                        !_map.IsNavigationPathClear(floor, Center(current), Center(next), radius)) continue;
                    _distance[next] = _distance[current] + 1;
                    _queue[tail++] = next;
                }
            }
        }

        public bool TryGetWaypoint(int floor, Vector2 position, float radius, out Vector2 waypoint)
        {
            waypoint = default;
            if (!GridCoordinates(position, out var x, out var y)) return false;
            var best = -1;
            var bestCost = float.PositiveInfinity;
            var bestSteps = int.MaxValue;
            for (var dy = -1; dy <= 1; dy++)
                for (var dx = -1; dx <= 1; dx++)
                {
                    var nx = x + dx;
                    var ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= _width || ny >= _height) continue;
                    var node = ny * _width + nx;
                    if (_distance[node] < 0) continue;
                    var center = Center(node);
                    if ((center - position).sqrMagnitude <= 0.000001f) continue;
                    var cost = _distance[node] + Vector2.Distance(position, center) / _cellSize;
                    if (cost > bestCost + 0.0001f ||
                        (Mathf.Abs(cost - bestCost) <= 0.0001f && _distance[node] >= bestSteps) ||
                        !_map.IsNavigationPathClear(floor, position, center, radius)) continue;
                    best = node;
                    bestCost = cost;
                    bestSteps = _distance[node];
                }
            if (best < 0) return false;
            waypoint = Center(best);
            return true;
        }

        private int ClosestConnectedNode(int floor, Vector2 position, float radius)
        {
            if (!GridCoordinates(position, out var x, out var y)) return -1;
            var best = -1;
            var bestDistance = float.PositiveInfinity;
            for (var dy = -1; dy <= 1; dy++)
                for (var dx = -1; dx <= 1; dx++)
                {
                    var nx = x + dx;
                    var ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= _width || ny >= _height) continue;
                    var node = ny * _width + nx;
                    var distance = (Center(node) - position).sqrMagnitude;
                    if (distance >= bestDistance || !Walkable(floor, node, radius) ||
                        !_map.IsNavigationPathClear(floor, position, Center(node), radius)) continue;
                    best = node;
                    bestDistance = distance;
                }
            return best;
        }

        private bool GridCoordinates(Vector2 position, out int x, out int y)
        {
            x = Mathf.FloorToInt((position.x - _origin.x) / _cellSize);
            y = Mathf.FloorToInt((position.y - _origin.y) / _cellSize);
            return x >= 0 && y >= 0 && x < _width && y < _height;
        }

        private bool Walkable(int floor, int node, float radius)
        {
            if (_walkable[node] == 0)
                _walkable[node] = (sbyte)(_map.IsNavigationPositionClear(floor, Center(node), radius) ? 1 : -1);
            return _walkable[node] > 0;
        }

        private Vector2 Center(int node) => _origin + new Vector2(
            (node % _width + 0.5f) * _cellSize, (node / _width + 0.5f) * _cellSize);
    }
}
