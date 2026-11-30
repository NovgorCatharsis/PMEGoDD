using UnityEngine;

namespace DefaultNamespace
{
    public class Corpse : MonoBehaviour
    {
        private void Start()
        {
            Destroy(gameObject, 10f);
        }
    }
}