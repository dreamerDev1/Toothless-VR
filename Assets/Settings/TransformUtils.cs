using UnityEngine;

public static class TransformUtils
{
    // Ищет объект с таким именем среди всех детей (на любой глубине).
    public static Transform FindDeep(Transform parent, string name)
    {
        if (parent.name == name) return parent;
        foreach (Transform child in parent)
        {
            Transform found = FindDeep(child, name);
            if (found != null) return found;
        }
        return null;
    }
}
