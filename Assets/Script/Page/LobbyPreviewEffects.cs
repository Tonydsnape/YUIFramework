using System;
using UnityEngine;

public sealed class LobbyPreviewEffects : MonoBehaviour
{
    [SerializeField] private GameObject[] behindEffects = Array.Empty<GameObject>();
    [SerializeField] private GameObject[] frontEffects = Array.Empty<GameObject>();

    public void Mount(RectTransform behind, RectTransform front)
    {
        if (!behind || !front) throw new ArgumentNullException("Effect slots must be provided.");
        Validate(behindEffects);
        Validate(frontEffects);
        foreach (var effect in behindEffects) Instantiate(effect, behind, false);
        foreach (var effect in frontEffects) Instantiate(effect, front, false);
    }

    private static void Validate(GameObject[] effects)
    {
        if (effects == null) throw new InvalidOperationException("Lobby effect list must not be null.");
        foreach (var effect in effects)
            if (!effect || !effect.GetComponent<RectTransform>())
                throw new InvalidOperationException("Lobby effects must be UI prefabs with a RectTransform.");
    }
}
