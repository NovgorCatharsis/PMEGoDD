using UnityEngine;
using UnityEngine.InputSystem;

public class HumanGrabber : MonoBehaviour
{
    [SerializeField] private float liftHeight = 0.04f;
    [SerializeField] private float liftSmoothing = 15f;
    [SerializeField] private float probeHeight = 1f;
    [SerializeField] private float feedReach = 0.03f;
    [SerializeField] private float grabDistance = 10f;

    private readonly RaycastHit[] buffer = new RaycastHit[16];
    private Overseer overseer;
    private Human held;
    private float heldY;

    private void Start()
    {
        overseer = Overseer.Instance;
    }

    private void Update()
    {
        var pointer = Pointer.current;
        if (pointer == null) return;

        Vector2 screenPos = pointer.position.ReadValue();

        if (pointer.press.wasPressedThisFrame)
            OnPress(screenPos);

        // Also covers a held human dying mid-drag
        if (held == null)
        {
            SetMouth(false);
            return;
        }

        if (pointer.press.wasReleasedThisFrame)
        {
            if (IsOverGod(screenPos))
                overseer.God.Feed(held);
            else
                held.SetHeld(false);

            held = null;
            SetMouth(false);
            return;
        }

        SetMouth(IsOverGod(screenPos));

        if (overseer.RaycastPlane(screenPos, out Pose pose))
            MoveHeld(pose.position);
    }

    private void SetMouth(bool open)
    {
        EldritchGod god = overseer.God;
        if (god == null) return;

        if (open) god.OpenMouth();
        else god.CloseMouth();
    }

    // A human under the pointer is grabbed; otherwise a building under it is demolished
    private void OnPress(Vector2 screenPos)
    {
        Ray ray = overseer.Cam.ScreenPointToRay(screenPos);
        int count = Physics.RaycastNonAlloc(ray, buffer, grabDistance);

        Human closestHuman = null;
        Building closestBuilding = null;
        float humanDist = float.MaxValue;
        float buildingDist = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            float dist = buffer[i].distance;
            Collider col = buffer[i].collider;

            if (dist < humanDist)
            {
                var human = col.GetComponentInParent<Human>();
                if (human != null)
                {
                    closestHuman = human;
                    humanDist = dist;
                    continue;
                }
            }

            if (dist < buildingDist)
            {
                var building = col.GetComponentInParent<Building>();
                if (building != null)
                {
                    closestBuilding = building;
                    buildingDist = dist;
                }
            }
        }

        if (closestHuman != null)
        {
            held = closestHuman;
            held.SetHeld(true);
            heldY = held.transform.position.y;
        }
        else if (closestBuilding != null)
        {
            closestBuilding.Demolish();
        }
    }

    private void MoveHeld(Vector3 groundPoint)
    {
        float targetY = Mathf.Max(groundPoint.y, TopSurface(groundPoint)) + liftHeight;
        heldY = Mathf.Lerp(heldY, targetY, 1f - Mathf.Exp(-liftSmoothing * Time.deltaTime));

        held.transform.position = new Vector3(groundPoint.x, heldY, groundPoint.z);
    }

    // Highest building or god surface directly above the given ground point
    private float TopSurface(Vector3 point)
    {
        Vector3 origin = point + Vector3.up * probeHeight;
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, buffer, probeHeight);

        float top = point.y;

        for (int i = 0; i < count; i++)
        {
            Collider col = buffer[i].collider;
            if (col.GetComponentInParent<Building>() == null &&
                col.GetComponentInParent<EldritchGod>() == null) continue;

            top = Mathf.Max(top, buffer[i].point.y);
        }

        return top;
    }

    // Checked on screen, since the plane point under the pointer can lie behind the god
    private bool IsOverGod(Vector2 screenPos)
    {
        EldritchGod god = overseer.God;
        if (god == null) return false;

        Ray ray = overseer.Cam.ScreenPointToRay(screenPos);
        int count = Physics.SphereCastNonAlloc(ray, feedReach, buffer, grabDistance);

        for (int i = 0; i < count; i++)
        {
            if (buffer[i].collider.GetComponentInParent<EldritchGod>() == god)
                return true;
        }
        return false;
    }
}