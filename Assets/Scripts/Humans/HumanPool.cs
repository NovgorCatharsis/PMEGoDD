using System.Collections.Generic;
using UnityEngine;

// Recycles soldiers instead of instantiating and destroying them. Spawn with Get, give back with Release.
public static class HumanPool
{
    private static readonly Dictionary<Human, Stack<Human>> free = new Dictionary<Human, Stack<Human>>();
    private static Transform root;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        free.Clear();
        root = null;
    }

    private static Transform Root
    {
        get
        {
            if (root == null) root = new GameObject("HumanPool").transform;
            return root;
        }
    }

    private static Stack<Human> StackFor(Human prefab)
    {
        if (!free.TryGetValue(prefab, out Stack<Human> stack))
        {
            stack = new Stack<Human>();
            free[prefab] = stack;
        }
        return stack;
    }

    public static Human Get(Human prefab, Vector3 position, Quaternion rotation)
    {
        Stack<Human> stack = StackFor(prefab);

        while (stack.Count > 0)
        {
            Human h = stack.Pop();
            if (h == null) continue; // destroyed with a scene unload

            h.transform.SetPositionAndRotation(position, rotation);
            h.gameObject.SetActive(true);
            h.SyncBody();
            return h;
        }

        Human created = Object.Instantiate(prefab, position, rotation, Root);
        created.PoolSource = prefab;
        return created;
    }

    // Makes sure at least this many soldiers are ready, so the first big group does not hitch
    public static void Prewarm(Human prefab, int count)
    {
        Stack<Human> stack = StackFor(prefab);

        while (stack.Count < count)
        {
            Human h = Object.Instantiate(prefab, Root);
            h.PoolSource = prefab;
            h.gameObject.SetActive(false);
            stack.Push(h);
        }
    }

    public static void Release(Human human)
    {
        if (human.PoolSource == null)
        {
            Object.Destroy(human.gameObject);
            return;
        }

        human.gameObject.SetActive(false);
        human.transform.SetParent(Root, false);
        StackFor(human.PoolSource).Push(human);
    }
}
