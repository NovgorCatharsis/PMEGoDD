using UnityEngine;

// Invisible trigger box at the god's mouth, one per evolution stage (child of that stage's rig).
// A soldier that flies into it is eaten. Resize or move the BoxCollider to tune where the mouth is;
// the box is drawn in the Scene view (and in the Game view when Gizmos are on).
[RequireComponent(typeof(BoxCollider))]
public class GodMouth : MonoBehaviour
{
    [SerializeField] private Color gizmoColor = new Color(1f, 0.2f, 0.2f, 0.35f);

    private EldritchGod god;

    private void Awake()
    {
        god = GetComponentInParent<EldritchGod>();
        GetComponent<BoxCollider>().isTrigger = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        Human human = other.GetComponentInParent<Human>();
        if (human != null) human.EnterMouth(god);
    }

    private void OnDrawGizmos()
    {
        var box = GetComponent<BoxCollider>();
        if (box == null) return;

        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = gizmoColor;
        Gizmos.DrawCube(box.center, box.size);
        Gizmos.color = new Color(gizmoColor.r, gizmoColor.g, gizmoColor.b, 1f);
        Gizmos.DrawWireCube(box.center, box.size);
    }
}
