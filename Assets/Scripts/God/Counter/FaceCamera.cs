using UnityEngine;

public class FaceCamera : MonoBehaviour
{
    private Camera targetCamera;
    // [SerializeField] private bool uprightOnly = false;
    
    private void Awake()
    {
        targetCamera = Camera.main;
    }
        
    private void LateUpdate()
    {
        if (targetCamera == null) return;
        transform.rotation = targetCamera.transform.rotation;
        
        // if (uprightOnly)
        // {
        //     Vector3 direction = transform.position - targetCamera.transform.position;
        //     direction.y = 0f;
        //     if (direction.sqrMagnitude > 0.0001f)
        //     {
        //         transform.rotation = Quaternion.LookRotation(direction);
        //     }
        // }
        // else
        // {
        //     transform.rotation = targetCamera.transform.rotation;
        // }
    }
}