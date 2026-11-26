using MathRun.Gameplay;
using UnityEngine;
using UnityEngine.UI;

public sealed class CharacterShapeGraphic : MaskableGraphic
{
    private CharacterShape _shape;
    public CharacterShape Shape
    {
        get => _shape;
        set { _shape = value; SetVerticesDirty(); }
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var rect = GetPixelAdjustedRect();
        var radius = Mathf.Min(rect.width, rect.height) * .45f;
        var center = rect.center;
        var count = _shape == CharacterShape.Circle ? 48 : _shape == CharacterShape.Triangle ? 3 : 4;
        mesh.AddVert(center, color, Vector2.zero);
        for (var i = 0; i < count; i++)
        {
            var angle = (90f + (360f * i / count) + (_shape == CharacterShape.Rectangle ? 45f : 0f)) * Mathf.Deg2Rad;
            var point = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            if (_shape == CharacterShape.Rectangle) point.y *= .7f;
            mesh.AddVert(center + point, color, Vector2.zero);
        }
        for (var i = 0; i < count; i++) mesh.AddTriangle(0, i + 1, (i + 1) % count + 1);
    }
}
