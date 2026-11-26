using System.Collections.Generic;
using UnityEngine;

namespace MathRun.Gameplay
{
    internal sealed class GrayboxCrowdGrid
    {
        private readonly Dictionary<Vector2Int, int> _heads;
        private readonly int[] _next;
        private readonly Vector2Int[] _keys;
        private readonly float _cellSize;

        public GrayboxCrowdGrid(int capacity, float cellSize)
        {
            _heads = new Dictionary<Vector2Int, int>(capacity);
            _next = new int[capacity];
            _keys = new Vector2Int[capacity];
            _cellSize = cellSize;
        }

        public void Clear() => _heads.Clear();
        public int Head(int x, int y) => _heads.TryGetValue(new Vector2Int(x, y), out var head) ? head : -1;
        public int Next(int index) => _next[index];
        public int Cell(float coordinate) => Mathf.FloorToInt(coordinate / _cellSize);

        public void Add(int index, Vector2 position)
        {
            var key = new Vector2Int(Cell(position.x), Cell(position.y));
            _keys[index] = key;
            _next[index] = _heads.TryGetValue(key, out var head) ? head : -1;
            _heads[key] = index;
        }

        public void Move(int index, Vector2 position)
        {
            var key = new Vector2Int(Cell(position.x), Cell(position.y));
            var old = _keys[index];
            if (key == old) return;
            var node = _heads[old];
            var previous = -1;
            while (node != index)
            {
                previous = node;
                node = _next[node];
            }
            if (previous >= 0) _next[previous] = _next[index];
            else if (_next[index] >= 0) _heads[old] = _next[index];
            else _heads.Remove(old);
            Add(index, position);
        }
    }
}
