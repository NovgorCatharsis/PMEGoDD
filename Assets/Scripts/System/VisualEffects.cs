using UnityEngine;

namespace DefaultNamespace
{
    public class VisualEffects : MonoBehaviour
    {
        [SerializeField] private GameObject smokePuff;
        [SerializeField] private GameObject explosion;
        [SerializeField] private GameObject blood;
        [SerializeField] private GameObject skull;
        
        private GameObject _effect;
        public void PlayEffect(string effectName, Transform objectTransform, float effectScale, float effectLifetime)
        {
            switch (effectName)
            {
                case "smokePuff":
                    _effect = smokePuff;
                    break;
                case "explosion":
                    _effect = explosion;
                    break;
                case "blood":
                    _effect = blood;
                    break;
                case "skull":
                    _effect = skull;

                    break;
            }
            if (_effect == null) return;

            GameObject fx = Instantiate(_effect, objectTransform.position, objectTransform.rotation);
            fx.transform.localScale = _effect.transform.localScale * effectScale;
            Destroy(fx, effectLifetime);
        }

    }
}