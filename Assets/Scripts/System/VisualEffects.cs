using UnityEngine;

namespace DefaultNamespace
{
    public class VisualEffects : MonoBehaviour
    {
        [SerializeField] private GameObject smokePuff;
        [SerializeField] private GameObject explosion;
        [SerializeField] private GameObject blood;
        [SerializeField] private GameObject skull;

        public void PlayEffect(string effectName, Transform objectTransform, float effectScale, float effectLifetime)
        {
            PlayEffect(effectName, objectTransform.position, effectScale, effectLifetime, objectTransform.rotation);
        }

        public void PlayEffect(string effectName, Vector3 position, float effectScale, float effectLifetime)
        {
            PlayEffect(effectName, position, effectScale, effectLifetime, Quaternion.identity);
        }

        private void PlayEffect(string effectName, Vector3 position, float effectScale, float effectLifetime,
            Quaternion rotation)
        {
            GameObject prefab = effectName switch
            {
                "smokePuff" => smokePuff,
                "explosion" => explosion,
                "blood" => blood,
                "skull" => skull,
                _ => null
            };
            if (prefab == null) return;

            GameObject fx = Instantiate(prefab, position, rotation);
            fx.transform.localScale = prefab.transform.localScale * effectScale;
            Destroy(fx, effectLifetime);
        }
    }
}
