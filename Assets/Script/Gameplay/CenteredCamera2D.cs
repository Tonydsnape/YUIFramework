using UnityEngine;

namespace MathRun.Gameplay
{
    public sealed class CenteredCamera2D : MonoBehaviour
    {
        [SerializeField] private Transform target;

        private void LateUpdate()
        {
            if (!target) return;
            var position = target.position;
            position.z = transform.position.z;
            transform.position = position;
        }
    }
}
